using FilePrepper.Utils;

namespace FilePrepper.Tasks.SplitList;

/// <summary>
/// Splits list columns of one length into one column per position — see
/// <see cref="ListColumns.SplitToColumns"/>.
/// </summary>
public class SplitListTask : BaseTask<SplitListOption>
{
    public SplitListTask(ILogger<SplitListTask> logger) : base(logger)
    {
    }

    protected override bool ColumnsDependOnTheRows => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var split = new ListColumns.Split(rows, headers, Options.Columns);
        _logger.LogInformation("Split {Count} list column(s): the table has {Width} columns", Options.Columns.Count, split.Headers.Count);
        return new RowWork(split.Headers, split.Row);
    }

    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        var headers = GetFileHeaders(context.InputPath!);
        return Options.Columns
            .Where(c => !headers.Contains(c))
            .Select(c => $"Column '{c}' not found in input file")
            .ToArray();
    }
}
