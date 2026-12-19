namespace FilePrepper.Tasks.RemoveColumns;

public class RemoveColumnsOption : SingleInputOption
{
    /// <summary>
    /// List of columns to remove
    /// </summary>
    public List<string> RemoveColumns { get; set; } = new();

    /// <summary>
    /// Skip a name that is not a column of the input, with a warning, instead of failing. Off by default: a mistyped name
    /// would leave its column untouched with nothing but a log line to say so. Turn it on when one list of names serves
    /// files whose columns differ.
    /// </summary>
    public bool IgnoreMissingColumns { get; set; }

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (RemoveColumns == null || RemoveColumns.Count == 0)
        {
            errors.Add("At least one column must be specified to remove.");
            return [.. errors];
        }

        foreach (var columnName in RemoveColumns)
        {
            if (string.IsNullOrWhiteSpace(columnName))
            {
                errors.Add("Column name to remove cannot be empty or whitespace.");
            }
        }

        return [.. errors];
    }
}
