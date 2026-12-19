using FilePrepper.Tasks;

namespace FilePrepper.Tasks.ReorderColumns;

public class ReorderColumnsOption : SingleInputOption
{
    /// <summary>
    /// Desired column order.
    /// </summary>
    public List<string> Order { get; set; } = new();

    /// <summary>
    /// Skip a name that is not a column of the input, with a warning, instead of failing. Off by default: a mistyped name
    /// would leave its column untouched with nothing but a log line to say so. Turn it on when one list of names serves
    /// files whose columns differ.
    /// </summary>
    public bool IgnoreMissingColumns { get; set; }

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();
        if (Order == null || Order.Count == 0)
        {
            errors.Add("At least one column must be specified for reordering.");
            return [.. errors];
        }
        foreach (var col in Order)
        {
            if (string.IsNullOrWhiteSpace(col))
            {
                errors.Add("Column name in order cannot be empty or whitespace.");
            }
        }
        return [.. errors];
    }
}
