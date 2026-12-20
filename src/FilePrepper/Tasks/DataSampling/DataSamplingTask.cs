namespace FilePrepper.Tasks.DataSampling;

public class DataSamplingTask : BaseTask<DataSamplingOption>
{
    public DataSamplingTask(ILogger<DataSamplingTask> logger) : base(logger)
    {
    }

    /// <summary>Which rows are taken is settled from their number (and their group); only the rows taken are then held.</summary>
    protected override async Task<bool> TryWriteRowsAsReadAsync(TaskContext context)
    {
        _logger.LogInformation("Reading input file: {InputPath}", context.InputPath);
        var (headers, rows) = await OpenTableAsync(context.InputPath!);
        if (Options.Method == SamplingMethod.Systematic)
        {
            var interval = Options.SystematicInterval!.Value;
            await WriteRowsAsync(context.OutputPath!, headers, rows.Where((_, index) => index % interval == 0));
            return true;
        }

        var random = Options.Seed.HasValue ? new Random(Options.Seed.Value) : new Random();
        var taken = Options.Method switch
        {
            SamplingMethod.Random => TakeFromAll(rows.Count(), random),
            SamplingMethod.Stratified => TakeFromEachGroup(GroupsOf(headers, rows), random),
            _ => throw new ArgumentException($"Unsupported sampling method: {Options.Method}")
        };

        await WriteRowsAsync(context.OutputPath!, headers, RowsAt(taken, rows));
        return true;
    }

    private int[] TakeFromAll(int total, Random random) => Draw(Enumerable.Range(0, total), CalculateSampleSize(total), random);

    private int[] TakeFromEachGroup(List<List<int>> groups, Random random)
    {
        var shares = Shares([.. groups.Select(group => group.Count)], CalculateSampleSize(groups.Sum(group => group.Count)));
        return [.. groups.SelectMany((group, i) => Draw(group, shares[i], random))];
    }

    /// <summary>
    /// How many rows each group gives to a sample of <paramref name="size"/>: its share rounded down, the rows still missing going to the largest
    /// remainders, and one at least, taken from the largest share. They add up to the size unless there are more groups than that.
    /// </summary>
    private static int[] Shares(int[] counts, int size)
    {
        var total = counts.Sum(count => (long)count);
        var shares = counts.Select(count => (int)((long)count * size / total)).ToArray();
        var missing = size - shares.Sum();
        foreach (var i in Enumerable.Range(0, counts.Length).OrderByDescending(i => (long)counts[i] * size % total).Take(missing))
            shares[i]++;

        var largest = new PriorityQueue<int, int>(shares.Select((share, i) => (i, -share)));
        for (var i = 0; i < shares.Length; i++)
        {
            if (shares[i] > 0)
                continue;
            shares[i] = 1;
            if (largest.TryPeek(out var giver, out _) && shares[giver] > 1)
            {
                shares[giver]--;
                largest.DequeueEnqueue(giver, -shares[giver]);
            }
        }

        return shares;
    }

    private static int[] Draw(IEnumerable<int> from, int count, Random random) => [.. from.OrderBy(_ => random.NextDouble()).Take(count)];

    private int CalculateSampleSize(int totalCount)
    {
        return Options.IsSizeRatio
            ? Math.Max(1, (int)(totalCount * (decimal)Options.SampleSize)) // as a double, 0.29 of 100 is 28.999999999999996
            : Math.Min(totalCount, (int)Options.SampleSize);
    }

    /// <summary>The positions of the rows of each value of the stratify column, in the order the values first appear.</summary>
    private List<List<int>> GroupsOf(IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        var column = headers.ToList().IndexOf(Options.StratifyColumn!);
        var groups = new List<List<int>>();
        var groupOf = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var position = 0;
        foreach (var row in rows)
        {
            if (!groupOf.TryGetValue(row[column], out var group))
                groups.Add(groupOf[row[column]] = group = []);
            group.Add(position++);
        }

        return groups;
    }

    /// <summary>The rows at <paramref name="positions"/>, in the order of the positions.</summary>
    private static string[][] RowsAt(int[] positions, IEnumerable<string[]> rows)
    {
        var placeOf = positions.Select((position, place) => (position, place)).ToDictionary(taken => taken.position, taken => taken.place);
        var found = new string[positions.Length][];
        var position = 0;
        foreach (var row in rows)
        {
            if (placeOf.TryGetValue(position++, out var place))
                found[place] = row;
        }

        return found;
    }

    protected override IEnumerable<string> GetRequiredColumns()
    {
        return Options.Method == SamplingMethod.Stratified && !string.IsNullOrWhiteSpace(Options.StratifyColumn)
            ? new[] { Options.StratifyColumn }
            : Array.Empty<string>();
    }
}
