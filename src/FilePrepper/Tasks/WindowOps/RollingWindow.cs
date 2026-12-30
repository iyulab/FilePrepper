using FilePrepper.Utils;

namespace FilePrepper.Tasks.WindowOps;

/// <summary>
/// The last cells of one column in each group of rows, each as a number or as nothing: a window of <paramref name="size"/> rows that ends
/// <paramref name="offset"/> rows before the one it is for.
/// </summary>
internal sealed class RollingWindow(string column, string output, int size, int offset = 0)
{
    private readonly Dictionary<string, Queue<double?>> _cells = new(StringComparer.Ordinal);

    public string Column => column;

    public string Output => output;

    public bool HadANumber { get; private set; }

    /// <summary>The value for the next row of <paramref name="group"/>, whose cell this is.</summary>
    public string Next(string group, string? cell, AggregationMethod method)
    {
        if (!_cells.TryGetValue(group, out var cells))
            _cells.Add(group, cells = new Queue<double?>());
        cells.Enqueue(CsvUtils.TryParseNumeric(cell, out var number) ? number : null);
        if (cells.Count > (long)size + offset)
            cells.Dequeue();

        var numbers = cells.Take(cells.Count - offset).OfType<double>().ToList();
        if (numbers.Count == 0)
            return string.Empty;
        HadANumber = true;
        return NumberText.Format(Aggregations.Compute(numbers, method, sample: false));
    }
}
