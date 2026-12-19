namespace FilePrepper.Tasks.WindowOps;

/// <summary>
/// What the functions computed from numbers need of them, kept as they go by. <see cref="Aggregations.Compute"/> reads it too, so a
/// function gives the same digits whether the numbers were gathered first or not. The median, the first and the last are not here.
/// </summary>
internal struct RunningNumbers
{
    private double _sum;
    private double _min;
    private double _max;

    // Welford's: the mean so far, and the sum of the squared distances from it.
    private double _mean;
    private double _squares;

    public long Count { get; private set; }

    public void Add(double value)
    {
        _min = Count == 0 ? value : Math.Min(_min, value);
        _max = Count == 0 ? value : Math.Max(_max, value);
        _sum += value;
        Count++;
        var distance = value - _mean;
        _mean += distance / Count;
        _squares += distance * (value - _mean);
    }

    /// <summary>The value of <paramref name="method"/> over the numbers added, at least one; <paramref name="sample"/> as in <see cref="Aggregations.Compute"/>.</summary>
    public readonly double ValueOf(AggregationMethod method, bool sample) => method switch
    {
        AggregationMethod.Count => Count,
        AggregationMethod.Sum => _sum,
        AggregationMethod.Mean => _sum / Count,
        AggregationMethod.Min => _min,
        AggregationMethod.Max => _max,
        AggregationMethod.Var => Variance(sample),
        AggregationMethod.Std => Math.Sqrt(Variance(sample)),
        _ => throw new ArgumentException($"Unknown aggregation method: {method}", nameof(method)),
    };

    private readonly double Variance(bool sample) =>
        sample ? (Count <= 1 ? 0 : _squares / (Count - 1)) : _squares / Count;
}
