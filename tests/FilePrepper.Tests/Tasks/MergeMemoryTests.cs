using FilePrepper.Tasks;
using FilePrepper.Tasks.Merge;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>A join by key held every file and the result: the size of its first file decided whether it could run.</summary>
[Collection(nameof(MeasuresMemory))]
public sealed class MergeMemoryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-merge-memory-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task What_is_alive_at_once_does_not_follow_the_rows_of_the_first_file()
    {
        // 40,000 rows of 60 cells were over 150 MB held by name; passing through, a row at a time is alive.
        var left = Path.Combine(_dir, "left.csv");
        var right = Path.Combine(_dir, "right.csv");
        var output = Path.Combine(_dir, "out.csv");
        var cells = string.Concat(Enumerable.Repeat(",0.123456", 60));
        File.WriteAllLines(left, Enumerable.Range(0, 40_000).Select(i => $"{i}{cells}")
            .Prepend("id" + string.Concat(Enumerable.Range(0, 60).Select(i => $",c{i}"))));
        File.WriteAllText(right, "id,z\n1,7\n");
        var task = new MergeTask(new Mock<ILogger<MergeTask>>().Object);
        var context = new TaskContext(new MergeOption
        {
            InputPaths = [left, right],
            OutputPath = output,
            MergeType = MergeType.Horizontal,
            JoinType = JoinType.Left,
            JoinKeyColumns = [ColumnIdentifier.ByName("id")],
        });

        var before = GC.GetTotalMemory(forceFullCollection: true);
        long most = 0;
        var merging = Task.Run(() => task.Execute(context));
        while (await Task.WhenAny(merging, Task.Delay(10)) != merging)
            most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - before);

        Assert.True(await merging);
        Assert.Equal(40_001, File.ReadLines(output).Count());
        Assert.True(most < 20_000_000, $"{most:N0} bytes alive at once");
    }
}
