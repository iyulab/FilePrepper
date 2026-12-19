namespace FilePrepper.Tasks.Aggregate;

public class AggregateTask : BaseTask<AggregateOption>
{
    public AggregateTask(ILogger<AggregateTask> logger) : base(logger)
    {
    }

    /// <summary>
    /// The aggregates need running values per group and no row twice. Appending them to the source does: each row is written with
    /// the values of its whole group.
    /// </summary>
    protected override bool CanReadRowsOnce => !Options.AppendToSource;

    protected override List<Dictionary<string, string>> ProcessRowsOnce(DelimitedRows rows)
    {
        var groups = new Groups(Options);
        var keyPositions = groups.KeyColumns.Select(rows.PositionOf).ToArray();
        var valuePositions = groups.ValueColumns.Select(rows.PositionOf).ToArray();
        var key = new string[keyPositions.Length];
        var cells = new string[valuePositions.Length];
        while (rows.Read())
        {
            for (var i = 0; i < key.Length; i++)
                key[i] = rows.Cell(keyPositions[i]);
            for (var i = 0; i < cells.Length; i++)
                cells[i] = rows.Cell(valuePositions[i]);
            groups.Add(key, cells);
        }

        WarnOfCellsLeftOut(groups);
        return [.. groups.All.Select(group => ResultOf(groups, group))];
    }

    protected override Task<List<Dictionary<string, string>>> ProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        var groups = new Groups(Options);
        var groupOf = new Group[Options.AppendToSource ? records.Count : 0];
        var key = new string[groups.KeyColumns.Length];
        var cells = new string[groups.ValueColumns.Length];
        for (var r = 0; r < records.Count; r++)
        {
            for (var i = 0; i < key.Length; i++)
                key[i] = records[r][groups.KeyColumns[i]];
            for (var i = 0; i < cells.Length; i++)
                cells[i] = records[r][groups.ValueColumns[i]];
            var group = groups.Add(key, cells);
            if (Options.AppendToSource)
                groupOf[r] = group;
        }

        WarnOfCellsLeftOut(groups);
        if (!Options.AppendToSource)
            return Task.FromResult<List<Dictionary<string, string>>>([.. groups.All.Select(group => ResultOf(groups, group))]);

        var results = groups.All.ToDictionary(group => group, group => ResultOf(groups, group));
        for (var r = 0; r < records.Count; r++)
        {
            foreach (var (column, value) in results[groupOf[r]].Where(cell => !Options.GroupByColumns.Contains(cell.Key)))
                records[r][column] = value;
        }

        return Task.FromResult(records);
    }

    private Dictionary<string, string> ResultOf(Groups groups, Group group)
    {
        var result = new Dictionary<string, string>();
        for (var i = 0; i < groups.KeyColumns.Length; i++)
            result[groups.KeyColumns[i]] = group.Key[i];

        foreach (var aggregate in Options.AggregateColumns)
        {
            // With no values a function other than a count has nothing to give and leaves the cell empty.
            if (group.Values[groups.PositionOf(aggregate.ColumnName)].ValueOf(aggregate.Function) is { } value)
                result[GetAggregateColumnName(aggregate)] = NumberText.Format(value);
        }

        return result;
    }

    private void WarnOfCellsLeftOut(Groups groups)
    {
        for (var i = 0; i < groups.ValueColumns.Length; i++)
        {
            if (groups.LeftOut[i] is { Count: > 0 } leftOut)
            {
                _logger.LogWarning("{Count} cell(s) of column '{Column}' are not numbers and were left out of the aggregate (first: '{Example}')",
                    leftOut.Count, groups.ValueColumns[i], leftOut.Example);
            }
        }
    }

    /// <summary>The groups in the order they first appear, each with the running values of the columns that are aggregated.</summary>
    private sealed class Groups
    {
        /// <summary>
        /// What joins the values of a row's group columns into one key. It was <c>|</c>, so a value that held one split into two
        /// group columns' worth and ("a|b","c") became the group of ("a","b|c"); a unit separator is not in a data cell.
        /// </summary>
        private const char KeySeparator = '\u001F';

        private readonly Dictionary<string, Group> _byKey = new(StringComparer.Ordinal);
        private readonly bool[] _readsNumbers;

        public Groups(AggregateOption options)
        {
            KeyColumns = options.GroupByColumns;
            ValueColumns = [.. options.AggregateColumns.Select(aggregate => aggregate.ColumnName).Distinct(StringComparer.Ordinal)];
            LeftOut = new (int, string?)[ValueColumns.Length];
            // A count is of the cells that hold something — a date or a name counts as much as a number — so a column that is
            // only counted has no cell to leave out.
            _readsNumbers = [.. ValueColumns.Select(column => options.AggregateColumns.Any(aggregate =>
                aggregate.ColumnName == column && aggregate.Function != AggregateFunction.Count))];
        }

        public string[] KeyColumns { get; }

        /// <summary>Each aggregated column once, however many functions are asked of it.</summary>
        public string[] ValueColumns { get; }

        /// <summary>Per value column: the cells that are neither empty nor numbers, and the first of them.</summary>
        public (int Count, string? Example)[] LeftOut { get; }

        public List<Group> All { get; } = [];

        public int PositionOf(string column) => Array.IndexOf(ValueColumns, column);

        public Group Add(string[] key, string[] cells)
        {
            var joined = key.Length == 1 ? key[0] : string.Join(KeySeparator, key);
            if (!_byKey.TryGetValue(joined, out var group))
            {
                group = new Group([.. key], new RunningValues[cells.Length]);
                _byKey.Add(joined, group);
                All.Add(group);
            }

            for (var i = 0; i < cells.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(cells[i]))
                    continue;

                group.Values[i].Filled++;
                if (!_readsNumbers[i])
                    continue;

                if (CsvUtils.TryParseNumeric(cells[i], out var value))
                    group.Values[i].Add(value);
                else
                    LeftOut[i] = (LeftOut[i].Count + 1, LeftOut[i].Example ?? cells[i]);
            }

            return group;
        }
    }

    private sealed class Group(string[] key, RunningValues[] values)
    {
        public string[] Key { get; } = key;

        public RunningValues[] Values { get; } = values;
    }

    /// <summary>What the functions need of one column in one group, kept as the rows go by.</summary>
    private struct RunningValues
    {
        private long _numbers;
        private double _sum;
        private double _min;
        private double _max;

        /// <summary>The cells that hold something, numbers or not.</summary>
        public long Filled;

        public void Add(double value)
        {
            _min = _numbers == 0 ? value : Math.Min(_min, value);
            _max = _numbers == 0 ? value : Math.Max(_max, value);
            _sum += value;
            _numbers++;
        }

        public readonly double? ValueOf(AggregateFunction function) => function switch
        {
            AggregateFunction.Count => Filled,
            _ when _numbers == 0 => null,
            AggregateFunction.Sum => _sum,
            AggregateFunction.Average => _sum / _numbers,
            AggregateFunction.Min => _min,
            AggregateFunction.Max => _max,
            _ => throw new ArgumentException($"Unsupported function: {function}")
        };
    }

    private string GetAggregateColumnName(AggregateColumn aggCol)
    {
        if (!Options.AppendToSource)
        {
            return aggCol.OutputColumnName;
        }

        return Options.OutputColumnTemplate!
            .Replace("{column}", aggCol.ColumnName)
            .Replace("{function}", aggCol.Function.ToString())
            .Replace("{groupBy}", string.Join("_", Options.GroupByColumns));
    }

    protected override IEnumerable<string> GetRequiredColumns()
    {
        return Options.GroupByColumns.Concat(
            Options.AggregateColumns.Select(x => x.ColumnName));
    }
}
