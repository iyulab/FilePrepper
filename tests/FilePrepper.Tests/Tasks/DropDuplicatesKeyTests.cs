using FilePrepper.Tasks;
using FilePrepper.Tasks.DropDuplicates;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

/// <summary>Two rows whose cells only read the same once joined ("a|b","c" and "a","b|c") are two rows.</summary>
public sealed class DropDuplicatesKeyTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-dup-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rows_that_differ_in_where_a_bar_stands_are_both_kept(bool keepFirst)
    {
        var input = Path.Combine(_dir, "in.csv");
        var output = Path.Combine(_dir, "out.csv");
        File.WriteAllLines(input, ["x,y", "a|b,c", "a,b|c", "a,b|c"]);

        Assert.True(await new DropDuplicatesTask(NullLogger<DropDuplicatesTask>.Instance).ExecuteAsync(new TaskContext(
            new DropDuplicatesOption { InputPath = input, OutputPath = output, KeepFirst = keepFirst })));

        Assert.Equal(["x,y", "a|b,c", "a,b|c"], File.ReadAllLines(output));
    }
}
