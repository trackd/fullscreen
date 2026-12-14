namespace fullscreen.Charts;

/// <summary>Selects how numeric axis values are transformed and labeled.</summary>
public enum ChartScale {
    /// <summary>Uses untransformed numeric coordinates.</summary>
    Linear,
    /// <summary>Transforms positive coordinates using a base-10 logarithm.</summary>
    Logarithmic,
    /// <summary>Interprets coordinates as UTC seconds since year 1 and formats time labels.</summary>
    Time,
    /// <summary>Labels coordinates using the corresponding category names.</summary>
    Category
}

/// <summary>Stores the inclusive X-coordinate limits of a chart selection.</summary>
/// <param name="MinimumX">The inclusive lower X-coordinate limit.</param>
/// <param name="MaximumX">The inclusive upper X-coordinate limit.</param>
public sealed record ChartSelectedRange(double MinimumX, double MaximumX);

/// <summary>Selects a series role in a column/line combination.</summary>
public enum ChartSeriesRole {
    /// <summary>Uses columns for the first series and lines for subsequent series.</summary>
    Auto,
    /// <summary>Draws grouped columns.</summary>
    Column,
    /// <summary>Draws a line.</summary>
    Line
}
