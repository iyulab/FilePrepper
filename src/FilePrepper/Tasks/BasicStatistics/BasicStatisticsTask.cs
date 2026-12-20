using FilePrepper.Utils;

namespace FilePrepper.Tasks.BasicStatistics;

public class BasicStatisticsTask : BaseTask<BasicStatisticsOption>
{
    public BasicStatisticsTask(ILogger<BasicStatisticsTask> logger) : base(logger)
    {
    }

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
    {
        var columns = ColumnsNamed(Options.TargetColumns).Select(column => new ColumnNumbers(column)).ToList();
        var replacement = Replacement;
        var read = 0L;
        foreach (var row in rows)
        {
            read++;
            foreach (var column in columns)
                column.Add(row.GetValueOrDefault(column.Name), replacement);
        }

        foreach (var column in columns.Where(column => column.Skipped > 0))
        {
            _logger.LogWarning("{Count} of {Total} cell(s) of column '{Column}' are not numbers and are left out (first: '{Value}')",
                column.Skipped, read, column.Name, column.FirstSkipped);
        }

        foreach (var column in columns.Where(column => read > 0 && !column.HasNumbers))
            _logger.LogWarning("No valid numeric data found in column {Column}", column.Name);

        // A column without a number gets no statistics; a file without rows cannot say which those are, so all are named.
        var described = columns.Where(column => read == 0 || column.HasNumbers)
            .Select(column => (column.Name, Made: Options.Statistics.Distinct()
                .Select(statistic => (Name: $"{column.Name}{Options.Suffix}_{statistic}", Of: column.HasNumbers ? column.Describe(statistic) : _ => 0))
                .ToList()))
            .ToList();
        var names = described.SelectMany(column => column.Made.Select(made => made.Name)).ToList();
        HeaderNames.RefuseTaken(names, headers, "Give another suffix.");
        return new RowWork([.. headers, .. names], row =>
        {
            foreach (var (column, made) in described)
            {
                var isNumber = CsvUtils.TryParseNumeric(row.GetValueOrDefault(column), out var number);
                foreach (var (name, of) in made)
                    row[name] = isNumber ? NumberText.Format(of(number)) : string.Empty;
            }

            return row;
        });
    }

    /// <summary>What a cell that is not a number counts as, when the options give it one.</summary>
    private double? Replacement => Options.IgnoreErrors && NumberText.TryParse(Options.DefaultValue, out var value) ? value : null;

    /// <summary>The numbers of one column, in the order of the rows.</summary>
    private sealed class ColumnNumbers(string name)
    {
        private readonly List<double> _numbers = [];

        /// <summary>How many of <see cref="_numbers"/> stand for a cell that is not one, and what each of them is.</summary>
        private (long Count, double Value) _replaced;

        public string Name => name;

        public long Skipped { get; private set; }

        public string FirstSkipped { get; private set; } = string.Empty;

        public bool HasNumbers => _numbers.Count > 0;

        public void Add(string? cell, double? replacement)
        {
            if (CsvUtils.TryParseNumeric(cell, out var number))
            {
                _numbers.Add(number);
            }
            else if (replacement is { } value)
            {
                _numbers.Add(value);
                _replaced = (_replaced.Count + 1, value);
            }
            else if (Skipped++ == 0)
            {
                FirstSkipped = cell ?? string.Empty;
            }
        }

        /// <summary>The value of a statistic for a number of the column; most are the same for every one.</summary>
        public Func<double, double> Describe(StatisticType statistic)
        {
            switch (statistic)
            {
                case StatisticType.ZScore:
                    var (mean, deviation) = (MathUtils.CalculateMean(_numbers), MathUtils.CalculateStandardDeviation(_numbers));
                    return number => MathUtils.CalculateZScore(number, mean, deviation);
                case StatisticType.RobustZScore:
                    var (median, mad) = (MathUtils.CalculateMedian(_numbers), MathUtils.CalculateMAD(_numbers));
                    return number => MathUtils.CalculateRobustZScore(MathUtils.GetWinsorizedValue(number, median, mad), median, mad);
                case StatisticType.PercentRank:
                    var sorted = NumbersRead();
                    return number => MathUtils.PercentRankIn(sorted, number);
                default:
                    var value = OfTheColumn(statistic);
                    return _ => value;
            }
        }

        private double OfTheColumn(StatisticType statistic) => statistic switch
        {
            StatisticType.Mean => MathUtils.CalculateMean(_numbers),
            StatisticType.StandardDeviation => MathUtils.CalculateStandardDeviation(_numbers),
            StatisticType.Min => _numbers.Min(),
            StatisticType.Max => _numbers.Max(),
            StatisticType.Median => MathUtils.CalculateMedian(_numbers),
            StatisticType.Q1 or StatisticType.Q3 when _numbers.Count == 1 => _numbers[0], // no half to take the median of
            StatisticType.Q1 => MathUtils.CalculateMedian(_numbers.Order().Take(_numbers.Count / 2)),
            StatisticType.Q3 => MathUtils.CalculateMedian(_numbers.Order().Skip((_numbers.Count + 1) / 2)),
            StatisticType.MAD => MathUtils.CalculateMAD(_numbers),
            _ => throw new ArgumentException($"Unknown statistic: {statistic}", nameof(statistic)),
        };

        /// <summary>The numbers the cells hold, least first, without those that stand for a cell that is not one.</summary>
        private double[] NumbersRead()
        {
            var sorted = _numbers.Order().ToList();
            if (_replaced.Count > 0)
                sorted.RemoveRange(sorted.IndexOf(_replaced.Value), (int)_replaced.Count);
            return [.. sorted];
        }
    }
}
