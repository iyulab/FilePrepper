namespace FilePrepper.Tasks.RemoveColumns;

public class RemoveColumnsTask : BaseTask<RemoveColumnsOption>
{
    public RemoveColumnsTask(ILogger<RemoveColumnsTask> logger) : base(logger)
    {
    }

    /// <summary>The named columns must exist unless <c>IgnoreMissingColumns</c> is set.</summary>
    protected override IEnumerable<string> GetRequiredColumns() => Options.IgnoreMissingColumns ? [] : Options.RemoveColumns;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        // Removing a column that is not there is not an error (the same list can be applied to files that differ),
        // but a mistyped name leaves the column in the file, so the names that matched nothing are said.
        WarnOfNamesNotInTheInput(Options.RemoveColumns, "nothing to remove");

        return new RowWork(headers.Except(Options.RemoveColumns).ToList(), record =>
        {
            foreach (var column in Options.RemoveColumns)
                record.Remove(column);
            return record;
        });
    }
}
