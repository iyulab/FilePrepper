using FilePrepper.Utils;

namespace FilePrepper.Tasks.ScaleData;

/// <summary>Scales the numbers of columns; a cell that is not a number stays as it is.</summary>
public class ScaleDataTask : BaseTask<ScaleDataOption>
{
    public ScaleDataTask(ILogger<ScaleDataTask> logger) : base(logger)
    {
    }

    protected override IEnumerable<string> GetRequiredColumns() => Options.ScaleColumns.Select(column => column.ColumnName);

    protected override bool WorksRowByRow => true;

    protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows) =>
        new(headers, ColumnStep.Prepare(Options.ScaleColumns.Select(column => new ScaleStep(
            column.ColumnName, NumberText.TryParse, column.Method == ScaleMethod.MinMax ? MinMax : Standardization,
            needsDeviation: column.Method == ScaleMethod.Standardization)), rows));

    private static Func<double, double> MinMax(NumberRange numbers)
    {
        var (min, range) = (numbers.Min, numbers.Max - numbers.Min);
        return number => range == 0 ? 0 : (number - min) / range;
    }

    private static Func<double, double> Standardization(NumberRange numbers)
    {
        var (mean, deviation) = (numbers.Mean, numbers.Deviation);
        return number => deviation == 0 ? 0 : (number - mean) / deviation;
    }
}
