using System.Globalization;
using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using MdTable = Markdig.Extensions.Tables.Table;

namespace fullscreen.Media;

/// <summary>Native Markdown document. Parsing and visual construction happen only when content changes.</summary>
public sealed partial class MarkdownView : Visual {
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseEmphasisExtras().UseTaskLists().UsePipeTables(new PipeTableOptions { UseHeaderForColumnCount = true }).UseAutoLinks().Build();
    private Visual _content = new TextBlock("");
    private string? _loadedText;
    private string? _loadedPath;
    private string? _loadedBaseDirectory;
    private ImageProtocol _loadedProtocol;
    internal bool AllowLocalImages { get; set; } = true;
    /// <summary>Transport used for this document's images.</summary>
    [Bindable]
    public partial ImageProtocol Protocol { get; set; }

    /// <summary>Markdown source, independent of the optional TextMate module.</summary>
    [Bindable]
    public partial string Text { get; set; }
    /// <summary>Markdown file to read when Text is empty. Relative images resolve from its directory.</summary>
    [Bindable]
    public partial string Path { get; set; }
    /// <summary>Directory for relative images in inline Text. Defaults to the definition directory.</summary>
    [Bindable]
    public partial string BaseDirectory { get; set; }

    /// <summary>Creates a Markdown control from source and an optional source document path.</summary>
    public MarkdownView(string text = "", string path = "", string baseDirectory = "") {
        Text = text;
        Path = path;
        BaseDirectory = baseDirectory;
        HorizontalAlignment = Align.Stretch;
        AttachChild(_content);
    }

    /// <inheritdoc/>
    protected override int ChildrenCount => 1;
    /// <inheritdoc/>
    protected override Visual GetChild(int index) => index == 0 ? _content : throw new ArgumentOutOfRangeException(nameof(index));

    /// <inheritdoc/>
    protected override SizeHints MeasureCore(in LayoutConstraints constraints) {
        if (_loadedText != Text || _loadedPath != Path || _loadedBaseDirectory != BaseDirectory) {
            if (Text.Length > 0 && Path.Length > 0) {
                throw new ArgumentException("Supply Markdown Text or Path, rather than both. Use BaseDirectory for relative images in Text.");
            }
            string source = Text;
            if (Path.Length > 0) {
                using var stream = System.IO.File.OpenRead(Path);
                if (stream.Length > 1_048_576) {
                    throw new InvalidDataException("Markdown files must not exceed 1 MiB.");
                }
                using var reader = new StreamReader(stream);
                source = reader.ReadToEnd();
                if (source.Length > 1_048_576) {
                    throw new InvalidDataException("Markdown files must not exceed 1 MiB of text.");
                }
            }
            // PowerShell supplies Markdig.Signed. Keep its AST out of the paint/layout loop.
            var next = Blocks(Markdig.Markdown.Parse(source, Pipeline));
            DetachChild(_content);
            _content = next;
            AttachChild(_content);
            _loadedText = Text;
            _loadedPath = Path;
            _loadedBaseDirectory = BaseDirectory;
            _loadedProtocol = Protocol;
        }
        if (_loadedProtocol != Protocol) {
            foreach (var image in _content.EnumerateVisualsDepthFirst().OfType<Files.ImagePreview>()) {
                image.Protocol = Protocol;
            }
            _loadedProtocol = Protocol;
        }
        _content.Measure(constraints);
        return _content.MeasureHints;
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(in Rectangle finalRect) => _content.Arrange(finalRect);

    private VStack Blocks(ContainerBlock blocks) {
        var stack = new VStack { Spacing = 1, HorizontalAlignment = Align.Stretch };
        foreach (Block block in blocks) {
            stack.Children.Add(Block(block));
        }
        return stack;
    }

    private Visual Block(Block block) {
        switch (block) {
            case HeadingBlock heading:
                return Inline(heading.Inline, true);
            case ParagraphBlock paragraph:
                var content = new VStack { HorizontalAlignment = Align.Stretch };
                content.Children.Add(Inline(paragraph.Inline));
                AddImages(paragraph.Inline, content);
                return content;
            case FencedCodeBlock code:
                string language = code.Info ?? "";
                int space = language.IndexOf(' ');
                if (space >= 0) {
                    language = language[..space];
                }
                return new MarkdownCodeBlock(code.Lines.ToString().TrimEnd('\r', '\n'), language.Length == 0 ? null : language);
            case CodeBlock code:
                return new MarkdownCodeBlock(code.Lines.ToString().TrimEnd('\r', '\n'));
            case QuoteBlock quote:
                return new Border(Blocks(quote));
            case ListBlock list:
                var items = new VStack { HorizontalAlignment = Align.Stretch };
                int number = int.TryParse(list.OrderedStart, CultureInfo.InvariantCulture, out int start) ? start : 1;
                foreach (Block child in list) {
                    if (child is not ListItemBlock item) {
                        continue;
                    }
                    string marker = list.IsOrdered ? number.ToString(CultureInfo.InvariantCulture) + ". " : "• ";
                    if (item.Count > 0 && item[0] is ParagraphBlock { Inline.FirstChild: TaskList task }) {
                        marker = task.Checked ? "☑ " : "☐ ";
                    }
                    items.Children.Add(new HStack(new TextBlock(marker), Blocks(item)) { HorizontalAlignment = Align.Stretch });
                    number++;
                }
                return items;
            case MdTable table:
                var visual = new XenoAtom.Terminal.UI.Controls.Table();
                foreach (Block child in table) {
                    if (child is not TableRow row) {
                        continue;
                    }
                    if (row.IsHeader) {
                        foreach (Block cell in row) {
                            visual.HeaderCells.Add(cell is ContainerBlock container ? Blocks(container) : Block(cell));
                        }
                    }
                    else {
                        var cells = new VisualList<Visual>(visual, "RowCells");
                        foreach (Block cell in row) {
                            cells.Add(cell is ContainerBlock container ? Blocks(container) : Block(cell));
                        }
                        visual.RowCells.Add(cells);
                    }
                }
                return visual;
            case ThematicBreakBlock:
                return new Rule();
            case HtmlBlock html:
                return new TextBlock(Files.FileReader.Sanitize(html.Lines.ToString(), true)) { Wrap = true };
            case ContainerBlock container:
                return Blocks(container);
            case LeafBlock leaf:
                return Inline(leaf.Inline);
            default:
                return new TextBlock("");
        }
    }

    private static Markup Inline(ContainerInline? inlines, bool bold = false) {
        var output = new StringBuilder();
        if (bold) {
            output.Append("[bold]");
        }
        Append(inlines, output);
        if (bold) {
            output.Append("[/]");
        }
        return new Markup(output.ToString()) { Wrap = true, HorizontalAlignment = Align.Stretch };
    }

    private static void Append(ContainerInline? inlines, StringBuilder output) {
        if (inlines is null) {
            return;
        }
        foreach (Inline inline in inlines) {
            switch (inline) {
                case LiteralInline literal:
                    Escape(literal.Content.AsSpan(), output);
                    break;
                case CodeInline code:
                    output.Append("[dim]");
                    Escape(code.Content, output);
                    output.Append("[/]");
                    break;
                case EmphasisInline emphasis:
                    output.Append(emphasis.DelimiterChar == '~' ? "[strikethrough]" : emphasis.DelimiterCount >= 2 ? "[bold]" : "[italic]");
                    if (emphasis.DelimiterCount >= 3 && emphasis.DelimiterChar != '~') {
                        output.Append("[italic]");
                    }
                    Append(emphasis, output);
                    if (emphasis.DelimiterCount >= 3 && emphasis.DelimiterChar != '~') {
                        output.Append("[/]");
                    }
                    output.Append("[/]");
                    break;
                case LinkInline link:
                    output.Append("[underline]");
                    Append(link, output);
                    output.Append("[/]");
                    if (!link.IsImage && link.Url is { Length: > 0 } url) {
                        output.Append(" (");
                        Escape(url, output);
                        output.Append(')');
                    }
                    break;
                case AutolinkInline auto:
                    output.Append("[underline]");
                    Escape(auto.Url, output);
                    output.Append("[/]");
                    break;
                case LineBreakInline line:
                    output.Append(line.IsHard ? '\n' : ' ');
                    break;
                case HtmlEntityInline entity:
                    Escape(entity.Transcoded.AsSpan(), output);
                    break;
                case HtmlInline html:
                    if (html.Tag.Equals("<br>", StringComparison.OrdinalIgnoreCase) || html.Tag.Equals("<br/>", StringComparison.OrdinalIgnoreCase) || html.Tag.Equals("<br />", StringComparison.OrdinalIgnoreCase)) {
                        output.Append('\n');
                    }
                    else {
                        Escape(html.Tag, output);
                    }
                    break;
                case ContainerInline container:
                    Append(container, output);
                    break;
            }
        }
    }

    private static void Escape(ReadOnlySpan<char> text, StringBuilder output) {
        foreach (char value in text) {
            // Never interpret Markdown source as terminal control sequences or native markup.
            if (value is '[' or ']') {
                output.Append(value);
            }
            if (value == '\t') {
                output.Append("    ");
            }
            else if (!char.IsControl(value) || value is '\n' or '\r') {
                output.Append(value);
            }
        }
    }

    private void AddImages(ContainerInline? inlines, VStack stack) {
        if (inlines is null) {
            return;
        }
        foreach (Inline inline in inlines) {
            if (inline is LinkInline { IsImage: true, Url: { Length: > 0 } url }) {
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !uri.IsFile) {
                    if (Files.ImagePreview.IsRemote(url)) {
                        stack.Children.Add(new Files.ImagePreview(url) { MinHeight = 12, MaxHeight = 12, Protocol = Protocol });
                    }
                    continue;
                }
                if (!AllowLocalImages) continue;
                string directory = Path.Length > 0 ? System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!
                    : BaseDirectory.Length > 0 ? BaseDirectory : Environment.CurrentDirectory;
                try {
                    string path = uri is { IsFile: true } ? uri.LocalPath : System.IO.Path.GetFullPath(Uri.UnescapeDataString(url), directory);
                    stack.Children.Add(new Files.ImagePreview(path) { MinHeight = 12, MaxHeight = 12, Protocol = Protocol });
                }
                catch (Exception error) when (error is ArgumentException or NotSupportedException) {
                    // Invalid local references retain their alt text.
                }
            }
            else if (inline is ContainerInline container) {
                AddImages(container, stack);
            }
        }
    }
}
