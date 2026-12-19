using FilePrepper.Utils;

namespace FilePrepper.Tasks.ValueReplace;

public class ColumnReplaceMethod
{
    public string ColumnName { get; set; } = string.Empty;
    public Dictionary<string, string> Replacements { get; set; } = new();

    /// <summary>
    /// The work on one row: the column's cell is replaced when it is one of <see cref="Replacements"/> - by its text, or, where no text is
    /// the same, by its number: a file written from a column of decimals has <c>99.0</c> where another has <c>99</c>, and every reader of
    /// numbers takes the two for one value.
    /// </summary>
    internal Action<Dictionary<string, string>> Replacer()
    {
        var byNumber = new Dictionary<(decimal, double), string>();
        foreach (var (text, replacement) in Replacements)
            if (IsQuantity(text, out var number))
                byNumber.TryAdd(number, replacement);

        return row =>
        {
            if (!row.TryGetValue(ColumnName, out var cell) || cell is null)
                return;
            if (Replacements.TryGetValue(cell, out var replacement)
                || (byNumber.Count > 0 && IsQuantity(cell, out var number) && byNumber.TryGetValue(number, out replacement)))
                row[ColumnName] = replacement;
        };
    }

    // A number, unless it is written with a leading zero: 007 and 7 are two codes, not one quantity. The decimal keeps apart long
    // identifiers that are one double, and the double keeps apart small numbers that are one decimal (1e-30 and 0).
    private static bool IsQuantity(string text, out (decimal, double) number)
    {
        var digits = text.AsSpan().Trim().TrimStart("+-");
        number = default;
        if ((digits.Length > 1 && digits[0] == '0' && char.IsAsciiDigit(digits[1]))
            || !NumberText.TryParseDecimal(text, out var exact) || !NumberText.TryParse(text, out var value))
            return false;
        number = (exact, value);
        return true;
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
