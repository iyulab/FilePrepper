using FilePrepper.Tasks;
using FilePrepper.Tasks.DataSampling;
using Microsoft.Extensions.Logging.Abstractions;

namespace FilePrepper.Tests.Tasks;

public sealed class SampleSizeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-sample-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<string[]> Take(SamplingMethod method, double size, params int[] groups)
    {
        var (input, output) = (Path.Combine(_dir, "in.csv"), Path.Combine(_dir, "out.csv"));
        File.WriteAllLines(input, groups.SelectMany((count, group) => Enumerable.Repeat($"g{group}", count)).Prepend("g"));
        Assert.True(await new DataSamplingTask(NullLogger<DataSamplingTask>.Instance).ExecuteAsync(new TaskContext(new DataSamplingOption
        {
            InputPath = input,
            OutputPath = output,
            Method = method,
            SampleSize = size,
            StratifyColumn = "g",
            SystematicInterval = 10,
            Seed = 1,
        })));
        return [.. File.ReadLines(output).Skip(1)];
    }

    [Theory]
    [InlineData(0.29, 29)] // 0.29 * 100 is 28.999999999999996
    [InlineData(0.291, 29)]
    [InlineData(1, 1)]
    public async Task A_share_is_rounded_down_as_it_is_written(double size, int expected) =>
        Assert.Equal(expected, (await Take(SamplingMethod.Random, size, 100)).Length);

    [Theory]
    [InlineData(10, new[] { 34, 33, 33 }, new[] { 4, 3, 3 })] // was 9 rows
    [InlineData(0.1, new[] { 34, 33, 33 }, new[] { 4, 3, 3 })]
    [InlineData(20, new[] { 90, 10 }, new[] { 18, 2 })]
    [InlineData(10, new[] { 990, 5, 5 }, new[] { 8, 1, 1 })] // was 11 rows
    [InlineData(2, new[] { 5, 5, 5 }, new[] { 1, 1, 1 })] // every group is there
    [InlineData(99, new[] { 3, 4 }, new[] { 3, 4 })]
    public async Task The_groups_give_as_many_rows_as_were_asked_for(double size, int[] groups, int[] expected)
    {
        var taken = await Take(SamplingMethod.Stratified, size, groups);

        Assert.Equal(expected, groups.Select((_, group) => taken.Count(cell => cell == $"g{group}")));
    }

    [Theory]
    [InlineData(2.7)]
    [InlineData(double.NaN)]
    public async Task A_number_of_rows_that_is_not_whole_is_refused(double size) =>
        await Assert.ThrowsAsync<ValidationException>(() => Take(SamplingMethod.Random, size, 10));

    [Fact]
    public async Task Every_tenth_row_needs_no_size() => Assert.Equal(3, (await Take(SamplingMethod.Systematic, 0, 30)).Length);
}
