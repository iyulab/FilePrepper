using FilePrepper.Pipeline;
using FilePrepper.Utils;

namespace FilePrepper.Tasks.WindowOps;

/// <summary>
/// Window operations task for time-series resampling and rolling aggregations
/// </summary>
public class WindowTask : BaseTask<WindowOption>
{
    public WindowTask(ILogger<WindowTask> logger) : base(logger) { }

    protected override bool TakesColumnPatterns => true;

    protected override IEnumerable<string> GetRequiredColumns() =>
        Options.Type == WindowType.Resample && !string.IsNullOrEmpty(Options.TimeColumn)
            ? [.. Options.TargetColumns ?? [], Options.TimeColumn]
            : Options.TargetColumns ?? [];

    /// <summary>A rolling window needs the rows it covers; a resampled one is of rows that may be anywhere in the file.</summary>
    protected override bool WorksRowByRow => Options.Type == WindowType.Rolling;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        SayWhatIsDone();
        _logger.LogInformation("  Window size: {Size} rows", Options.WindowSize);
        _logger.LogInformation("  Output suffix: {Suffix}", Options.OutputSuffix);

        var windows = ColumnsNamed(Options.TargetColumns)
            .Select(column => new RollingWindow(column, column + Options.OutputSuffix, Options.WindowSize)).ToList();
        HeaderNames.RefuseTaken(windows.Select(window => window.Output), headers, "Give another suffix.");
        var read = 0L;
        return new RowWork([.. headers, .. windows.Select(window => window.Output)], row =>
        {
            read++;
            foreach (var window in windows)
                row[window.Output] = window.Next(row.GetValueOrDefault(window.Column), Options.Method);
            return row;
        }, () =>
        {
            foreach (var window in windows.Where(window => read > 0 && !window.HadANumber))
                WarnOfNoNumbers(window.Column, window.Output);
            _logger.LogInformation("✓ Processed {InputCount} rows", read);
        });
    }

    /// <summary>The last cells of one column, each as a number or as nothing.</summary>
    private sealed class RollingWindow(string column, string output, int size)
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

    private void WarnOfNoNumbers(string column, string output) => _logger.LogWarning(
        "Column '{Column}' has no numeric value to aggregate, so '{Output}' is empty in every row (is the name right, and is the column numeric?)",
        column, output);

    private void SayWhatIsDone()
    {
        _logger.LogInformation("Starting Window operation: {Type}", Options.Type);
        _logger.LogInformation("  Aggregation method: {Method}", Options.Method);
        _logger.LogInformation("  Target columns: {Columns}", string.Join(", ", Options.TargetColumns ?? Array.Empty<string>()));
    }

    protected override Task<List<Dictionary<string, string>>> ProcessRecordsAsync(List<Dictionary<string, string>> records) =>
        WorksRowByRow ? base.ProcessRecordsAsync(records) : Task.FromResult(Resample(records));

    private List<Dictionary<string, string>> Resample(List<Dictionary<string, string>> records)
    {
        SayWhatIsDone();
        WarnOfRowsWithoutATime(records);
        var result = ApplyResample(DataPipeline.FromData(records));

        // Convert back to records. Every record carries every column of the result: the writer takes its header from the
        // records, and a resampled window that had no value for a column left the key out, so a column empty in the
        // first window was missing from the file altogether, the later windows' values with it.
        var dataFrame = result.ToDataFrame();
        var columns = dataFrame.ColumnNames.Distinct(StringComparer.Ordinal).ToList();
        var processedRecords = dataFrame.Rows
            .Select(row => columns.ToDictionary(
                column => column,
                column => row.TryGetValue(column, out var value) ? value : string.Empty))
            .ToList();

        if (records.Count > 0 && processedRecords.Count == 0)
        {
            throw new InvalidOperationException(
                $"None of the {records.Count} row(s) has a time in column '{Options.TimeColumn}' that can be read, so there is no window to resample.");
        }

        foreach (var column in ColumnsNamed(Options.TargetColumns))
        {
            if (processedRecords.Count > 0 && processedRecords.All(record => string.IsNullOrEmpty(record.GetValueOrDefault(column))))
                WarnOfNoNumbers(column, column);
        }

        _logger.LogInformation("✓ Processed {InputCount} rows → {OutputCount} rows",
            records.Count, processedRecords.Count);

        return processedRecords;
    }

    /// <summary>
    /// A row whose time cell is empty or unreadable belongs to no window and is left out of the result: say how many, and
    /// which value was first, rather than let the aggregates quietly describe fewer rows than the file has.
    /// </summary>
    private void WarnOfRowsWithoutATime(List<Dictionary<string, string>> records)
    {
        if (string.IsNullOrEmpty(Options.TimeColumn))
            return;

        var left = records
            .Select((record, index) => (record, index))
            .Where(item => !ResampleWindow.HasReadableTime(item.record, Options.TimeColumn!))
            .ToList();
        if (left.Count == 0)
            return;

        var first = left[0];
        _logger.LogWarning(
            "{Count} of {Total} row(s) left out: no readable time in column '{Column}' (first: data row {Row}, value '{Value}')",
            left.Count, records.Count, Options.TimeColumn, first.index + 1, first.record.GetValueOrDefault(Options.TimeColumn!, string.Empty));
    }

    private DataPipeline ApplyResample(DataPipeline pipeline)
    {
        if (string.IsNullOrEmpty(Options.TimeColumn))
        {
            throw new ArgumentException("TimeColumn is required for Resample operation");
        }

        if (string.IsNullOrEmpty(Options.Window))
        {
            throw new ArgumentException("Window is required for Resample operation");
        }

        _logger.LogInformation("  Time column: {TimeColumn}", Options.TimeColumn);
        _logger.LogInformation("  Window: {Window}", Options.Window);

        return pipeline.Resample(
            Options.TimeColumn!,
            Options.Window!,
            Options.Method,
            [.. ColumnsNamed(Options.TargetColumns)]
        );
    }
}
