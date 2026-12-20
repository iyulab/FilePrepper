using FilePrepper.Utils;

namespace FilePrepper.Tasks.WindowOps;

/// <summary>The last cells of one column, each as a number or as nothing.</summary>
internal sealed class RollingWindow(string column, string output, int size)
{
    private readonly Queue<double?> _cells = new();

    public string Column => column;

    public string Output => output;

    public bool HadANumber { get; private set; }

    /// <summary>The value for the next row, whose cell this is.</summary>
    public string Next(string? cell, AggregationMethod method)
    {
        _cells.Enqueue(CsvUtils.TryParseNumeric(cell, out var number) ? number : null);
        if (_cells.Count > size)
            _cells.Dequeue();

        var numbers = _cells.OfType<double>().ToList();
        if (numbers.Count == 0)
            return string.Empty;
        HadANumber = true;
        return NumberText.Format(Aggregations.Compute(numbers, method, sample: false));
    }
}
