namespace fullscreen.Media;

/// <summary>Image transport selection, independent of the chart renderer.</summary>
public enum ImageProtocol {
    /// <summary>Choose a supported transport for the image format.</summary>
    Auto,
    /// <summary>Kitty graphics, using a PNG payload.</summary>
    Kitty,
    /// <summary>Sixel graphics, using the optional Sixel converter.</summary>
    Sixel,
    /// <summary>iTerm2 inline image protocol.</summary>
    Inline
}
