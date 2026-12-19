namespace FilePrepper.Tasks.ValueReplace;

public class ValueReplaceTask : BaseTask<ValueReplaceOption>
{
    public ValueReplaceTask(ILogger<ValueReplaceTask> logger) : base(logger)
    {
    }

    protected override IEnumerable<string> GetRequiredColumns() => Options.ReplaceMethods.Select(method => method.ColumnName);

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        return new RowWork(headers, record =>
        {
            foreach (var method in Options.ReplaceMethods)
            {
                if (record.TryGetValue(method.ColumnName, out var value) && method.Replacements.TryGetValue(value, out var replacement))
                    record[method.ColumnName] = replacement;
            }

            return record;
        });
    }
}
