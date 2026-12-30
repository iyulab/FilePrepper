using FilePrepper.Tasks;
using FilePrepper.Tasks.DropDuplicates;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

public sealed class DropDuplicatesColumnsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-dup-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task The_columns_named_are_the_ones_compared()
    {
        // Without SubsetColumnsOnly they were ignored: whole rows were compared and both stayed.
        var (input, output) = (Path.Combine(_dir, "in.csv"), Path.Combine(_dir, "out.csv"));
        File.WriteAllText(input, "k,v\na,1\na,2\n");

        Assert.True(await new DropDuplicatesTask(NullLogger<DropDuplicatesTask>.Instance).ExecuteAsync(new TaskContext(
            new DropDuplicatesOption { InputPath = input, OutputPath = output, TargetColumns = ["k"] })));

        Assert.Equal(["k,v", "a,1"], File.ReadAllLines(output));
    }
}
