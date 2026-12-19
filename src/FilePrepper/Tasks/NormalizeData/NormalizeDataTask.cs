using FilePrepper.Pipeline;
using FilePrepper.Tasks.ScaleData;
using FilePrepper.Utils;

namespace FilePrepper.Tasks.NormalizeData;

/// <summary>
/// Brings numeric columns to one scale (<see cref="NormalizationMethod"/>). Each cell is taken by itself: one that is not a number stays as
/// it is and counts in nothing, whatever the rest of its row holds.
/// </summary>
public class NormalizeDataTask : BaseTask<NormalizeDataOption>
{
    /// <summary>A range or a deviation below this is that of one value.</summary>
    private const double NoSpread = 1e-12;

    public NormalizeDataTask(ILogger<NormalizeDataTask> logger) : base(logger)
    {
    }

    protected override bool TakesColumnPatterns => true;

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows) =>
        new(headers, ColumnStep.Prepare(ColumnsNamed(Options.TargetColumns).Select(StepFor), rows));

    private ColumnStep StepFor(string column) => Options.Method switch
    {
        NormalizationMethod.MinMax => new ScaleStep(column, ReadNumber, MinMax, needsDeviation: false),
        NormalizationMethod.ZScore => new ScaleStep(column, ReadNumber, ZScore, needsDeviation: true),
        NormalizationMethod.Robust => new RobustStep(column, ReadNumber),
        _ => throw new ArgumentException($"Unsupported normalization method: {Options.Method}")
    };

    /// <summary>The number in a cell; with errors ignored, the default value stands for one that holds none.</summary>
    private bool ReadNumber(string? cell, out double number) =>
        NumberText.TryParse(cell, out number) || (Options.IgnoreErrors && NumberText.TryParse(Options.DefaultValue, out number));

    private Func<double, double> MinMax(NumberRange numbers)
    {
        var (min, range, low, high) = (numbers.Min, numbers.Max - numbers.Min, Options.MinValue, Options.MaxValue);
        return number => range < NoSpread ? low : (number - min) / range * (high - low) + low;
    }

    private static Func<double, double> ZScore(NumberRange numbers)
    {
        var (mean, deviation) = (numbers.Mean, numbers.Deviation);
        return number => deviation < NoSpread ? mean : (number - mean) / deviation;
    }

    protected override IEnumerable<string> GetRequiredColumns() => Options.TargetColumns;

    /// <summary>Distance from the median in interquartile ranges. The quartiles need the column's numbers, which are kept.</summary>
    private sealed class RobustStep(string column, ReadNumber read) : ColumnStep(column)
    {
        private readonly List<double> _numbers = [];

        public override void Look(int look, string? cell)
        {
            if (read(cell, out var number))
                _numbers.Add(number);
        }

        public override Func<string?, string?> Begin()
        {
            if (_numbers.Count == 0)
                return cell => cell;

            _numbers.Sort();
            var quartile = ColumnStatistics.PercentileOfSorted(_numbers, 0.25);
            var spread = ColumnStatistics.PercentileOfSorted(_numbers, 0.75) - quartile;
            if (spread == 0)
            {
                throw new InvalidOperationException(
                    $"Cannot apply Robust normalization: column '{Column}' has zero IQR (Q1 = Q3 = {NumberText.Format(quartile)})");
            }

            var median = ColumnStatistics.PercentileOfSorted(_numbers, 0.5);
            return cell => read(cell, out var number) ? NumberText.Format((number - median) / spread) : cell;
        }
    }
}
