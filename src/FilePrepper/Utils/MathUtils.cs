namespace FilePrepper.Utils;

public static class MathUtils
{
    public static double CalculateMean(IEnumerable<double> values)
    {
        var enumerable = values as double[] ?? values.ToArray();
        return enumerable.Any() ? enumerable.Average() : 0;
    }

    public static double CalculateMedian(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        if (sorted.Count == 0) return 0;

        int n = sorted.Count;
        return n % 2 == 0
            ? (sorted[n / 2 - 1] + sorted[n / 2]) / 2
            : sorted[n / 2];
    }

    public static double CalculateStandardDeviation(IEnumerable<double> values)
    {
        var enumerable = values as double[] ?? values.ToArray();
        // One value has no deviation, whatever rounding puts between it and the mean.
        if (enumerable.Length == 0 || enumerable.Min() == enumerable.Max()) return 0;

        double mean = CalculateMean(enumerable);
        double sumOfSquares = enumerable.Sum(x => Math.Pow(x - mean, 2));
        return Math.Sqrt(sumOfSquares / enumerable.Length);
    }

    public static double CalculateMAD(IEnumerable<double> values)
    {
        var enumerable = values as double[] ?? values.ToArray();
        if (enumerable.Length == 0) return 0;

        double median = CalculateMedian(enumerable);
        var absoluteDeviations = enumerable.Select(x => Math.Abs(x - median)).OrderBy(x => x).ToList();
        return CalculateMedian(absoluteDeviations);
    }

    /// <summary>
    /// The share of the other numbers that are below <paramref name="value"/>, in percent: 0 for the least of them and 100 for the greatest.
    /// </summary>
    /// <param name="sorted">All the numbers, least first: sorted once for all the values asked about.</param>
    /// <param name="value">One of them.</param>
    public static double PercentRankIn(double[] sorted, double value)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Length == 0 || value <= sorted[0]) return 0;
        if (value >= sorted[^1]) return 100;

        var (below, above) = (0, sorted.Length);
        while (below < above)
        {
            var middle = below + (above - below) / 2;
            if (sorted[middle] < value)
                below = middle + 1;
            else
                above = middle;
        }

        return below * 100.0 / (sorted.Length - 1);
    }

    public static double CalculateZScore(double value, double mean, double standardDeviation)
    {
        return standardDeviation != 0 ? (value - mean) / standardDeviation : 0;
    }

    public static double CalculateRobustZScore(double value, double median, double mad)
    {
        return mad != 0 ? (value - median) / (mad * 1.4826) : 0;
    }

    public static double GetWinsorizedValue(double value, double median, double mad, double threshold = 3.0)
    {
        double deviation = Math.Abs(value - median);
        double maxDeviation = mad * threshold;

        if (deviation > maxDeviation)
        {
            return value > median ? median + maxDeviation : median - maxDeviation;
        }
        return value;
    }
}
