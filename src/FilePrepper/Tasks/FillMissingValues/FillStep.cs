using FilePrepper.Utils;

namespace FilePrepper.Tasks.FillMissingValues;

/// <summary>The fill methods, each keeping what it needs of its column: its numbers, the counts of its values, or the ends of its gaps.</summary>
internal static class FillStep
{
    public static ColumnStep For(ColumnFillMethod fill, string defaultValue) => fill.Method switch
    {
        FillMethod.FixedValue => new Constant(fill.ColumnName, fill.FixedValue ?? defaultValue),
        FillMethod.Mean => new OfNumbers(fill.ColumnName, defaultValue, MathUtils.CalculateMean),
        FillMethod.Median => new OfNumbers(fill.ColumnName, defaultValue, MathUtils.CalculateMedian),
        FillMethod.Mode => new Mode(fill.ColumnName, defaultValue),
        FillMethod.ForwardFill => new Forward(fill.ColumnName),
        FillMethod.BackwardFill => new Backward(fill.ColumnName),
        FillMethod.LinearInterpolation => new Interpolation(fill.ColumnName, defaultValue),
        _ => throw new ArgumentException($"Unsupported fill method: {fill.Method}")
    };

    private static bool IsEmpty(string? cell) => string.IsNullOrWhiteSpace(cell);

    private sealed class Constant(string column, string value) : ColumnStep(column)
    {
        public override int Looks => 0;

        public override Func<string?, string?> Begin() => cell => IsEmpty(cell) ? value : cell;
    }

    /// <summary>A cell that is not a number is filled like an empty one; with no number at all, the empty cells take the default.</summary>
    private sealed class OfNumbers(string column, string defaultValue, Func<IEnumerable<double>, double> valueOf) : ColumnStep(column)
    {
        private readonly List<double> _numbers = [];

        public override void Look(int look, string? cell)
        {
            if (NumberText.TryParse(cell, out var number))
                _numbers.Add(number);
        }

        public override Func<string?, string?> Begin()
        {
            if (_numbers.Count == 0)
                return cell => IsEmpty(cell) ? defaultValue : cell;

            var value = NumberText.Format(valueOf(_numbers));
            return cell => NumberText.TryParse(cell, out _) ? cell : value;
        }
    }

    private sealed class Mode(string column, string defaultValue) : ColumnStep(column)
    {
        private readonly Dictionary<string, (int Count, int Order)> _counts = new(StringComparer.Ordinal);

        public override void Look(int look, string? cell)
        {
            if (!IsEmpty(cell))
                _counts[cell!] = _counts.TryGetValue(cell!, out var seen) ? (seen.Count + 1, seen.Order) : (1, _counts.Count);
        }

        public override Func<string?, string?> Begin()
        {
            // Of values met equally often, the one met first.
            var mode = _counts.Count == 0 ? defaultValue : _counts.MaxBy(value => (value.Value.Count, -value.Value.Order)).Key;
            return cell => IsEmpty(cell) ? mode : cell;
        }
    }

    private sealed class Forward(string column) : ColumnStep(column)
    {
        public override int Looks => 0;

        public override Func<string?, string?> Begin()
        {
            string? last = null;
            return cell => IsEmpty(cell) ? last ?? cell : last = cell;
        }
    }

    private sealed class Backward(string column) : ColumnStep(column)
    {
        private readonly List<string> _afterGaps = [];
        private bool _inGap;

        public override void Look(int look, string? cell)
        {
            if (!IsEmpty(cell) && _inGap)
                _afterGaps.Add(cell!);
            _inGap = IsEmpty(cell);
        }

        public override Func<string?, string?> Begin()
        {
            var (gap, inGap) = (-1, false);
            return cell =>
            {
                if (!IsEmpty(cell))
                {
                    inGap = false;
                    return cell;
                }

                if (!inGap)
                    (gap, inGap) = (gap + 1, true);
                return gap < _afterGaps.Count ? _afterGaps[gap] : cell;
            };
        }
    }

    /// <summary>A cell that is not a number is part of a gap; a gap with no number on one of its sides takes the default.</summary>
    private sealed class Interpolation(string column, string defaultValue) : ColumnStep(column)
    {
        private readonly List<(double Before, double After, int Rows)?> _gaps = [];
        private double? _last;
        private int _rows;

        public override void Look(int look, string? cell)
        {
            if (!NumberText.TryParse(cell, out var number))
            {
                _rows++;
                return;
            }

            if (_rows > 0)
                _gaps.Add(_last is { } before ? (before, number, _rows) : null);
            (_last, _rows) = (number, 0);
        }

        public override Func<string?, string?> Begin()
        {
            var (gap, row) = (-1, 0);
            return cell =>
            {
                if (NumberText.TryParse(cell, out _))
                {
                    row = 0;
                    return cell;
                }

                if (++row == 1)
                    gap++;
                return gap < _gaps.Count && _gaps[gap] is { } ends
                    ? NumberText.Format(ends.Before + (ends.After - ends.Before) * ((double)row / (ends.Rows + 1)))
                    : defaultValue;
            };
        }
    }
}
