using System.Globalization;

namespace FilePrepper.Tasks.WindowOps;

/// <summary>
/// What each <see cref="AggregationMethod"/> computes — the one place, read by the window operations, the grouped pipeline
/// and the aggregate task, so a function means the same wherever it is asked for.
/// </summary>
public static class Aggregations
{
    /// <summary>
    /// The functions that give back one of the cells rather than a number computed from them: the first and the last. They
    /// read any cell that holds something, a name or a date as much as a number.
    /// </summary>
    public static bool PicksACell(AggregationMethod method) => method is AggregationMethod.First or AggregationMethod.Last;

    /// <summary>
    /// The value of <paramref name="method"/> over <paramref name="values"/>, which holds at least one number, in row order.
    /// <paramref name="sample"/> says what the spread is of: rows that are a sample of something larger (a group — the
    /// variance divides by n - 1, and is 0 for one value) or the whole of what is described (a window — it divides by n).
    /// </summary>
    public static double Compute(IReadOnlyList<double> values, AggregationMethod method, bool sample)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
            throw new ArgumentException("An aggregate needs at least one value.", nameof(values));

        return method switch
        {
            AggregationMethod.Mean => values.Average(),
            AggregationMethod.Sum => values.Sum(),
            AggregationMethod.Min => values.Min(),
            AggregationMethod.Max => values.Max(),
            AggregationMethod.Count => values.Count,
            AggregationMethod.Std => Math.Sqrt(Variance(values, sample)),
            AggregationMethod.Var => Variance(values, sample),
            AggregationMethod.Median => Median(values),
            AggregationMethod.First => values[0],
            AggregationMethod.Last => values[^1],
            _ => throw new ArgumentException($"Unknown aggregation method: {method}", nameof(method)),
        };
    }

    /// <summary>
    /// The function a name stands for, however it is cased; <c>average</c> and <c>avg</c> are the mean. False for a name that
    /// is no function (a number is not one, though it would parse as a member of the enumeration).
    /// </summary>
    public static bool TryParse(string? name, out AggregationMethod method)
    {
        method = default;
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || char.IsDigit(trimmed[0]) || trimmed[0] is '-' or '+')
            return false;

        if (trimmed.Equals("average", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("avg", StringComparison.OrdinalIgnoreCase))
        {
            method = AggregationMethod.Mean;
            return true;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out method) && Enum.IsDefined(method);
    }

    /// <summary>The names <see cref="TryParse"/> takes, for a message that lists them.</summary>
    public static string Names => string.Join(", ", Enum.GetNames<AggregationMethod>()) + " (Average is Mean)";

    /// <summary>
    /// The rows in the order of their <paramref name="orderBy"/> cell: as numbers when every cell that holds something is a
    /// number, as dates when every one is a date, otherwise as text. Rows that tie stay in the order they came, and rows whose
    /// cell is empty come last.
    /// </summary>
    public static List<Dictionary<string, string>> InOrderOf(IEnumerable<Dictionary<string, string>> rows, string orderBy)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = rows.ToList();
        string Cell(Dictionary<string, string> row) => row.TryGetValue(orderBy, out var v) ? v : string.Empty;

        var held = list.Select(Cell).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
        var blankLast = list.OrderBy(row => string.IsNullOrWhiteSpace(Cell(row)) ? 1 : 0);

        if (held.All(v => NumberText.TryParse(v, out _)))
            return blankLast.ThenBy(row => NumberText.TryParse(Cell(row), out var n) ? n : 0).ToList();

        if (held.All(v => TryDate(v, out _)))
            return blankLast.ThenBy(row => TryDate(Cell(row), out var d) ? d : default).ToList();

        return blankLast.ThenBy(row => Cell(row).Trim(), StringComparer.Ordinal).ToList();
    }

    private static bool TryDate(string text, out DateTime date) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date);

    private static double Variance(IReadOnlyList<double> values, bool sample)
    {
        if (sample && values.Count <= 1)
            return 0;

        var mean = values.Average();
        var sumOfSquares = values.Sum(v => (v - mean) * (v - mean));
        return sumOfSquares / (sample ? values.Count - 1 : values.Count);
    }

    private static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
    }
}
