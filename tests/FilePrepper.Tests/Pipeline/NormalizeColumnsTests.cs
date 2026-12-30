using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

namespace FilePrepper.Tests.Pipeline;

public class NormalizeColumnsTests
{
    private static DataPipeline Numbers(params string[] cells) =>
        DataPipeline.FromData(cells.Select(cell => new Dictionary<string, string> { ["x"] = cell }).ToList());

    [Fact]
    public void Robust_is_the_distance_from_the_median_in_interquartile_ranges()
    {
        // The z-score was written: -1.34 to 1.34.
        var columns = Numbers("0", "2", "n/a", "4", "6").Normalize(["x"], NormalizationMethod.Robust);

        Assert.Equal(["-1", "-0.3333333333333333", "n/a", "0.3333333333333333", "1"], columns.GetColumn("x"));
    }

    [Fact]
    public void Robust_refuses_a_column_without_a_spread_and_changes_nothing()
    {
        var table = DataPipeline.FromData(Enumerable.Range(0, 5)
            .Select(i => new Dictionary<string, string> { ["x"] = $"{i}", ["flat"] = i == 0 ? "1" : "0" }).ToList());

        Assert.Throws<InvalidOperationException>(() => table.Normalize(["x", "flat"], NormalizationMethod.Robust));

        Assert.Equal(["0", "1", "2", "3", "4"], table.GetColumn("x"));
    }

    [Fact]
    public void A_column_named_twice_is_normalized_once() =>
        Assert.Equal(["0", "5", "10"], Numbers("1", "2", "3").Normalize(["x", "x"], NormalizationMethod.MinMax, 0, 10).GetColumn("x")); // was -5, 20, 45
}
