using FilePrepper.Tasks;
using FilePrepper.Tasks.RemoveColumns;
using FilePrepper.Tasks.RenameColumns;
using FilePrepper.Tasks.ReorderColumns;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// remove-columns, rename-columns and reorder-columns refuse a name that is not a column, as every command that acts on a
/// column does. With <c>IgnoreMissingColumns</c> (one list serving files that differ) they skip it and name it in a warning.
/// </summary>
public class AbsentColumnTests : TaskBaseTest<RemoveColumnsTask>
{
    public AbsentColumnTests(ITestOutputHelper output) : base(output)
    {
    }

    private static void VerifyWarning<T>(Mock<ILogger<T>> logger, string containing) =>
        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => $"{state}".Contains(containing, StringComparison.Ordinal)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);

    [Fact]
    public void Remove_columns_names_the_columns_it_did_not_find()
    {
        WriteTestFileLines("a,b,c", "1,2,3");
        var option = new RemoveColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, RemoveColumns = ["b", "bb"], IgnoreMissingColumns = true };

        Assert.True(new RemoveColumnsTask(_mockLogger.Object).Execute(new TaskContext(option)));

        Assert.Equal(["a,c", "1,3"], ReadOutputFileLines());
        VerifyWarning(_mockLogger, "Not a column of the input: bb (nothing to remove)");
    }

    [Fact]
    public void Rename_columns_names_the_columns_it_did_not_find()
    {
        WriteTestFileLines("a,b", "1,2");
        var logger = new Mock<ILogger<RenameColumnsTask>>();
        var option = new RenameColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, RenameMap = new() { ["a"] = "x", ["bb"] = "y" }, IgnoreMissingColumns = true };

        Assert.True(new RenameColumnsTask(logger.Object).Execute(new TaskContext(option)));

        Assert.Equal(["x,b", "1,2"], ReadOutputFileLines());
        VerifyWarning(logger, "Not a column of the input: bb (nothing to rename)");
    }

    [Fact]
    public void Reorder_columns_names_the_columns_it_did_not_find()
    {
        WriteTestFileLines("a,b,c", "1,2,3");
        var logger = new Mock<ILogger<ReorderColumnsTask>>();
        var option = new ReorderColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, Order = ["c", "zz"], IgnoreMissingColumns = true };

        Assert.True(new ReorderColumnsTask(logger.Object).Execute(new TaskContext(option)));

        Assert.Equal(["c,a,b", "3,1,2"], ReadOutputFileLines());
        VerifyWarning(logger, "Not a column of the input: zz (ignored)");
    }

    [Fact]
    public void Each_refuses_a_name_that_is_not_a_column_and_writes_nothing()
    {
        WriteTestFileLines("a,b,c", "1,2,3");
        (string Name, string Absent, Func<bool> Run)[] runs =
        [
            ("remove", "bb", () => new RemoveColumnsTask(_mockLogger.Object).Execute(new TaskContext(
                new RemoveColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, RemoveColumns = ["b", "bb"] }))),
            ("rename", "bb", () => new RenameColumnsTask(new Mock<ILogger<RenameColumnsTask>>().Object).Execute(new TaskContext(
                new RenameColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, RenameMap = new() { ["bb"] = "y" } }))),
            ("reorder", "zz", () => new ReorderColumnsTask(new Mock<ILogger<ReorderColumnsTask>>().Object).Execute(new TaskContext(
                new ReorderColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, Order = ["zz"] }))),
        ];

        foreach (var (name, absent, run) in runs)
        {
            var refusal = Assert.Throws<ValidationException>(() => run());
            Assert.Contains($"Column '{absent}' not found in the input file (columns: a, b, c)", refusal.Message, StringComparison.Ordinal);
            Assert.Equal(0, new FileInfo(_testOutputPath).Length); // the base creates it empty; nothing was written
        }
    }

    [Fact]
    public void A_name_that_is_a_column_is_not_reported()
    {
        WriteTestFileLines("a,b", "1,2");
        var option = new RemoveColumnsOption { InputPath = _testInputPath, OutputPath = _testOutputPath, RemoveColumns = ["a"] };

        Assert.True(new RemoveColumnsTask(_mockLogger.Object).Execute(new TaskContext(option)));

        _mockLogger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }
}
