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
        string.IsNullOrEmpty(Options.TimeColumn)
            ? [.. Options.TargetColumns ?? [], .. Options.GroupByColumns]
            : [.. Options.TargetColumns ?? [], .. Options.GroupByColumns, Options.TimeColumn];

    /// <summary>A rolling window needs the rows it covers; a resampled one is of rows that may be anywhere in the file.</summary>
    protected override bool WorksRowByRow => Options.Type == WindowType.Rolling;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        SayWhatIsDone();
        _logger.LogInformation("  Window size: {Size} rows", Options.WindowSize);
        _logger.LogInformation("  Output suffix: {Suffix}", Options.OutputSuffix);

        var windows = ColumnsNamed(Options.TargetColumns)
            .Select(column => new RollingWindow(column, column + Options.OutputSuffix, Options.WindowSize, Options.Offset)).ToList();
        HeaderNames.RefuseTaken(windows.Select(window => window.Output), headers, "Give another suffix.");
        var lastTimes = new Dictionary<string, (string Text, double? Number, DateTime Date)>(StringComparer.Ordinal);
        var read = 0L;
        return new RowWork([.. headers, .. windows.Select(window => window.Output)], row =>
        {
            read++;
            var group = RowKey.Of(Options.GroupByColumns.Select(column => row.GetValueOrDefault(column, string.Empty)));
            if (!string.IsNullOrEmpty(Options.TimeColumn))
                RefuseGoingBack(lastTimes, group, row.GetValueOrDefault(Options.TimeColumn, string.Empty), read);
            foreach (var window in windows)
                row[window.Output] = window.Next(group, row.GetValueOrDefault(window.Column), Options.Method);
            return row;
        }, () =>
        {
            foreach (var window in windows.Where(window => read > 0 && !window.HadANumber))
                WarnOfNoNumbers(window.Column, window.Output);
            _logger.LogInformation("✓ Processed {InputCount} rows", read);
        });
    }

    /// <summary>A window of the rows before a row is of the past only when the rows stand in the order of time.</summary>
    private void RefuseGoingBack(Dictionary<string, (string Text, double? Number, DateTime Date)> lastTimes, string group, string text, long row)
    {
        var date = default(DateTime);
        double? number = NumberText.TryParse(text, out var read) ? read : null;
        if (number is null && !DateText.TryParse(text, out date))
            throw new InvalidOperationException($"Data row {row} has no readable time in column '{Options.TimeColumn}' ('{text}'), so the order of the rows cannot be checked.");
        if (lastTimes.TryGetValue(group, out var last))
        {
            if (last.Number is null != number is null)
                throw new InvalidOperationException($"Column '{Options.TimeColumn}' holds both numbers and dates ('{last.Text}', then '{text}' in data row {row}), so the order of the rows cannot be checked.");
            if (number is { } now ? now < last.Number : date < last.Date)
                throw new InvalidOperationException(
                    $"Data row {row} ('{text}') is earlier than the row before it{(Options.GroupByColumns.Length > 0 ? " in its group" : "")} ('{last.Text}'). A rolling window reads the rows in the file's order: "
                    + $"sort the file by '{Options.TimeColumn}'{(Options.GroupByColumns.Length > 0 ? "" : ", or name the columns that tell its series apart (--group-by)")}.");
        }

        lastTimes[group] = (text, number, date);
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
            [.. ColumnsNamed(Options.TargetColumns)],
            Options.GroupByColumns
        );
    }
}
