using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

namespace FilePrepper.Tests.Pipeline;

/// <summary>A pipeline made from another shared its rows, so filling or scaling the one changed the other.</summary>
public class PipelinesApartTests
{
    private static DataPipeline Numbers(params string[] cells) =>
        DataPipeline.FromData(cells.Select(cell => new Dictionary<string, string> { ["x"] = cell }).ToList());

    [Fact]
    public void The_rows_chosen_by_a_filter()
    {
        var all = Numbers("1", "2", "4");

        var some = all.FilterRows(row => row["x"] != "4").Normalize(["x"], NormalizationMethod.MinMax);

        Assert.Equal(["0", "1"], some.GetColumn("x"));
        Assert.Equal(["1", "2", "4"], all.GetColumn("x"));
    }

    [Fact]
    public void The_rows_left_without_duplicates()
    {
        var all = Numbers("1", "2", "2");

        var distinct = all.DropDuplicates().AddColumn("y", _ => "new").Normalize(["x"], NormalizationMethod.MinMax);

        Assert.Equal(["0", "1"], distinct.GetColumn("x"));
        Assert.Equal(["1", "2", "2"], all.GetColumn("x"));
    }
}
