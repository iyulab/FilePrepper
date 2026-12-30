using FilePrepper.Utils;
using FilePrepper.Tasks.WindowOps;

namespace FilePrepper.Pipeline;

/// <summary>
/// Represents a DataPipeline grouped by a key column, ready for aggregation operations
/// </summary>
public class GroupedDataPipeline
{
    private readonly List<Dictionary<string, string>> _rows;
    private readonly List<string> _columnNames;
    private readonly string _keyColumn;

    internal GroupedDataPipeline(
        List<Dictionary<string, string>> rows,
        List<string> columnNames,
        string keyColumn)
    {
        _rows = rows;
        _columnNames = columnNames;
        _keyColumn = keyColumn;
    }

    /// <summary>
    /// Apply aggregation functions to grouped data
    /// </summary>
    /// <param name="aggregations">Array of (columnName, method) tuples defining aggregations to perform</param>
    /// <param name="keepKey">Include grouping key in result (default: true)</param>
    /// <param name="suffixFormat">Suffix format for output columns. Use {method} placeholder (default: "_{method}")</param>
    /// <returns>New DataPipeline with aggregated results</returns>
    /// <exception cref="ArgumentException">Thrown when aggregation column doesn't exist, or two columns of the result would have one name</exception>
    public DataPipeline Aggregate(
        (string column, AggregationMethod method)[] aggregations,
        bool keepKey = true,
        string? suffixFormat = "_{method}")
    {
        if (aggregations == null || aggregations.Length == 0)
        {
            throw new ArgumentException("At least one aggregation must be specified", nameof(aggregations));
        }

        // Validate all aggregation columns exist
        foreach (var (column, _) in aggregations)
        {
            if (!_columnNames.Contains(column))
            {
                throw new ArgumentException(
                    $"Column '{column}' not found. Available columns: {string.Join(", ", _columnNames)}",
                    nameof(aggregations));
            }
        }

        // Group rows by key column
        var groups = _rows
            .Where(row => row.ContainsKey(_keyColumn)) // Filter out rows without key
            .GroupBy(row => row[_keyColumn])
            .Where(g => !string.IsNullOrEmpty(g.Key)) // Exclude empty/null keys
            .ToList();

        var resultRows = new List<Dictionary<string, string>>();
        var resultColumns = new List<string>();

        // Add key column if requested
        if (keepKey)
        {
            resultColumns.Add(_keyColumn);
        }

        aggregations = [.. aggregations.Distinct()];
        var outputColumns = aggregations.Select(aggregation => OutputColumn(aggregation.column, aggregation.method, suffixFormat)).ToList();
        if (HeaderNames.Taken(outputColumns, resultColumns, "Give a suffix that tells them apart, like \"_{method}\".") is { } message)
            throw new ArgumentException(message, nameof(suffixFormat));
        resultColumns.AddRange(outputColumns);

        // Process each group
        foreach (var group in groups.OrderBy(g => g.Key, StringComparer.Ordinal)) // Sort by key, ordinally, so the rows come out in the same order on every machine
        {
            var resultRow = new Dictionary<string, string>();

            // Add key column value
            if (keepKey)
            {
                resultRow[_keyColumn] = group.Key;
            }

            // Apply each aggregation
            foreach (var (column, method) in aggregations)
            {
                var outputColumn = OutputColumn(column, method, suffixFormat);

                // A count is of the cells that hold something — a date or a name counts as much as a number — and is 0 for none.
                if (method == AggregationMethod.Count)
                {
                    resultRow[outputColumn] = NumberText.Format(
                        group.Count(row => row.TryGetValue(column, out var v) && !string.IsNullOrWhiteSpace(v)));
                    continue;
                }

                // The first and the last are cells as they are written, whatever they hold.
                if (Aggregations.PicksACell(method))
                {
                    var held = group
                        .Select(row => row.TryGetValue(column, out var v) ? v : string.Empty)
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .ToList();
                    resultRow[outputColumn] = held.Count == 0 ? string.Empty : method == AggregationMethod.First ? held[0] : held[^1];
                    continue;
                }

                // Extract numeric values from the group
                var values = group
                    .Select(row => row.TryGetValue(column, out var v) ? v : string.Empty)
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Where(v => NumberText.TryParse(v, out _))
                    .Select(NumberText.Parse)
                    .ToList();

                if (values.Count != 0)
                {
                    var aggregatedValue = CalculateAggregation(values, method);
                    resultRow[outputColumn] = NumberText.Format(aggregatedValue);
                }
                else
                {
                    resultRow[outputColumn] = string.Empty;
                }
            }

            resultRows.Add(resultRow);
        }

        return new DataPipeline(resultRows, resultColumns);
    }

    private static string OutputColumn(string column, AggregationMethod method, string? suffixFormat) =>
        column + (suffixFormat ?? "_{method}").Replace("{method}", method.ToString().ToLowerInvariant());

    // A group's rows are a sample of what the group stands for: its spread divides by n - 1.
    private static double CalculateAggregation(List<double> values, AggregationMethod method) =>
        Aggregations.Compute(values, method, sample: true);
}
