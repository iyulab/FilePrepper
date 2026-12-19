using FilePrepper.Tasks;
using FilePrepper.Tasks.Merge;
using Microsoft.Extensions.Logging;
using Moq;

namespace FilePrepper.Tests.Tasks;

/// <summary>
/// A join by key lost values without a word: a column name both files had kept only the right file's cells (<c>-k</c>) or opened a
/// new column at every row (<c>-m</c>), and two keys whose values joined with <c>|</c> looked alike were one key.
/// </summary>
public sealed class MergeColumnsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fp-merge-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string[] Merge(JoinType type, string[] keys, string[] mappings, params string[] files)
    {
        var output = Path.Combine(_dir, "out.csv");
        var inputs = files.Select((content, i) =>
        {
            var path = Path.Combine(_dir, $"{i}.csv");
            File.WriteAllText(path, content);
            return path;
        }).ToList();
        var option = new MergeOption
        {
            InputPaths = inputs,
            OutputPath = output,
            MergeType = MergeType.Horizontal,
            JoinType = type,
            JoinKeyColumns = [.. keys.Select(ColumnIdentifier.ByName)],
            JoinMappings = [.. mappings.Select(JoinMapping.Parse)],
        };

        Assert.True(new MergeTask(new Mock<ILogger<MergeTask>>().Object).Execute(new TaskContext(option)));
        return File.ReadAllLines(output);
    }

    [Fact]
    public void A_name_both_files_have_keeps_both_columns_by_a_key()
    {
        Assert.Equal(
            ["id,amount,amount_2", "1,10,111", "2,20,222", "3,30,"],
            Merge(JoinType.Left, ["id"], [], "id,amount\n1,10\n2,20\n3,30\n", "id,amount\n1,111\n2,222\n"));
    }

    [Fact]
    public void A_name_both_files_have_keeps_both_columns_by_a_mapping()
    {
        Assert.Equal(
            ["id,amount,amount_2", "1,10,111", "2,20,222", "3,30,"],
            Merge(JoinType.Left, [], ["id:rid"], "id,amount\n1,10\n2,20\n3,30\n", "rid,amount\n1,111\n2,222\n"));
    }

    [Fact]
    public void A_numbered_name_is_not_one_the_files_already_have()
    {
        Assert.Equal(
            ["id,v,v_3,v_2,v_4", "1,a,b,c,d"],
            Merge(JoinType.Inner, ["id"], [], "id,v\n1,a\n", "id,v,v_2\n1,b,c\n", "id,v\n1,d\n"));
    }

    [Fact]
    public void Key_values_holding_a_bar_are_not_taken_for_one_another()
    {
        Assert.Equal(
            ["g,h,x,y", "a|b,c,1,"],
            Merge(JoinType.Left, ["g", "h"], [], "g,h,x\na|b,c,1\n", "g,h,y\na,b|c,99\n"));
    }

    [Fact]
    public void A_right_file_with_no_rows_still_gives_its_columns()
    {
        Assert.Equal(["id,x,z", "1,5,"], Merge(JoinType.Left, ["id"], [], "id,x\n1,5\n", "id,z\n"));
    }

    [Fact]
    public void A_right_row_with_no_match_keeps_its_key()
    {
        Assert.Equal(["id,x,z", "1,5,7", "9,,8"], Merge(JoinType.Full, [], ["id:rid"], "id,x\n1,5\n", "rid,z\n1,7\n9,8\n"));
    }

    [Fact]
    public void A_renamed_key_is_followed_through_the_next_file()
    {
        Assert.Equal(
            ["key,x,y,z", "1,5,6,7"],
            Merge(JoinType.Inner, [], ["id:rid:key"], "id,x\n1,5\n", "rid,y\n1,6\n", "rid,z\n1,7\n"));
    }

    [Fact]
    public void Several_matches_give_a_row_each_in_the_order_of_the_files()
    {
        Assert.Equal(
            ["id,x,z", "2,a,1", "2,a,3", "1,b,2"],
            Merge(JoinType.Inner, ["id"], [], "id,x\n2,a\n1,b\n", "id,z\n2,1\n1,2\n2,3\n"));
    }

    [Fact]
    public void The_first_file_is_not_held()
    {
        // The managed heap after the joined rows are made and dropped says nothing; the rows alive at once do. 40,000 rows of 60
        // cells are over 100 MB held by name, and a few hundred KB passing through.
        var wide = string.Concat(Enumerable.Repeat(",0.123456", 60));
        var names = string.Concat(Enumerable.Range(0, 60).Select(i => $",c{i}"));
        var left = $"id{names}\n" + string.Concat(Enumerable.Range(0, 40_000).Select(i => $"{i}{wide}\n"));
        var right = "id,z\n1,7\n";
        GC.Collect();
        var before = GC.GetTotalMemory(forceFullCollection: true);
        long most = 0;
        using var stop = new CancellationTokenSource();
        var watch = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - before);
                Thread.Sleep(20);
            }
        });
        watch.Start();
        var lines = Merge(JoinType.Left, ["id"], [], left, right).Length;
        stop.Cancel();
        watch.Join();

        Assert.Equal(40_001, lines);
        Assert.True(most < 70_000_000, $"{most:N0} bytes alive at once");
    }

    [Fact]
    public void The_output_may_be_the_first_file_and_a_failed_read_leaves_it_as_it_was()
    {
        var left = Path.Combine(_dir, "left.csv");
        var right = Path.Combine(_dir, "right.csv");
        File.WriteAllText(left, "id,x\n1,5\n");
        File.WriteAllText(right, "id,z\n1,7\n");
        var option = new MergeOption
        {
            InputPaths = [left, right],
            OutputPath = left,
            MergeType = MergeType.Horizontal,
            JoinType = JoinType.Left,
            JoinKeyColumns = [ColumnIdentifier.ByName("id")],
        };
        var task = new MergeTask(new Mock<ILogger<MergeTask>>().Object);

        Assert.True(task.Execute(new TaskContext(option)));
        Assert.Equal(["id,x,z", "1,5,7"], File.ReadAllLines(left));

        File.WriteAllText(left, "id,x\n1,5\n2,\"open\n");
        Assert.ThrowsAny<Exception>(() => task.Execute(new TaskContext(option)));
        Assert.Equal("id,x\n1,5\n2,\"open\n", File.ReadAllText(left));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void Files_without_a_header_line_join_by_position()
    {
        var left = Path.Combine(_dir, "l.csv");
        var right = Path.Combine(_dir, "r.csv");
        var output = Path.Combine(_dir, "o.csv");
        File.WriteAllText(left, "1,a\n2,b\n");
        File.WriteAllText(right, "1,p\n2,q\n");

        Assert.True(new MergeTask(new Mock<ILogger<MergeTask>>().Object).Execute(new TaskContext(new MergeOption
        {
            InputPaths = [left, right],
            OutputPath = output,
            MergeType = MergeType.Horizontal,
            JoinKeyColumns = [ColumnIdentifier.ByIndex(0)],
            HasHeader = false,
        })));
        Assert.Equal(["1,a,p", "2,b,q"], File.ReadAllLines(output));
    }
}
