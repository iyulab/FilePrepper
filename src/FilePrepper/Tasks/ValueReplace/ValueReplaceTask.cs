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
        var replacers = Options.ReplaceMethods.Select(method => method.Replacer()).ToList();
        return new RowWork(headers, record =>
        {
            foreach (var replace in replacers)
                replace(record);

            return record;
        });
    }
}
