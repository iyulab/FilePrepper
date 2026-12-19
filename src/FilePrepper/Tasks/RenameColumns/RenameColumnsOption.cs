namespace FilePrepper.Tasks.RenameColumns;

public class RenameColumnsOption : SingleInputOption
{
    /// <summary>
    /// Dictionary mapping original column names to new column names.
    /// </summary>
    public Dictionary<string, string> RenameMap { get; set; } = new();

    /// <summary>
    /// Skip a name that is not a column of the input, with a warning, instead of failing. Off by default: a mistyped name
    /// would leave its column untouched with nothing but a log line to say so. Turn it on when one list of names serves
    /// files whose columns differ.
    /// </summary>
    public bool IgnoreMissingColumns { get; set; }

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (RenameMap == null || RenameMap.Count == 0)
        {
            errors.Add("At least one column rename mapping must be specified.");
            return [.. errors];
        }

        foreach (var kv in RenameMap)
        {
            if (string.IsNullOrWhiteSpace(kv.Key))
            {
                errors.Add("Original column name cannot be empty or whitespace.");
            }
            if (string.IsNullOrWhiteSpace(kv.Value))
            {
                errors.Add("New column name cannot be empty or whitespace.");
            }
        }

        return [.. errors];
    }
}
