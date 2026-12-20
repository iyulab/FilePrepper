using FilePrepper.Utils;

namespace FilePrepper.Tasks.OneHotEncoding;

/// <summary>
/// Perform One-Hot Encoding on specified categorical columns.
/// </summary>
public class OneHotEncodingTask : BaseTask<OneHotEncodingOption>
{
    public OneHotEncodingTask(ILogger<OneHotEncodingTask> logger) : base(logger)
    {
    }

    protected override bool ColumnsDependOnTheRows => true;

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var categories = CategoriesOf(rows);
        var columns = categories.SelectMany(column => column.Value.Select(category => category.Column)).ToList();
        HeaderNames.RefuseTaken(columns, headers, "Rename the column that is in the way first.");
        List<string> output = [.. headers, .. columns];
        if (!Options.KeepOriginalColumns)
            output.RemoveAll(categories.ContainsKey);

        return new RowWork(output, record =>
        {
            foreach (var (column, made) in categories)
            {
                if (!record.TryGetValue(column, out var value))
                    continue;
                foreach (var (category, newColumn) in made)
                    record[newColumn] = value == category ? "1" : "0";
            }

            if (!Options.KeepOriginalColumns)
            {
                foreach (var column in categories.Keys)
                    record.Remove(column);
            }

            return record;
        });
    }

    /// <summary>The categories of each target column that get a column of their own ("Color" = "Red" gives "Color_Red").</summary>
    private Dictionary<string, List<(string Category, string Column)>> CategoriesOf(IEnumerable<Dictionary<string, string>> rows)
    {
        var seen = ColumnsNamed(Options.TargetColumns).ToDictionary(column => column, _ => new HashSet<string>(StringComparer.Ordinal));
        foreach (var row in rows)
        {
            foreach (var (column, values) in seen)
            {
                if (row.TryGetValue(column, out var value))
                    values.Add(value);
            }
        }

        return seen.ToDictionary(column => column.Key, column => column.Value
            .Order(StringComparer.Ordinal) // the same column order on every machine
            .Skip(Options.DropFirst ? 1 : 0)
            .Select(category => (category, $"{column.Key}_{category}"))
            .ToList());
    }
}
