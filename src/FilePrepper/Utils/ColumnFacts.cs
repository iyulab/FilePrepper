namespace FilePrepper.Utils;

/// <summary>What the rows of a table hold in one column.</summary>
/// <param name="Column">The column.</param>
/// <param name="Rows">How many rows were read.</param>
/// <param name="Empty">How many of them have nothing, or only white space, in the column.</param>
/// <param name="Distinct">How many different texts the column holds, an empty cell being one: <c>1</c> and <c>1.0</c> are two.</param>
public sealed record ColumnFacts(string Column, long Rows, long Empty, int Distinct)
{
    /// <summary>The share of the rows that have no value, from 0 to 1; 0 when there are no rows.</summary>
    public double Missing => Rows == 0 ? 0 : (double)Empty / Rows;

    /// <summary>Reads the rows once.</summary>
    /// <param name="columns">The columns to tell about.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="countDistinctTo">Where to stop counting different texts: a caller that asks only whether there is more than one does
    /// not need every identifier of a long table held.</param>
    internal static IReadOnlyList<ColumnFacts> Of(
        IReadOnlyList<string> columns, IEnumerable<Dictionary<string, string>> rows, int countDistinctTo = int.MaxValue)
    {
        var seen = columns.Select(_ => new HashSet<string>(StringComparer.Ordinal)).ToArray();
        var empty = new long[columns.Count];
        long count = 0;
        foreach (var row in rows)
        {
            count++;
            for (var i = 0; i < columns.Count; i++)
            {
                var value = row.GetValueOrDefault(columns[i]) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(value))
                    empty[i]++;
                if (seen[i].Count < countDistinctTo)
                    seen[i].Add(value);
            }
        }

        return [.. columns.Select((column, i) => new ColumnFacts(column, count, empty[i], seen[i].Count))];
    }
}
