namespace FilePrepper.Tasks.Unpivot;

/// <summary>
/// Task that performs unpivot (wide-to-long) transformation on data
/// Converts multiple column groups into rows with index and value columns
/// </summary>
public class UnpivotTask : BaseTask<UnpivotOption>
{
    public UnpivotTask(ILogger<UnpivotTask> logger) : base(logger)
    {
    }

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        _logger.LogInformation("Starting unpivot transformation");
        _logger.LogInformation("Base columns: {BaseColumns}", string.Join(", ", Options.BaseColumns));
        _logger.LogInformation("Column groups to unpivot: {GroupCount}", Options.ColumnGroups.Count);

        var (wide, made, skipped) = (0L, 0L, 0L);
        IEnumerable<Dictionary<string, string>> Make(Dictionary<string, string> record)
        {
            wide++;
            for (var i = 0; i < Options.ColumnGroups.Count; i++)
            {
                var row = RowOf(record, i);
                if (Options.SkipEmptyRows && IsEmptyRow(row))
                {
                    skipped++;
                    continue;
                }

                made++;
                yield return row;
            }
        }

        string[] columns = [.. Options.BaseColumns, Options.IndexColumnName, .. Options.ValueColumnNames];
        return new RowWork([.. columns.Distinct(StringComparer.Ordinal)], Make, () =>
        {
            _logger.LogInformation("Unpivot complete: {InputRows} wide rows → {OutputRows} long rows", wide, made);
            if (skipped > 0)
                _logger.LogInformation("Skipped {SkippedRows} empty rows", skipped);
        });
    }

    /// <summary>The long row that one group of columns makes of a wide one.</summary>
    private Dictionary<string, string> RowOf(Dictionary<string, string> record, int groupIndex)
    {
        var group = Options.ColumnGroups[groupIndex];
        var row = new Dictionary<string, string>();
        foreach (var column in Options.BaseColumns)
            row[column] = record.GetValueOrDefault(column, string.Empty);
        row[Options.IndexColumnName] = group.IndexValue ?? (groupIndex + 1).ToString();
        for (var i = 0; i < group.Columns.Count; i++)
            row[Options.ValueColumnNames[i]] = record.GetValueOrDefault(group.Columns[i], string.Empty);
        return row;
    }

    private bool IsEmptyRow(Dictionary<string, string> row)
    {
        // Check if all value columns are empty or zero
        return Options.ValueColumnNames.All(valueColumn =>
        {
            var value = row.GetValueOrDefault(valueColumn, string.Empty);
            return string.IsNullOrWhiteSpace(value) || value == "0";
        });
    }

    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        var errors = new List<string>();

        // Read headers to validate column existence
        var headers = GetFileHeaders(context.InputPath!);

        // Validate base columns exist
        foreach (var baseColumn in Options.BaseColumns)
        {
            if (!headers.Contains(baseColumn))
            {
                errors.Add($"Base column '{baseColumn}' not found in input file");
            }
        }

        // Validate column group columns exist
        foreach (var (group, groupIndex) in Options.ColumnGroups.Select((g, i) => (g, i)))
        {
            foreach (var column in group.Columns)
            {
                if (!headers.Contains(column))
                {
                    if (!Options.IgnoreErrors)
                    {
                        errors.Add($"Column '{column}' in group {groupIndex + 1} not found in input file");
                    }
                    else
                    {
                        _logger.LogWarning("Column '{Column}' in group {GroupIndex} not found in input file (ignored)",
                            column, groupIndex + 1);
                    }
                }
            }
        }

        return [.. errors];
    }
}
