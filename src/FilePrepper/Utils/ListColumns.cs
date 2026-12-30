using System.Text.Json;

namespace FilePrepper.Utils;

/// <summary>
/// Columns whose cells hold a list as JSON text — how a Parquet or JSON list is read
/// (see <see cref="ParquetUtils"/>) — turned into one row per element.
/// </summary>
public static class ListColumns
{
    /// <summary>
    /// One row per element of <paramref name="columns"/>, the other columns repeated on each.
    /// The lists of one row are paired by position, so they must have the same length; an empty
    /// cell or an empty list gives one row with the listed columns empty. An element that is itself
    /// a list or object stays JSON text.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A column is not in the data, a cell is not a JSON list, or the lists of one row differ in length.
    /// </exception>
    public static List<Dictionary<string, string>> Explode(
        IReadOnlyList<Dictionary<string, string>> rows,
        IReadOnlyCollection<string> headers,
        IReadOnlyList<string> columns)
    {
        Check(headers, columns, "At least one column to explode must be given.");
        return [.. rows.SelectMany((row, index) => Explode(row, columns, index))];
    }

    /// <summary>The rows one row gives; <paramref name="index"/> is its position, for the message of one that cannot.</summary>
    internal static IEnumerable<Dictionary<string, string>> Explode(Dictionary<string, string> row, IReadOnlyList<string> columns, int index)
    {
        var lists = columns.Select(c => Elements(row.GetValueOrDefault(c, string.Empty), c, index)).ToList();

        var length = lists[0].Count;
        if (lists.Any(l => l.Count != length))
        {
            var lengths = string.Join(", ", columns.Select((c, i) => $"{c}={lists[i].Count}"));
            throw new ArgumentException(
                $"Row {index + 1}: the lists to explode must have the same length, but they have {lengths}.",
                nameof(columns));
        }

        // An empty list still gives its row, with the listed columns empty.
        for (var e = 0; e < Math.Max(length, 1); e++)
        {
            var copy = new Dictionary<string, string>(row);
            for (var c = 0; c < columns.Count; c++)
                copy[columns[c]] = e < length ? lists[c][e] : string.Empty;
            yield return copy;
        }
    }

    /// <summary>
    /// Each of <paramref name="columns"/> replaced, in place, by one column per position of its lists —
    /// <c>features</c> holding <c>[0.5,1]</c> becomes <c>features.0</c> and <c>features.1</c>, named by
    /// path as a Parquet struct's fields are. Every list of a column must have the same length; an
    /// empty cell leaves all its columns empty. An element that is itself a list stays JSON text.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A column is not in the data, a cell is not a JSON list, a column's lists differ in length, or a
    /// new column's name is already taken.
    /// </exception>
    public static (List<Dictionary<string, string>> Rows, List<string> Headers) SplitToColumns(
        IReadOnlyList<Dictionary<string, string>> rows,
        IReadOnlyList<string> headers,
        IReadOnlyList<string> columns)
    {
        var split = new Split(rows, headers, columns);
        return ([.. rows.Select(split.Row)], [.. split.Headers]);
    }

    private static void Check(IReadOnlyCollection<string> headers, IReadOnlyList<string> columns, string none)
    {
        if (columns.Count == 0)
            throw new ArgumentException(none, nameof(columns));
        foreach (var column in columns)
        {
            if (!headers.Contains(column))
                throw new ArgumentException($"Column '{column}' not found in data.", nameof(columns));
        }
    }

    /// <summary>List columns made ready to be split: the rows are gone through once for the length of the lists, and not kept.</summary>
    internal sealed class Split
    {
        private readonly IReadOnlyList<string> _headers;
        private readonly Dictionary<string, string[]> _made;

        public Split(IEnumerable<Dictionary<string, string>> rows, IReadOnlyList<string> headers, IReadOnlyList<string> columns)
        {
            Check(headers, columns, "At least one list column must be given.");
            _headers = headers;
            var widths = new Dictionary<string, int>();
            var index = 0;
            foreach (var row in rows)
            {
                foreach (var column in columns)
                {
                    var cell = row.GetValueOrDefault(column, string.Empty);
                    if (string.IsNullOrWhiteSpace(cell))
                        continue;
                    var count = Elements(cell, column, index).Count;
                    if (widths.TryAdd(column, count) || widths[column] == count)
                        continue;
                    throw new ArgumentException(
                        $"Row {index + 1}, column '{column}': a list of {count} where earlier rows have {widths[column]}; " +
                        "only lists of one length split into columns.", nameof(columns));
                }

                index++;
            }

            _made = columns.ToDictionary(column => column,
                column => Enumerable.Range(0, widths.GetValueOrDefault(column)).Select(i => $"{column}.{i}").ToArray());
            Headers = [.. headers.SelectMany(header => _made.TryGetValue(header, out var made) ? made : [header])];
            var clash = Headers.GroupBy(h => h, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
            if (clash is not null)
                throw new ArgumentException($"Splitting would make a second column named '{clash.Key}'.", nameof(columns));
        }

        /// <summary>The columns once split.</summary>
        public IReadOnlyList<string> Headers { get; }

        public Dictionary<string, string> Row(Dictionary<string, string> row)
        {
            var split = new Dictionary<string, string>(Headers.Count);
            foreach (var header in _headers)
            {
                var cell = row.GetValueOrDefault(header, string.Empty);
                if (!_made.TryGetValue(header, out var made))
                {
                    split[header] = cell;
                    continue;
                }

                // Its length was checked with the others'; only an empty cell has fewer elements than columns.
                var elements = Elements(cell, header, 0);
                for (var i = 0; i < made.Length; i++)
                    split[made[i]] = i < elements.Count ? elements[i] : string.Empty;
            }

            return split;
        }
    }

    private static List<string> Elements(string cell, string column, int rowIndex)
    {
        if (string.IsNullOrWhiteSpace(cell))
            return [];

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(cell);
        }
        catch (JsonException)
        {
            throw new ArgumentException(
                $"Row {rowIndex + 1}, column '{column}': '{Abbreviate(cell)}' is not a JSON list.", nameof(column));
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new ArgumentException(
                    $"Row {rowIndex + 1}, column '{column}': '{Abbreviate(cell)}' is not a JSON list.", nameof(column));

            return document.RootElement.EnumerateArray().Select(Text).ToList();
        }
    }

    private static string Text(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => element.GetRawText(),
    };

    private static string Abbreviate(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
