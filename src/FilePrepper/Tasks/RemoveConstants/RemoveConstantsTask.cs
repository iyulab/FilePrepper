using FilePrepper.Utils;
using Microsoft.Extensions.Logging;

namespace FilePrepper.Tasks.RemoveConstants;

/// <summary>
/// Removes the columns that carry no variety: every row holds the same value, or — with a
/// <see cref="RemoveConstantsOption.UniqueRatioThreshold"/> — the column has few distinct values for
/// the number of rows.
/// </summary>
/// <remarks>
/// A column's values are compared exactly, as text: <c>1</c> and <c>1.0</c>, or <c>a</c> and <c>A</c>,
/// are different values. An empty cell is a value like any other, so a column that is empty in every
/// row is constant, while a column holding one value and some empty cells has two values and stays.
/// <para>
/// The ratio is distinct values ÷ rows. It measures how many different values a column has, not how
/// much one value dominates: a three-level category over 10,000 rows has a ratio of 0.03 % and is
/// removed at a threshold of 0.01, and a column that is 99 % one value but has many rare values stays.
/// </para>
/// <para>
/// A table that would be left with no column is refused (every column of a one-row file is constant):
/// the output would otherwise be a placeholder header over blank lines, written as if it had worked.
/// </para>
/// </remarks>
public class RemoveConstantsTask : BaseTask<RemoveConstantsOption>
{
    public RemoveConstantsTask(ILogger<RemoveConstantsTask> logger) : base(logger)
    {
    }

    /// <summary>
    /// The columns the last run found constant or low-variety, in file order, and why. The log says the same, but a log is what
    /// <c>--quiet</c> turns off, and a report-only run that reports nothing has done nothing.
    /// </summary>
    public ColumnReport? Report { get; private set; }

    /// <summary>The names of the columns the last run found.</summary>
    public IReadOnlyList<string> FoundColumns => [.. (Report?.Columns ?? []).Select(found => found.Column)];

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        // Whether there is more than one value is settled by the second; only a share of the rows, or a report, needs them counted.
        var facts = ColumnFacts.Of(headers, rows, Options.UniqueRatioThreshold > 0 || Options.ReportOnly ? int.MaxValue : 2);
        var read = facts.Count == 0 ? 0 : facts[0].Rows;
        if (read == 0)
            _logger.LogWarning("No records to process");

        var found = facts
            .Where(column => read > 0 && (column.Distinct <= 1 || (double)column.Distinct / read <= Options.UniqueRatioThreshold))
            .Select(column => new ColumnFinding(column.Column, column.Distinct <= 1 ? "constant" : "low-variety", column.Distinct, column.Missing))
            .ToList();
        Report = new ColumnReport(read, headers.Count, found);
        foreach (var column in found)
        {
            _logger.LogInformation("Column '{Column}' is {Reason} ({UniqueCount} unique value(s) in {Rows} row(s))",
                column.Column, column.Reason, column.Distinct, read);
        }

        _logger.LogInformation("Found {Count} constant/low-variety column(s)", found.Count);

        if (!Options.ReportOnly && found.Count > 0 && found.Count == headers.Count)
        {
            throw new InvalidOperationException(
                $"All {headers.Count} column(s) are constant or low-variety, so removing them would leave an empty table " +
                $"({read} row(s) read). Use --report-only to list the columns, or lower the threshold.");
        }

        return new RowWork([.. headers.Except(found.Select(column => column.Column))], record =>
        {
            foreach (var column in found)
                record.Remove(column.Column);
            return record;
        });
    }
}
