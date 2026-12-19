namespace FilePrepper.Tasks.Conditional;

/// <summary>Adds a column whose value is the result of the first condition each record meets; see <see cref="ConditionalOption"/>.</summary>
public class ConditionalTask : BaseTask<ConditionalOption>
{
    /// <summary>Creates the task.</summary>
    /// <param name="logger">Where progress is logged.</param>
    public ConditionalTask(ILogger<ConditionalTask> logger) : base(logger) { }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var conditions = ParsedConditions();
        foreach (var condition in conditions.Where(condition => !headers.Contains(condition.ColumnName)))
        {
            throw new ValidationException(
                $"Column '{condition.ColumnName}' referenced in condition not found in input data",
                ValidationExceptionErrorCode.General);
        }

        var outputColumn = Options.OutputColumn;
        long matched = 0, total = 0;
        return new RowWork(
            headers.Contains(outputColumn) ? headers : [.. headers, outputColumn],
            record =>
            {
                // The first condition that holds gives the value.
                var met = conditions.FirstOrDefault(condition =>
                    condition.Evaluate(record.GetValueOrDefault(condition.ColumnName, string.Empty)));
                total++;
                if (met is not null)
                    matched++;
                record[outputColumn] = met is null ? Options.ElseValue : met.ResultValue;
                return record;
            },
            () => _logger.LogInformation(
                "✓ Conditional column '{Column}' created: {MatchCount} matches, {ElseCount} else values, {TotalCount} total",
                outputColumn, matched, total - matched, total));
    }

    private List<ConditionalExpression> ParsedConditions()
    {
        try
        {
            return Options.Conditions.Select(ConditionalExpression.Parse).ToList();
        }
        catch (Exception ex)
        {
            throw new ValidationException($"Failed to parse conditions: {ex.Message}", ValidationExceptionErrorCode.General);
        }
    }

    protected override IEnumerable<string> GetRequiredColumns() => Array.Empty<string>();

    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        return Array.Empty<string>();
    }
}
