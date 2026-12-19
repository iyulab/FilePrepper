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

        switch (method)
        {
            case AggregationMethod.Median:
                return Median(values);
            case AggregationMethod.First:
                return values[0];
            case AggregationMethod.Last:
                return values[^1];
            default:
                var numbers = new RunningNumbers();
                for (var i = 0; i < values.Count; i++)
                    numbers.Add(values[i]);
                return numbers.ValueOf(method, sample);
        }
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

    private static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
    }
}
