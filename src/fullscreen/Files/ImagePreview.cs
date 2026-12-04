using System.Management.Automation;
using fullscreen.Media;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Files;
/// <summary>Cached terminal image; Kitty/iTerm2 decode files directly, with optional Sixel conversion.</summary>
public sealed partial class ImagePreview : Visual, IGraphicsRenderableVisual {
    internal const string MissingNotice = "Install-Module Sixel to preview images (PNG, JPEG, GIF, BMP, WebP, TIFF, TGA, PBM).";
    internal const string GraphicsNotice = "Image previews need a terminal with Kitty, iTerm2 or Sixel graphics.";
    /// <summary>Set by the host while the Sixel presenter runs; DRCS and native renderers cannot place images.</summary>
    internal static bool SixelPresenter { get; set; }
    internal static TerminalGraphicsCapabilities Capabilities { get; set; } = TerminalGraphicsCapabilities.None;
    internal static TerminalPixelMetrics? PixelMetrics { get; set; }
    // Keep owned uploads away from the small IDs commonly used by optional modules.
    private static int s_imageId = 0x46000000;
    internal uint ImageId { get; } = unchecked((uint)Interlocked.Increment(ref s_imageId));
    internal TerminalGraphicsProtocol ActualProtocol { get; private set; }
    /// <summary>Selects Auto, Kitty, Sixel, or iTerm2 Inline transport. Explicit choices override detection.</summary>
    [Bindable]
    public partial ImageProtocol Protocol { get; set; }
    private ImageProtocol _selectedProtocol;
    private TerminalGraphicsCapabilities? _capabilities;
    private bool _sixel;
    private bool _upscale;
    private byte[]? _bytes;
    private byte[]? _directBytes;
    private string? _directPayload;
    private (TerminalGraphicsProtocol Protocol, int Width, int Height, TerminalImageWriter.Sizing Sizing) _directKey;
    private ImageDimensions _dimensions;
    private string? _measuredPath;
    private (int Width, int Height) _imageSize;

    private readonly string? _info;
    private readonly TextBlock _text;
    private (int Width, int Height) _size = (-1, -1);
    private string? _loaded;
    private string? _captionPath;
    private string? _captionNotice;
    /// <summary>Image file; changing it converts the new image on the next layout.</summary>
    [Bindable]
    public partial string Path { get; set; }
    /// <summary>Enlarges small images to fit the control when enabled. Defaults to false.</summary>
    [Bindable]
    public partial bool AllowUpscale { get; set; }
    [Bindable]
    private partial int Revision { get; set; }

    private TerminalGraphicContent? _content;
    /// <summary>The selected protocol's payload at the fitted size; retained until the image changes.</summary>
    internal string? Payload { get; private set; }
    internal object? SourceIdentity => _bytes;
    internal bool FitsPlaceholderGrid(int columns, int rows, int cellWidth, int cellHeight) =>
        AllowUpscale || (long)columns * cellWidth <= _dimensions.Width || (long)rows * cellHeight <= _dimensions.Height;
    internal Rectangle ImageBounds => new(Bounds.X, Bounds.Y + 2, _imageSize.Width, _imageSize.Height);

    /// <param name="info">Caption above the image; defaults to the file name.</param>
    /// <summary>Initializes a new ImagePreview instance.</summary>
    /// <param name="path">The filesystem or resource path.</param>
    public ImagePreview(string path, string? info = null) {
        Path = path;
        _info = info;
        _text = new TextBlock("");
        HorizontalAlignment = Align.Stretch;
        VerticalAlignment = Align.Stretch;
        AttachChild(_text);
    }

    /// <inheritdoc/>
    protected override int ChildrenCount => 1;

    /// <inheritdoc/>
    protected override Visual GetChild(int index) =>
        index == 0 ? _text : throw new ArgumentOutOfRangeException(nameof(index));
    /// <inheritdoc/>
    protected override SizeHints MeasureCore(in LayoutConstraints constraints) {
        _ = Revision;
        PrepareRemote();
        if (_measuredPath != Path) {
            _measuredPath = Path;
            _dimensions = default;
            try {
                if (System.IO.File.Exists(Path)) {
                    using var stream = System.IO.File.OpenRead(Path);
                    ImageHeader.TryRead(stream, out _dimensions);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _text.Measure(constraints);
        var desired = _text.DesiredSize;
        if (_dimensions is { Width: > 0, Height: > 0 }) {
            var cells = PixelMetrics;
            int cellWidth = cells is { CellPixelWidth: > 0 } ? cells.Value.CellPixelWidth : 8;
            int cellHeight = cells is { CellPixelHeight: > 0 } ? cells.Value.CellPixelHeight : 16;
            int columns = constraints.MaxWidth == int.MaxValue ? (int)(((long)_dimensions.Width + cellWidth - 1) / cellWidth) : constraints.MaxWidth;
            int rows = constraints.MaxHeight == int.MaxValue ? (int)(((long)_dimensions.Height + cellHeight - 1) / cellHeight) : Math.Max(0, constraints.MaxHeight - 2);
            if (columns > 0 && rows > 0) {
                var fit = TerminalImageWriter.Fit(_dimensions, columns, rows, cellWidth, cellHeight, AllowUpscale);
                desired = new(Math.Max(desired.Width, fit.Columns), Math.Max(desired.Height, fit.Rows + 2));
            }
        }
        return SizeHints.Flex(new(0, 0), desired, new(int.MaxValue, int.MaxValue), 1, 1, 1, 1);
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(in Rectangle finalRect) {
        _ = Revision;
        _text.Arrange(finalRect);
        var size = (finalRect.Width, Math.Max(0, finalRect.Height - 2));
        if (size == _size && Path == _loaded && ReferenceEquals(_capabilities, Capabilities) && _sixel == SixelPresenter && _upscale == AllowUpscale && _selectedProtocol == Protocol) {
            return;
        }

        if (Path != _loaded) {
            _bytes = null;
            _directBytes = null;
            _directPayload = null;
        }
        _size = size;
        _capabilities = Capabilities;
        _sixel = SixelPresenter;
        _upscale = AllowUpscale;
        _selectedProtocol = Protocol;
        _loaded = Path;
        Payload = null;
        ActualProtocol = TerminalGraphicsProtocol.None;
        string? notice;
        // ConvertTo-Sixel runs once per size and path, in the caller's runspace.
        try {
            notice = Path.Length == 0 ? null : Protocol == ImageProtocol.Auto && !SixelPresenter && !SupportsDirect(Capabilities) ? GraphicsNotice : size.Width <= 0 || size.Item2 <= 0 ? null : Load(size.Width, size.Item2);
        }
        catch (Exception error) when (error is not OutOfMemoryException) {
            Payload = null;
            notice = error.Message;
        }

        if (_captionPath != Path || _captionNotice != notice) {
            string info = _info ?? System.IO.Path.GetFileName(Path);
            _text.Text = FileReader.Sanitize(notice is null ? info : info + "\n\n" + notice, true);
            _captionPath = Path;
            _captionNotice = notice;
        }
    }

    private string? Load(int width, int height) {
        Payload = null;
        _imageSize = (width, height);
        if (_isRemote && _bytes is null) {
            return _remoteError ?? "Loading image…";
        }
        if (Protocol is ImageProtocol.Kitty or ImageProtocol.Inline || Protocol == ImageProtocol.Auto && SupportsDirect(Capabilities)) {
            _bytes ??= ReadImage();
            var format = TerminalImageWriter.Detect(_bytes);
            var protocols = Capabilities.SupportedProtocols;
            ActualProtocol = format == TerminalImageWriter.Format.Png && (Protocol == ImageProtocol.Kitty || Protocol == ImageProtocol.Auto && protocols.Contains(TerminalGraphicsProtocol.Kitty))
                ? TerminalGraphicsProtocol.Kitty
                : format != TerminalImageWriter.Format.Unknown && (Protocol == ImageProtocol.Inline || Protocol == ImageProtocol.Auto && protocols.Contains(TerminalGraphicsProtocol.ITerm2))
                    ? TerminalGraphicsProtocol.ITerm2 : TerminalGraphicsProtocol.None;
            if (ActualProtocol != TerminalGraphicsProtocol.None) {
                var cells = PixelMetrics;
                int cellWidth = cells is { CellPixelWidth: > 0 } ? cells.Value.CellPixelWidth : 8;
                int cellHeight = cells is { CellPixelHeight: > 0 } ? cells.Value.CellPixelHeight : 16;
                var pixels = TerminalImageWriter.FitPixels(_dimensions, width, height, cellWidth, cellHeight, AllowUpscale);
                _imageSize = TerminalImageWriter.Fit(_dimensions, width, height, cellWidth, cellHeight, AllowUpscale);
                var sizing = pixels.Width == _dimensions.Width && pixels.Height == _dimensions.Height
                    ? TerminalImageWriter.Sizing.Native
                    : (double)width * cellWidth / _dimensions.Width <= (double)height * cellHeight / _dimensions.Height
                        ? TerminalImageWriter.Sizing.Width : TerminalImageWriter.Sizing.Height;
                var key = ActualProtocol == TerminalGraphicsProtocol.Kitty
                    ? (ActualProtocol, sizing is TerminalImageWriter.Sizing.Cells or TerminalImageWriter.Sizing.Width ? _imageSize.Width : 0,
                        sizing is TerminalImageWriter.Sizing.Cells or TerminalImageWriter.Sizing.Height ? _imageSize.Height : 0, sizing)
                    : (ActualProtocol, pixels.Width, pixels.Height, TerminalImageWriter.Sizing.Cells);
                if (!ReferenceEquals(_directBytes, _bytes) || _directKey != key) {
                    _directPayload = ActualProtocol == TerminalGraphicsProtocol.Kitty
                        ? TerminalImageWriter.Kitty(_bytes, _imageSize.Width, _imageSize.Height, ImageId, sizing)
                        : TerminalImageWriter.InlineImage(_bytes, pixels.Width, pixels.Height, pixels: true);
                    _directBytes = _bytes;
                    _directKey = key;
                }
                Payload = _directPayload;
                return null;
            }
            if (Protocol != ImageProtocol.Auto) {
                return Protocol == ImageProtocol.Kitty ? "Kitty transport requires a PNG file." : "Inline transport requires PNG, JPEG or GIF.";
            }
            if (!SixelPresenter) {
                return "This terminal needs PNG (Kitty), or PNG/JPEG/GIF (iTerm2). Sixel conversion is unavailable.";
            }
        }
        ActualProtocol = TerminalGraphicsProtocol.Sixel;
        using var pipeline = OptionalModule.Open("Sixel");
        if (pipeline is null) {
            return MissingNotice;
        }
        _bytes ??= ReadImage();
        // The optional decoder receives a fitted cell box, not the entire control.
        // BoxPad preserves native pixels when a small image leaves spare cell space.
        if (_dimensions is { Width: > 0, Height: > 0 } dimensions) {
            var cells = PixelMetrics;
            _imageSize = TerminalImageWriter.Fit(dimensions, width, height,
                cells is { CellPixelWidth: > 0 } ? cells.Value.CellPixelWidth : 8,
                cells is { CellPixelHeight: > 0 } ? cells.Value.CellPixelHeight : 16, AllowUpscale);
            width = _imageSize.Width;
            height = _imageSize.Height;
        }

        // Sixel 0.7.1 rounds the row count up by one when height limits the fit; retry once without the overshoot.
        // Remove the retry once the fixed Sixel module is the minimum supported version.
        for (int target = height; ;) {
            // The host already detected Sixel support, so -Force skips the module's own protocol probe.
            pipeline.Commands.Clear();
            using var source = new MemoryStream(_bytes, writable: false);
            pipeline.AddCommand("Sixel\\ConvertTo-Sixel").AddParameter("Stream", source)
                .AddParameter("Width", width).AddParameter("Height", target).AddParameter("Protocol", "Sixel").AddParameter("Force").AddParameter("ErrorAction", ActionPreference.Stop);
            var output = pipeline.Invoke();
            // The payload is written to the terminal unchanged, so accept only one Sixel DCS string.
            if (output.Count != 1 || output[0].BaseObject is not string payload
                || !payload.StartsWith("\u001bP", StringComparison.Ordinal)) {
                throw new InvalidOperationException("ConvertTo-Sixel did not return one Sixel image.");
            }

            int rows = output[0].Properties["Height"]?.Value is int value ? value : 0;
            if (rows <= height) {
                Payload = payload;
                return null;
            }

            if (target != height || target <= 1) {
                return "The image does not fit the preview.";
            }

            target = Math.Max(1, height - (rows - height));
        }
    }

    internal static bool SupportsDirect(TerminalGraphicsCapabilities capabilities) =>
        capabilities.SupportState is not (TerminalGraphicsSupportState.Disabled or TerminalGraphicsSupportState.Unsupported)
        && !capabilities.IsMultiplexer
        && (capabilities.SupportedProtocols.Contains(TerminalGraphicsProtocol.Kitty)
            || capabilities.SupportedProtocols.Contains(TerminalGraphicsProtocol.ITerm2));

    private byte[] ReadImage() {
        var source = App is { } app ? ImageSourceCache.For(app).ReadLocal(Path) : ImageSource.ReadLocal(Path);
        _dimensions = source.Dimensions;
        return source.Bytes;
    }

    /// <summary>Reloads an image whose file contents changed without changing its path.</summary>
    public void Reload() {
        if (Path.Length > 0 && App is { } app) {
            ImageSourceCache.For(app).Invalidate(RemoteClient, Path);
        }
        Dispose();
        _bytes = null;
        _directBytes = null;
        _directPayload = null;
        _loaded = null;
        _measuredPath = null;
        Revision++;
        App?.RequestFullRender();
    }

    /// <inheritdoc/>
    public void RenderGraphics(GraphicsRenderContext context) {
        if (Payload is not null && App?.IsGraphicsPresentationEnabled == true && ImageBounds.Height > 0) {
            context.Add(
                ImageBounds,
                _content ??= TerminalGraphicContent.FromObject(this),
                ImageScaleMode.Stretch,
                false
            );
        }
    }
}
