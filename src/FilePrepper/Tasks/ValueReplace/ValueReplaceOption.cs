namespace FilePrepper.Tasks.ValueReplace;

public class ColumnReplaceMethod
{
    public string ColumnName { get; set; } = string.Empty;
    public Dictionary<string, string> Replacements { get; set; } = new();

    /// <summary>Replaces the cell of <paramref name="row"/> in this column when its text is one of <see cref="Replacements"/>, as written.</summary>
    internal void ApplyTo(Dictionary<string, string> row)
    {
        if (row.TryGetValue(ColumnName, out var value) && Replacements.TryGetValue(value, out var replacement))
            row[ColumnName] = replacement;
    }
}

public class ValueReplaceOption : BaseColumnOption
{
    public List<ColumnReplaceMethod> ReplaceMethods { get; set; } = new();

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (ReplaceMethods.Count == 0)
        {
            errors.Add("At least one replace method must be specified.");
        }

        foreach (var method in ReplaceMethods)
        {
            if (string.IsNullOrWhiteSpace(method.ColumnName))
            {
                errors.Add("Column name cannot be empty or whitespace.");
            }

            if (method.Replacements == null || method.Replacements.Count == 0)
            {
                errors.Add($"Replacements must be specified for column {method.ColumnName}.");
            }
        }

        return [.. errors];
    }
}
