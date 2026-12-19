namespace FilePrepper.Tasks.RenameColumns;

public class RenameColumnsTask : BaseTask<RenameColumnsOption>
{
    public RenameColumnsTask(ILogger<RenameColumnsTask> logger) : base(logger)
    {
    }

    /// <summary>The named columns must exist unless <c>IgnoreMissingColumns</c> is set.</summary>
    protected override IEnumerable<string> GetRequiredColumns() => Options.IgnoreMissingColumns ? [] : Options.RenameMap.Keys;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        // Renaming a column that is not there is skipped, but a mistyped name leaves the column as it was: say so.
        WarnOfNamesNotInTheInput(Options.RenameMap.Keys, "nothing to rename");

        var renamed = headers.Select(column => Options.RenameMap.GetValueOrDefault(column, column)).ToList();
        var repeated = renamed.GroupBy(column => column).Where(column => column.Count() > 1).Select(column => column.Key).ToList();
        if (repeated.Count > 0)
        {
            throw new ValidationException(
                $"Renaming would leave more than one column named: {string.Join(", ", repeated)}", ValidationExceptionErrorCode.General);
        }

        return new RowWork(renamed, record =>
        {
            var row = new Dictionary<string, string>(renamed.Count);
            for (var i = 0; i < renamed.Count; i++)
                row[renamed[i]] = record.GetValueOrDefault(headers[i], string.Empty);
            return row;
        });
    }
}
