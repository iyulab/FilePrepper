using FilePrepper.Utils;

namespace FilePrepper.Tasks.CreateLagFeatures;

/// <summary>
/// Create lag features from time series data for machine learning
/// </summary>
/// <remarks>
/// <para>
/// Within each group the rows are put in time order and a lag of <c>n</c> is the value <c>n</c> <em>rows</em> earlier in the
/// group - not the value <c>n</c> periods earlier, so a gap in the time column is not a gap in the lags. The time column is
/// read as numbers when every value is a number, as dates when every value is a date, and as text (ordinal) otherwise;
/// rows with the same time stay in file order. A blank time sorts first.
/// </para>
/// <para>The output has the group columns, the <c>KeepColumns</c>, the lag columns and the target column; the time column is in it only if it is a keep column.</para>
/// </remarks>
public class CreateLagFeaturesTask : BaseTask<CreateLagFeaturesOption>
{
    public CreateLagFeaturesTask(ILogger<CreateLagFeaturesTask> logger) : base(logger)
    {
    }

    /// <summary>
    /// A column of the output: the cell of a column of the input, in the row itself or a number of rows earlier in its group.
    /// </summary>
    private sealed record OutputColumn(string Name, string Source, int Lag);

    /// <summary>The group columns, the columns kept, one column per lag and the target.</summary>
    private List<OutputColumn> OutputColumns()
    {
        List<OutputColumn> columns = [.. Options.GroupByColumns.Select(AsItIs), .. Options.KeepColumns.Select(AsItIs)];
        columns.AddRange(Options.LagColumns.SelectMany(column => Options.LagPeriods.Select(period => new OutputColumn($"{column}_lag{period}", column, period))));
        if (!string.IsNullOrWhiteSpace(Options.TargetColumn))
            columns.Add(AsItIs(Options.TargetColumn));
        return [.. columns.DistinctBy(column => column.Name, StringComparer.Ordinal)];

        static OutputColumn AsItIs(string name) => new(name, name, 0);
    }

    /// <summary>
    /// A lag needs its group in time order, so the rows are held - but only the cells the output is made of, and the output is written
    /// as it is made.
    /// </summary>
    protected override async Task<bool> TryWriteRowsAsReadAsync(TaskContext context)
    {
        _logger.LogInformation("Reading input file: {InputPath}", context.InputPath);
        var (headers, rows) = await OpenTableAsync(context.InputPath);
        _originalHeaders = [.. headers];

        var columns = OutputColumns();
        await WriteRowsAsync(context.OutputPath!, [.. columns.Select(column => column.Name)], RowsWithLags(columns, headers, rows));
        return true;
    }

    private IEnumerable<string[]> RowsWithLags(List<OutputColumn> columns, IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        List<string> held = [.. columns.Select(column => column.Source).Append(Options.TimeColumn).Distinct(StringComparer.Ordinal)];
        var positions = held.Select(name => headers.ToList().IndexOf(name)).ToArray();
        var group = Options.GroupByColumns.Select(column => held.IndexOf(column)).ToArray();
        var time = held.IndexOf(Options.TimeColumn);
        var plan = columns.Select(column => (At: held.IndexOf(column.Source), column.Lag)).ToArray();

        var cells = new List<string[]>();
        var groups = new List<List<int>>();
        var groupOf = new Dictionary<string, (string[] Cells, List<int> Rows)>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var kept = Array.ConvertAll(positions, position => row[position]);
            var key = RowKey.Of(group.Select(at => kept[at]));
            if (!groupOf.TryGetValue(key, out var own))
            {
                own = (kept, []);
                groupOf.Add(key, own);
                groups.Add(own.Rows);
            }

            foreach (var at in group)
                kept[at] = own.Cells[at]; // one string for the group, not one for each of its rows
            own.Rows.Add(cells.Count);
            cells.Add(kept);
        }

        _logger.LogInformation("Creating lag features for {Count} records in {GroupCount} groups by {Columns}",
            cells.Count, groups.Count, string.Join(", ", Options.GroupByColumns));

        var inTimeOrder = ChooseTimeOrder(cells, time);
        var (made, repeatedTimes) = (0, 0);
        foreach (var members in groups)
        {
            var ordered = inTimeOrder(members).ToArray();
            for (var i = 0; i < ordered.Length; i++)
            {
                if (i > 0 && cells[ordered[i]][time] == cells[ordered[i - 1]][time])
                    repeatedTimes++;

                var output = Array.ConvertAll(plan, column => column.Lag <= i ? cells[ordered[i - column.Lag]][column.At] : string.Empty);
                if (Options.DropNullRows && plan.Zip(output).Any(item => item.First.Lag > 0 && string.IsNullOrWhiteSpace(item.Second)))
                    continue;

                made++;
                yield return output;
            }
        }

        SayWhatWasDone(cells.Count, made, cells.Count(row => string.IsNullOrWhiteSpace(row[time])), repeatedTimes);
    }

    private void SayWhatWasDone(int read, int made, int blankTimes, int repeatedTimes)
    {
        if (blankTimes > 0)
        {
            _logger.LogWarning("{Count} of {Total} row(s) have no value in time column '{Column}' and are placed first in their group",
                blankTimes, read, Options.TimeColumn);
        }

        if (repeatedTimes > 0)
        {
            _logger.LogWarning("{Count} row(s) repeat the time of the row before them in their group; they stay in file order, so which one is the lag of the next is the file's order",
                repeatedTimes);
        }

        _logger.LogInformation("Created {Count} records with lag features", made);
        if (Options.DropNullRows)
            _logger.LogInformation("Dropped {Count} rows with null lag values", read - made);
    }

    /// <summary>
    /// How the rows of a group are ordered by time, decided over the whole column so every group is ordered the same way: numbers
    /// when each value is a number, dates when each is a date. A text order puts "10" before "2", so it is the last resort and is said.
    /// </summary>
    private Func<List<int>, IEnumerable<int>> ChooseTimeOrder(List<string[]> cells, int time)
    {
        if (cells.All(row => string.IsNullOrWhiteSpace(row[time])))
            return rows => rows.OrderBy(row => cells[row][time], StringComparer.Ordinal);

        if (Times(text => NumberText.TryParse(text, out var number) ? number : null, double.NegativeInfinity) is { } numbers)
            return rows => rows.OrderBy(row => numbers[row]);

        if (Times<DateTime>(text => DateText.TryParse(text, out var date) ? date : null, DateTime.MinValue) is { } dates)
            return rows => rows.OrderBy(row => dates[row]);

        _logger.LogWarning(
            "Time column '{Column}' is neither all numbers nor all dates, so its values are ordered as text (\"10\" before \"2\")",
            Options.TimeColumn);
        return rows => rows.OrderBy(row => cells[row][time], StringComparer.Ordinal);

        // The time of every row, a blank one first; nothing when a cell is not such a time.
        T[]? Times<T>(Func<string, T?> read, T blank) where T : struct
        {
            var times = new T[cells.Count];
            for (var row = 0; row < times.Length; row++)
            {
                var text = cells[row][time];
                if (string.IsNullOrWhiteSpace(text))
                    times[row] = blank;
                else if (read(text) is { } value)
                    times[row] = value;
                else
                    return null;
            }

            return times;
        }
    }

    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        var errors = new List<string>();

        // Validate that required columns exist in the data
        var headers = GetFileHeaders(context.InputPath);

        foreach (var column in Options.GroupByColumns.Where(column => !headers.Contains(column)))
            errors.Add($"GroupByColumn '{column}' not found in input file");

        if (!headers.Contains(Options.TimeColumn))
        {
            errors.Add($"TimeColumn '{Options.TimeColumn}' not found in input file");
        }

        foreach (var lagCol in Options.LagColumns)
        {
            if (!headers.Contains(lagCol))
            {
                errors.Add($"LagColumn '{lagCol}' not found in input file");
            }
        }

        foreach (var column in Options.KeepColumns.Where(column => !headers.Contains(column)))
            errors.Add($"KeepColumn '{column}' not found in input file");

        if (!string.IsNullOrWhiteSpace(Options.TargetColumn) &&
            !headers.Contains(Options.TargetColumn))
        {
            errors.Add($"TargetColumn '{Options.TargetColumn}' not found in input file");
        }

        if (errors.Count == 0)
        {
            HeaderNames.RefuseTaken(
                Options.LagColumns.Distinct(StringComparer.Ordinal).SelectMany(column => Options.LagPeriods.Distinct().Select(period => $"{column}_lag{period}")),
                [.. Options.GroupByColumns, .. Options.KeepColumns, Options.TargetColumn ?? string.Empty],
                "Rename the column that is in the way first, or do not keep it.");
        }

        return [.. errors];
    }
}
