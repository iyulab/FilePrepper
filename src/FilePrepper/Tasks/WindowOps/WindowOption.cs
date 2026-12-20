using FilePrepper.Pipeline;

namespace FilePrepper.Tasks.WindowOps;

/// <summary>
/// Types of window aggregation methods
/// </summary>
public enum AggregationMethod
{
    /// <summary>
    /// Calculate mean (average) value
    /// </summary>
    Mean,

    /// <summary>
    /// Calculate minimum value
    /// </summary>
    Min,

    /// <summary>
    /// Calculate maximum value
    /// </summary>
    Max,

    /// <summary>
    /// Calculate sum of values
    /// </summary>
    Sum,

    /// <summary>
    /// Count number of values
    /// </summary>
    Count,

    /// <summary>
    /// Calculate standard deviation
    /// </summary>
    Std,

    /// <summary>
    /// Calculate variance
    /// </summary>
    Var,

    /// <summary>
    /// Calculate median value
    /// </summary>
    Median,

    /// <summary>
    /// Get first value in group
    /// </summary>
    First,

    /// <summary>
    /// Get last value in group
    /// </summary>
    Last
}

/// <summary>
/// Types of window operations
/// </summary>
public enum WindowType
{
    /// <summary>
    /// Time-based resampling (e.g., 5-minute windows)
    /// </summary>
    Resample,

    /// <summary>
    /// Fixed-size rolling window
    /// </summary>
    Rolling
}

/// <summary>
/// Options for window operations (resample and rolling)
/// </summary>
public class WindowOption : BaseColumnOption
{
    /// <summary>
    /// Type of window operation
    /// </summary>
    public WindowType Type { get; set; } = WindowType.Resample;

    /// <summary>
    /// Aggregation method to apply
    /// </summary>
    public AggregationMethod Method { get; set; } = AggregationMethod.Mean;

    /// <summary>
    /// The columns that say which series a row belongs to; none for a table of one. A rolling window covers rows of its own group only, and
    /// resampling gives a row for each group and window, with these columns first.
    /// </summary>
    public string[] GroupByColumns { get; set; } = [];

    /// <summary>
    /// For Resample: time column name (e.g., "DateTime"). For Rolling it is optional: the rows are read in the file's order either way,
    /// and with it a row earlier than the one before it in its group is refused.
    /// </summary>
    public string? TimeColumn { get; set; }

    /// <summary>
    /// For Resample: window size (e.g., "5T" = 5 minutes, "1H" = 1 hour, "1D" = 1 day)
    /// Format: [number][T|H|D] where T=minutes, H=hours, D=days; the number is at least 1 and the unit is upper-case.
    /// Windows start at multiples of their length counted from 0001-01-01 00:00, so 5T and 1H start on the clock and 1D at midnight.
    /// </summary>
    public string? Window { get; set; }

    /// <summary>
    /// For Rolling: window size in number of rows. A row's window is the row and the ones before it, so the first
    /// WindowSize - 1 rows aggregate the rows there are so far (the first row's window is itself). A blank or non-numeric
    /// cell takes its place in the window but adds no value, and Count counts the numeric values only.
    /// </summary>
    public int WindowSize { get; set; } = 3;

    /// <summary>
    /// For Rolling: how many rows before its row a window ends. 0 has the row itself in it; 1 leaves it out, as a feature made of the column
    /// to predict must. A row with fewer rows before it in its group has an empty cell.
    /// </summary>
    public int Offset { get; set; }

    /// <summary>
    /// For Rolling: suffix to add to output column names
    /// </summary>
    public string OutputSuffix { get; set; } = "_rolling";

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (TargetColumns == null || TargetColumns.Length == 0)
        {
            errors.Add("At least one target column must be specified for window operations.");
        }

        if (GroupByColumns.Any(string.IsNullOrWhiteSpace))
        {
            errors.Add("Group by column name cannot be empty or whitespace");
        }

        if (Offset < 0)
        {
            errors.Add("Offset cannot be negative: a window ends at its row or before it.");
        }

        if (Type == WindowType.Resample)
        {
            if (Offset > 0)
            {
                errors.Add("Offset is for the Rolling operation only.");
            }

            if (string.IsNullOrWhiteSpace(TimeColumn))
            {
                errors.Add("TimeColumn must be specified for Resample operation.");
            }

            if (string.IsNullOrWhiteSpace(Window))
            {
                errors.Add("Window must be specified for Resample operation (e.g., '5T', '1H', '1D').");
            }
            else
            {
                if (!ResampleWindow.TryParse(Window, out _, out var windowError))
                {
                    errors.Add(windowError!);
                }
            }
        }
        else if (Type == WindowType.Rolling)
        {
            if (WindowSize < 1)
            {
                errors.Add("WindowSize must be at least 1 for Rolling operation.");
            }

            if (string.IsNullOrWhiteSpace(OutputSuffix))
            {
                errors.Add("OutputSuffix cannot be empty for Rolling operation.");
            }
        }

        return [.. errors];
    }
}
