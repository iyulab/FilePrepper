using FilePrepper.Utils;

namespace FilePrepper.Tasks.RemoveColumns;

public class RemoveColumnsTask : BaseTask<RemoveColumnsOption>
{
    public RemoveColumnsTask(ILogger<RemoveColumnsTask> logger) : base(logger)
    {
    }

    /// <summary>The named columns must exist unless <c>IgnoreMissingColumns</c> is set.</summary>
    protected override IEnumerable<string> GetRequiredColumns() => Options.IgnoreMissingColumns ? [] : Options.RemoveColumns;

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    /// <summary>What a column holds cannot be judged by a table with no rows.</summary>
    protected override bool ColumnsDependOnTheRows => Options.Where is { Count: > 0 };

    /// <summary>The columns a <see cref="RemoveColumnsOption.ReportOnly"/> run found and why; null for any other run.</summary>
    public ColumnReport? Report { get; private set; }

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        // Removing a column that is not there is not an error (the same list can be applied to files that differ),
        // but a mistyped name leaves the column in the file, so the names that matched nothing are said.
        var conditions = (Options.Where ?? []).Select(ColumnCondition.Parse).ToList();
        IReadOnlyList<ColumnFacts> facts = conditions.Count == 0 && !Options.ReportOnly
            ? []
            : ColumnFacts.Of(headers, rows, Options.ReportOnly ? int.MaxValue : conditions.Max(condition => condition.DistinctNeeded));
        var found = facts.Where(column => conditions.Count > 0 && conditions.TrueForAll(condition => condition.Holds(column)));
        WarnOfNamesNotInTheInput(Options.RemoveColumns ?? [], "nothing to remove", found.Select(column => column.Column));

        var removed = NamedColumns!.Matched;
        if (Options.ReportOnly)
        {
            var named = ColumnsNamed(Options.RemoveColumns);
            Report = new ColumnReport(facts.Count == 0 ? 0 : facts[0].Rows, headers.Count, [.. facts
                .Where(column => removed.Contains(column.Column, StringComparer.Ordinal))
                .Select(column => new ColumnFinding(column.Column,
                    named.Contains(column.Column, StringComparer.Ordinal) ? "named" : string.Join(" and ", conditions),
                    column.Distinct, column.Missing))]);
        }

        return new RowWork(headers.Except(removed).ToList(), record =>
        {
            foreach (var column in removed)
                record.Remove(column);
            return record;
        });
    }
}
