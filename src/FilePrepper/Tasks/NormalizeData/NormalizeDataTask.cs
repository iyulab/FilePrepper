using FilePrepper.Pipeline;
using FilePrepper.Utils;

namespace FilePrepper.Tasks.NormalizeData;

/// <summary>
/// Brings numeric columns to one scale (<see cref="NormalizationMethod"/>). Each cell is taken by itself: one that is not a number stays as
/// it is and counts in nothing, whatever the rest of its row holds.
/// </summary>
public class NormalizeDataTask : BaseTask<NormalizeDataOption>
{
    public NormalizeDataTask(ILogger<NormalizeDataTask> logger) : base(logger)
    {
    }

    protected override bool TakesColumnPatterns => true;

    protected override Task<List<Dictionary<string, string>>> ProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        foreach (var column in ColumnsNamed(Options.TargetColumns))
        {
            var numbers = records.Select(record => NumberOf(record.GetValueOrDefault(column))).OfType<double>().ToList();
            if (numbers.Count == 0)
                continue;

            var scale = ScaleOf(column, numbers);
            foreach (var record in records)
            {
                if (NumberOf(record.GetValueOrDefault(column)) is { } number)
                    record[column] = NumberText.Format(scale(number));
            }
        }

        return Task.FromResult(records);
    }

    /// <summary>The number in a cell; with errors ignored, the default value stands for one that holds none.</summary>
    private double? NumberOf(string? cell) =>
        NumberText.TryParse(cell, out var number) || (Options.IgnoreErrors && NumberText.TryParse(Options.DefaultValue, out number))
            ? number
            : null;

    private Func<double, double> ScaleOf(string column, List<double> numbers)
    {
        switch (Options.Method)
        {
            case NormalizationMethod.MinMax:
                double min = numbers.Min(), range = numbers.Max() - min;
                return Math.Abs(range) < 1e-12
                    ? _ => Options.MinValue
                    : number => (number - min) / range * (Options.MaxValue - Options.MinValue) + Options.MinValue;

            case NormalizationMethod.ZScore:
                var mean = numbers.Average();
                var deviation = Math.Sqrt(numbers.Average(number => Math.Pow(number - mean, 2)));
                return deviation < 1e-12 ? _ => mean : number => (number - mean) / deviation;

            case NormalizationMethod.Robust:
                numbers.Sort();
                var quartile = ColumnStatistics.PercentileOfSorted(numbers, 0.25);
                var spread = ColumnStatistics.PercentileOfSorted(numbers, 0.75) - quartile;
                if (spread == 0)
                {
                    throw new InvalidOperationException(
                        $"Cannot apply Robust normalization: column '{column}' has zero IQR (Q1 = Q3 = {NumberText.Format(quartile)})");
                }

                var median = ColumnStatistics.PercentileOfSorted(numbers, 0.5);
                return number => (number - median) / spread;

            default:
                throw new ArgumentException($"Unsupported normalization method: {Options.Method}");
        }
    }

    protected override IEnumerable<string> GetRequiredColumns() => Options.TargetColumns;
}
