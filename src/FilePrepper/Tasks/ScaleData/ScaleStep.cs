using FilePrepper.Utils;

namespace FilePrepper.Tasks.ScaleData;

/// <summary>What scaling needs to know of a column: a few running values, read off its numbers in their order.</summary>
internal sealed class NumberRange
{
    private double _sum;
    private double _squares;

    public long Count { get; private set; }

    public double Min { get; private set; } = double.PositiveInfinity;

    public double Max { get; private set; } = double.NegativeInfinity;

    public double Mean => _sum / Count;

    /// <summary>
    /// The population's standard deviation, once the numbers were gone through a second time with <see cref="AddDistance"/>. One value has
    /// none, whatever rounding puts between it and the mean.
    /// </summary>
    public double Deviation => Min == Max ? 0 : Math.Sqrt(_squares / Count);

    public void Add(double number)
    {
        Count++;
        _sum += number;
        Min = Math.Min(Min, number);
        Max = Math.Max(Max, number);
    }

    public void AddDistance(double number) => _squares += (number - Mean) * (number - Mean);
}

/// <summary>Reads the number of a cell; false for a cell that has none.</summary>
internal delegate bool ReadNumber(string? cell, out double number);

/// <summary>Puts each number of a column on a scale made from all of them, which are not kept.</summary>
internal sealed class ScaleStep(
    string column, ReadNumber read, Func<NumberRange, Func<double, double>> scaleOf, bool needsDeviation) : ColumnStep(column)
{
    private readonly NumberRange _numbers = new();

    /// <summary>The deviation is taken from the mean, which only the first look gives.</summary>
    public override int Looks => needsDeviation ? 2 : 1;

    public override void Look(int look, string? cell)
    {
        if (!read(cell, out var number))
            return;
        if (look == 0)
            _numbers.Add(number);
        else
            _numbers.AddDistance(number);
    }

    public override Func<string?, string?> Begin()
    {
        if (_numbers.Count == 0)
            return cell => cell;

        var scale = scaleOf(_numbers);
        return cell => read(cell, out var number) ? NumberText.Format(scale(number)) : cell;
    }
}
