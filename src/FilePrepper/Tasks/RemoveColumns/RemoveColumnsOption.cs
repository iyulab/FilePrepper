namespace FilePrepper.Tasks.RemoveColumns;

public class RemoveColumnsOption : SingleInputOption
{
    /// <summary>
    /// List of columns to remove
    /// </summary>
    public List<string> RemoveColumns { get; set; } = new();

    /// <summary>
    /// Conditions on what a column holds (<see cref="Utils.ColumnCondition"/>: <c>missing&gt;0.5</c>, <c>distinct&lt;=1</c>). A column
    /// that meets all of them is removed beside the named ones.
    /// </summary>
    public List<string> Where { get; set; } = [];

    /// <summary>Find the columns and say which and why (<see cref="RemoveColumnsTask.Report"/>); write nothing.</summary>
    public bool ReportOnly { get; set; }

    protected internal override bool WritesOutput => !ReportOnly;

    /// <summary>
    /// Skip a name that is not a column of the input, with a warning, instead of failing. Off by default: a mistyped name
    /// would leave its column untouched with nothing but a log line to say so. Turn it on when one list of names serves
    /// files whose columns differ.
    /// </summary>
    public bool IgnoreMissingColumns { get; set; }

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (RemoveColumns is not { Count: > 0 } && Where is not { Count: > 0 })
        {
            errors.Add("At least one column must be specified to remove, or a condition that finds one.");
            return [.. errors];
        }

        foreach (var condition in Where ?? [])
        {
            if (!Utils.ColumnCondition.TryParse(condition, out _, out var error))
                errors.Add(error);
        }

        foreach (var columnName in RemoveColumns ?? [])
        {
            if (string.IsNullOrWhiteSpace(columnName))
            {
                errors.Add("Column name to remove cannot be empty or whitespace.");
            }
        }

        return [.. errors];
    }
}
