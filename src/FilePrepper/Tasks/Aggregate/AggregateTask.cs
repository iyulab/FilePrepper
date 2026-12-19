using FilePrepper.Tasks.WindowOps;

namespace FilePrepper.Tasks.Aggregate;

public class AggregateTask : BaseTask<AggregateOption>
{
    public AggregateTask(ILogger<AggregateTask> logger) : base(logger)
    {
    }

    /// <summary>
    /// The aggregates need what <see cref="Kept"/> holds per group and no row twice. Appending them to the source does: each row is written with
    /// the values of its whole group.
    /// </summary>
    protected override bool CanReadRowsOnce => !Options.AppendToSource;

    protected override List<Dictionary<string, string>> ProcessRowsOnce(DelimitedRows rows)
    {
        var groups = new Groups(Options);
        var keyPositions = groups.KeyColumns.Select(rows.PositionOf).ToArray();
        var valuePositions = groups.ValueColumns.Select(rows.PositionOf).ToArray();
        var orderPosition = groups.OrderColumn is { } order ? rows.PositionOf(order) : -1;
        var key = new string[keyPositions.Length];
        var cells = new string[valuePositions.Length];
        while (rows.Read())
        {
            for (var i = 0; i < key.Length; i++)
                key[i] = rows.Cell(keyPositions[i]);
            for (var i = 0; i < cells.Length; i++)
                cells[i] = rows.Cell(valuePositions[i]);
            groups.Add(key, cells, orderPosition < 0 ? null : rows.Cell(orderPosition));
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
            var group = groups.Add(key, cells, groups.OrderColumn is { } order ? records[r][order] : null);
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
            if (groups.ValueOf(group, aggregate) is { } value)
                result[GetAggregateColumnName(aggregate)] = value;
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
        private readonly bool[] _keepsNumbers;
        private readonly bool[] _keepsEnds;
        private readonly RowOrder? _order;

        public Groups(AggregateOption options)
        {
            KeyColumns = options.GroupByColumns;
            ValueColumns = [.. options.AggregateColumns.Select(aggregate => aggregate.ColumnName).Distinct(StringComparer.Ordinal)];
            LeftOut = new (int, string?)[ValueColumns.Length];
            // A count, a first and a last are of the cells that hold something — a date or a name as much as a number — so a
            // column that only they read has no cell to leave out.
            _readsNumbers = Asked(function => function != AggregationMethod.Count && !Aggregations.PicksACell(function));
            _keepsNumbers = Asked(function => function == AggregationMethod.Median);
            _keepsEnds = Asked(Aggregations.PicksACell);
            if (!string.IsNullOrWhiteSpace(options.OrderByColumn) && _keepsEnds.Contains(true))
            {
                OrderColumn = options.OrderByColumn;
                _order = new RowOrder();
            }

            bool[] Asked(Func<AggregationMethod, bool> which) => [.. ValueColumns.Select(column =>
                options.AggregateColumns.Any(aggregate => aggregate.ColumnName == column && which(aggregate.Function)))];
        }

        public string[] KeyColumns { get; }

        /// <summary>The column that says which row of a group is its first and its last; null for the order of the file.</summary>
        public string? OrderColumn { get; }

        /// <summary>Each aggregated column once, however many functions are asked of it.</summary>
        public string[] ValueColumns { get; }

        /// <summary>Per value column: the cells that are neither empty nor numbers, and the first of them.</summary>
        public (int Count, string? Example)[] LeftOut { get; }

        public List<Group> All { get; } = [];

        /// <summary>The cell of <paramref name="aggregate"/> for a group, once every row has been added.</summary>
        public string? ValueOf(Group group, AggregateColumn aggregate)
        {
            ref readonly var kept = ref group.Values[Array.IndexOf(ValueColumns, aggregate.ColumnName)];
            return aggregate.Function switch
            {
                AggregationMethod.Count => NumberText.Format(kept.Filled),
                AggregationMethod.First => kept.Ends?.First(_order),
                AggregationMethod.Last => kept.Ends?.Last(_order),
                _ when kept.Numbers.Count == 0 => null,
                AggregationMethod.Median => NumberText.Format(Aggregations.Compute(kept.AllNumbers!, AggregationMethod.Median, sample: true)),
                _ => NumberText.Format(kept.Numbers.ValueOf(aggregate.Function, sample: true)),
            };
        }

        /// <summary>Adds a row; <paramref name="orderCell"/> is its cell of <see cref="OrderColumn"/>, null without one.</summary>
        public Group Add(string[] key, string[] cells, string? orderCell)
        {
            var joined = key.Length == 1 ? key[0] : string.Join(KeySeparator, key);
            if (!_byKey.TryGetValue(joined, out var group))
            {
                group = new Group([.. key], new Kept[cells.Length]);
                _byKey.Add(joined, group);
                All.Add(group);
            }

            // Read for every row, also one with nothing to aggregate: the kind of the order is the column's, not a group's.
            var position = orderCell is null ? null : _order?.Read(orderCell);
            for (var i = 0; i < cells.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(cells[i]))
                    continue;

                ref var kept = ref group.Values[i];
                kept.Filled++;
                if (_keepsEnds[i])
                    (kept.Ends ??= new FirstAndLast()).Add(cells[i], position);
                if (!_readsNumbers[i])
                    continue;

                if (CsvUtils.TryParseNumeric(cells[i], out var value))
                {
                    kept.Numbers.Add(value);
                    if (_keepsNumbers[i])
                        (kept.AllNumbers ??= []).Add(value);
                }
                else
                {
                    LeftOut[i] = (LeftOut[i].Count + 1, LeftOut[i].Example ?? cells[i]);
                }
            }

            return group;
        }
    }

    private sealed class Group(string[] key, Kept[] values)
    {
        public string[] Key { get; } = key;

        public Kept[] Values { get; } = values;
    }

    /// <summary>What the functions need of one column in one group, kept as the rows go by.</summary>
    private struct Kept
    {
        /// <summary>The cells that hold something, numbers or not.</summary>
        public long Filled;

        public RunningNumbers Numbers;

        /// <summary>Every number, when the median is asked for: it is the one function that needs them all.</summary>
        public List<double>? AllNumbers;

        /// <summary>The first and the last cell that holds something, when either is asked for.</summary>
        public FirstAndLast? Ends;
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
        var columns = Options.GroupByColumns.Concat(Options.AggregateColumns.Select(x => x.ColumnName));
        return string.IsNullOrWhiteSpace(Options.OrderByColumn) ? columns : columns.Append(Options.OrderByColumn);
    }
}
