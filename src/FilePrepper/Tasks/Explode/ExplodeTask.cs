using FilePrepper.Utils;

namespace FilePrepper.Tasks.Explode;

/// <summary>
/// Turns list columns (a list per cell, as JSON text) into one row per element — see
/// <see cref="ListColumns"/>.
/// </summary>
public class ExplodeTask : BaseTask<ExplodeOption>
{
    public ExplodeTask(ILogger<ExplodeTask> logger) : base(logger)
    {
    }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var (read, made) = (0, 0L);
        IEnumerable<Dictionary<string, string>> Make(Dictionary<string, string> record)
        {
            foreach (var row in ListColumns.Explode(record, Options.Columns, read++))
            {
                made++;
                yield return row;
            }
        }

        return new RowWork(headers, Make, () => _logger.LogInformation("Explode complete: {InputRows} rows → {OutputRows} rows", read, made));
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
