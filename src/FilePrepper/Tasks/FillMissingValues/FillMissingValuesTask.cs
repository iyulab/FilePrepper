namespace FilePrepper.Tasks.FillMissingValues;

/// <summary>Fills the empty cells of columns, in place or in a column added beside each (<see cref="FillMissingValuesOption.AppendToSource"/>).</summary>
public class FillMissingValuesTask : BaseTask<FillMissingValuesOption>
{
    public FillMissingValuesTask(ILogger<FillMissingValuesTask> logger) : base(logger)
    {
    }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var added = Options.AppendToSource ? AddedColumns(headers) : [];
        var fill = ColumnStep.Prepare(Options.FillMethods.Select(method => FillStep.For(method, Options.DefaultValue ?? string.Empty)), rows);
        if (added.Count == 0)
            return new RowWork(headers, fill);

        return new RowWork([.. headers, .. added.Select(column => column.Name)], record =>
        {
            var filled = fill(new Dictionary<string, string>(record));
            foreach (var (source, name) in added)
                record[name] = filled.GetValueOrDefault(source, string.Empty);
            return record;
        });
    }

    /// <summary>The column that is added for each filled one.</summary>
    private List<(string Source, string Name)> AddedColumns(IReadOnlyList<string> headers)
    {
        List<(string Source, string Name)> added = [.. Options.FillMethods.Select(method => method.ColumnName).Distinct(StringComparer.Ordinal)
            .Select(column => (column, Options.OutputColumnTemplate!.Replace("{column}", column)))];
        var taken = added.GroupBy(column => column.Name, StringComparer.Ordinal)
            .Where(made => made.Count() > 1 || headers.Contains(made.Key, StringComparer.Ordinal))
            .Select(made => $"'{made.Key}'")
            .ToList();
        return taken.Count == 0
            ? added
            : throw new ValidationException(
                $"The filled column cannot be named {string.Join(", ", taken)}: another column has that name. " +
                "Put {column} in the output column template.", ValidationExceptionErrorCode.General);
    }

    protected override IEnumerable<string> GetRequiredColumns()
    {
        return Options.FillMethods.Select(m => m.ColumnName).Union(Options.TargetColumns);
    }
}
