namespace FilePrepper.Tasks.AddColumns;

public class AddColumnsTask : BaseTask<AddColumnsOption>
{
    public AddColumnsTask(ILogger<AddColumnsTask> logger) : base(logger)
    {
    }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var duplicateColumns = Options.NewColumns.Keys.Where(headers.Contains).ToList();
        if (duplicateColumns.Count > 0)
        {
            var warning = $"Duplicate column names found: {string.Join(", ", duplicateColumns)}";
            _logger.LogWarning(warning);

            if (!Options.IgnoreErrors)
            {
                throw new ValidationException(warning, ValidationExceptionErrorCode.General);
            }

            _logger.LogWarning("Skipping duplicate columns and continuing with valid columns");
        }

        var added = Options.NewColumns.Where(column => !headers.Contains(column.Key)).ToList();
        return new RowWork([.. headers, .. added.Select(column => column.Key)], record =>
        {
            foreach (var (column, value) in added)
                record[column] = value;
            return record;
        });
    }
}
