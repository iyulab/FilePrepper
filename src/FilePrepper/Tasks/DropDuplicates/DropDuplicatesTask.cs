namespace FilePrepper.Tasks.DropDuplicates;

public class DropDuplicatesTask : BaseTask<DropDuplicatesOption>
{
    public DropDuplicatesTask(ILogger<DropDuplicatesTask> logger) : base(logger)
    {
    }

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var columns = Options.SubsetColumnsOnly ? ColumnsNamed(Options.TargetColumns) : headers;
        _logger.LogInformation("Checking duplicates using columns: {Columns}", string.Join(", ", columns));

        string KeyOf(Dictionary<string, string> row) => RowKey.Of(columns.Select(column => row.GetValueOrDefault(column, string.Empty)));

        var removed = 0;
        var keeps = Options.KeepFirst ? FirstOfEach() : LastOfEach(rows.Select(KeyOf));
        return new RowWork(headers, row =>
        {
            if (keeps(KeyOf(row)))
                return row;
            removed++;
            return null;
        }, () => _logger.LogInformation("Removed {Count} duplicate records", removed));
    }

    private static Func<string, bool> FirstOfEach() => new HashSet<string>(StringComparer.Ordinal).Add;

    private static Func<string, bool> LastOfEach(IEnumerable<string> keys)
    {
        var last = new Dictionary<string, long>(StringComparer.Ordinal);
        long position = 0;
        foreach (var key in keys)
            last[key] = position++;

        position = 0;
        return key => last[key] == position++;
    }

    protected override IEnumerable<string> GetRequiredColumns()
    {
        return Options.SubsetColumnsOnly ? Options.TargetColumns : Array.Empty<string>();
    }
}
