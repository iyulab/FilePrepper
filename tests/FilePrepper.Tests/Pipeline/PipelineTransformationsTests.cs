using FilePrepper.Pipeline;
using FilePrepper.Tasks.WindowOps;
using FilePrepper.Tasks.NormalizeData;
using AwesomeAssertions;
using Xunit;
using FillMethod = FilePrepper.Pipeline.FillMethod;

namespace FilePrepper.Tests.Pipeline;

/// <summary>
/// TDD: Pipeline을 통한 데이터 변환 테스트
/// 목표: 기존 Task들을 Pipeline 방식으로 사용 가능
/// </summary>
public class PipelineTransformationsTests
{
    [Fact]
    public void Normalize_ShouldNormalizeNumericColumns()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["Score"] = "50" },
            new Dictionary<string, string> { ["Name"] = "Bob", ["Score"] = "100" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .Normalize(columns: new[] { "Score" }, method: NormalizationMethod.MinMax)
            .ToDataFrame();

        // Assert
        double.Parse(result.Rows[0]["Score"]).Should().BeApproximately(0.0, 0.01);
        double.Parse(result.Rows[1]["Score"]).Should().BeApproximately(1.0, 0.01);
    }

    [Fact]
    public void FillMissing_ShouldFillMissingValues()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Value"] = "10" },
            new Dictionary<string, string> { ["Value"] = "" },
            new Dictionary<string, string> { ["Value"] = "30" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .FillMissing(columns: new[] { "Value" }, method: FillMethod.Mean)
            .ToDataFrame();

        // Assert
        result.Rows[1]["Value"].Should().Be("20"); // (10 + 30) / 2
    }

    [Fact]
    public void ReplaceValues_WritesTheReplacementWhereTheWholeCellIsTheText_InTheNamedColumnsOnly()
    {
        var result = DataPipeline.FromData(new[]
            {
                new Dictionary<string, string> { ["Grade"] = "99", ["Other"] = "99" },
                new Dictionary<string, string> { ["Grade"] = "99.0", ["Other"] = "1" },
                new Dictionary<string, string> { ["Grade"] = "199", ["Other"] = "2" },
                new Dictionary<string, string> { ["Grade"] = "N/A", ["Other"] = "N/A" },
            })
            .ReplaceValues(["Grade"], new Dictionary<string, string> { ["99"] = "", ["N/A"] = "99" });

        result.GetColumn("Grade").Should().Equal("", "", "199", "99");   // a replaced cell is not looked at again
        result.GetColumn("Other").Should().Equal("99", "1", "2", "N/A");
    }

    [Theory]
    [InlineData("99", "")]
    [InlineData("99.0", "")]
    [InlineData("99.00", "")]
    [InlineData("9.9e1", "")]
    [InlineData(" 99 ", "")]
    [InlineData("99.5", "99.5")]
    [InlineData("-99", "-99")]
    [InlineData("099", "099")]      // a leading zero makes it a code
    [InlineData("99 years", "99 years")]
    [InlineData("", "")]
    public void ReplaceValues_FindsANumberHoweverItIsSpelled(string cell, string expected)
    {
        Column(cell).ReplaceValues(["V"], new Dictionary<string, string> { ["99"] = "" }).GetColumn("V").Should().Equal(expected);
    }

    [Fact]
    public void ReplaceValues_PrefersTheSpellingThatIsListed_AndReadsACodeWithALeadingZeroAsText()
    {
        Column("99", "99.0", "99.00").ReplaceValues(["V"], new Dictionary<string, string> { ["99"] = "a", ["99.0"] = "99.0" })
            .GetColumn("V").Should().Equal("a", "99.0", "a");
        Column("007", "7", "7.0").ReplaceValues(["V"], new Dictionary<string, string> { ["007"] = "x" })
            .GetColumn("V").Should().Equal("x", "7", "7.0");
    }

    [Fact]
    public void ReplaceValues_KeepsApartNumbersThatOnlyADoubleTakesForOne()
    {
        Column("12345678901234567", "12345678901234568", "12345678901234567.0")
            .ReplaceValues(["V"], new Dictionary<string, string> { ["12345678901234567"] = "" })
            .GetColumn("V").Should().Equal("", "12345678901234568", "");
        Column("0", "1e-30", "1e300").ReplaceValues(["V"], new Dictionary<string, string> { ["0"] = "" })
            .GetColumn("V").Should().Equal("", "1e-30", "1e300");
    }

    [Fact]
    public void ReplaceValues_RefusesAColumnThatIsNotThere_AndNothingToReplace()
    {
        var pipeline = Column("99");

        pipeline.Invoking(p => p.ReplaceValues(["W"], new Dictionary<string, string> { ["99"] = "" }))
            .Should().Throw<ArgumentException>().WithMessage("Not a column: W (columns: V)*");
        pipeline.Invoking(p => p.ReplaceValues(["V"], new Dictionary<string, string>())).Should().Throw<ArgumentException>();
    }

    private static DataPipeline Column(params string[] values) =>
        DataPipeline.FromData(values.Select(v => new Dictionary<string, string> { ["V"] = v }));

    private static string[] Filled(DataPipeline pipeline) => pipeline.ToDataFrame().Rows.Select(r => r["V"]).ToArray();

    [Fact]
    public void FillMissing_Mode_FillsWithTheMostFrequentValue_TextIncluded()
    {
        var result = Column("red", "", "blue", "red", " ").FillMissing(new[] { "V" }, FillMethod.Mode);

        Filled(result).Should().Equal("red", "red", "blue", "red", "red");
    }

    [Fact]
    public void FillMissing_Forward_CarriesThePreviousValue_AndLeavesLeadingGaps()
    {
        var result = Column("", "a", "", "", "b", "").FillMissing(new[] { "V" }, FillMethod.Forward);

        Filled(result).Should().Equal("", "a", "a", "a", "b", "b");
    }

    [Fact]
    public void FillMissing_Backward_CarriesTheNextValue_AndLeavesTrailingGaps()
    {
        var result = Column("", "a", "", "", "b", "").FillMissing(new[] { "V" }, FillMethod.Backward);

        Filled(result).Should().Equal("a", "a", "b", "b", "b", "");
    }

    [Fact]
    public void FillMissing_Constant_UsesTheValue_AndRefusesToGuessOne()
    {
        Filled(Column("1", "", "3").FillMissing(new[] { "V" }, FillMethod.Constant, "n/a")).Should().Equal("1", "n/a", "3");

        var withoutValue = () => Column("1", "", "3").FillMissing(new[] { "V" }, FillMethod.Constant);
        withoutValue.Should().Throw<ArgumentException>().WithMessage("*constant*");
    }

    [Theory]
    [InlineData(AggregationMethod.Var, 9.5555556)]
    [InlineData(AggregationMethod.Std, 3.0912061)]
    [InlineData(AggregationMethod.Median, 4.0)]
    [InlineData(AggregationMethod.First, 3.0)]
    [InlineData(AggregationMethod.Last, 10.0)]
    public void Rolling_AggregatesWithEveryMethodTheEnumOffers(AggregationMethod method, double expected)
    {
        var pipeline = DataPipeline.FromData(new[] { "1", "2", "3", "4", "10" }.Select(v => new Dictionary<string, string> { ["V"] = v }));

        var rows = pipeline.Rolling(3, method, new[] { "V" }).ToDataFrame().Rows;

        // The last window holds 3, 4 and 10.
        double.Parse(rows[4]["V_rolling"], System.Globalization.CultureInfo.InvariantCulture).Should().BeApproximately(expected, 1e-6);
    }

    [Fact]
    public void FilterRows_ShouldFilterByCondition()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Age"] = "25", ["Score"] = "85" },
            new Dictionary<string, string> { ["Age"] = "30", ["Score"] = "90" },
            new Dictionary<string, string> { ["Age"] = "35", ["Score"] = "75" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .FilterRows(row => int.Parse(row["Age"]) >= 30)
            .ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(2);
        result.Rows[0]["Age"].Should().Be("30");
        result.Rows[1]["Age"].Should().Be("35");
    }

    [Fact]
    public void AddColumn_ShouldAddComputedColumn()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Price"] = "100", ["Quantity"] = "2" },
            new Dictionary<string, string> { ["Price"] = "50", ["Quantity"] = "3" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .AddColumn("Total", row => (int.Parse(row["Price"]) * int.Parse(row["Quantity"])).ToString())
            .ToDataFrame();

        // Assert
        result.Rows[0]["Total"].Should().Be("200");
        result.Rows[1]["Total"].Should().Be("150");
    }

    [Fact]
    public void RemoveColumns_ShouldRemoveSpecifiedColumns()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["TempCol"] = "X", ["Score"] = "85" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .RemoveColumns("TempCol")
            .ToDataFrame();

        // Assert
        result.ColumnNames.Should().BeEquivalentTo(new[] { "Name", "Score" });
    }

    [Fact]
    public void RenameColumn_ShouldRenameColumn()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["OldName"] = "Value1" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .RenameColumn("OldName", "NewName")
            .ToDataFrame();

        // Assert
        result.ColumnNames.Should().Contain("NewName");
        result.ColumnNames.Should().NotContain("OldName");
        result.Rows[0]["NewName"].Should().Be("Value1");
    }

    [Fact]
    public void ChainMultipleTransformations_ShouldApplyInOrder()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["Score"] = "50", ["Temp"] = "X" },
            new Dictionary<string, string> { ["Name"] = "Bob", ["Score"] = "100", ["Temp"] = "Y" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .RemoveColumns("Temp")
            .Normalize(columns: new[] { "Score" }, method: NormalizationMethod.MinMax)
            .AddColumn("Grade", row => double.Parse(row["Score"]) > 0.5 ? "A" : "B")
            .FilterRows(row => row["Grade"] == "A")
            .ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(1);
        result.Rows[0]["Name"].Should().Be("Bob");
        result.ColumnNames.Should().NotContain("Temp");
        result.ColumnNames.Should().Contain("Grade");
    }

    [Fact]
    public void DropDuplicates_ShouldRemoveAllDuplicateRows()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["Score"] = "85" },
            new Dictionary<string, string> { ["Name"] = "Bob", ["Score"] = "90" },
            new Dictionary<string, string> { ["Name"] = "Alice", ["Score"] = "85" },  // duplicate
            new Dictionary<string, string> { ["Name"] = "Charlie", ["Score"] = "75" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .DropDuplicates()
            .ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(3);
        result.Rows[0]["Name"].Should().Be("Alice");
        result.Rows[1]["Name"].Should().Be("Bob");
        result.Rows[2]["Name"].Should().Be("Charlie");
    }

    [Fact]
    public void DropDuplicates_WithKeyColumns_ShouldRemoveDuplicatesByKey()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Id"] = "1", ["Name"] = "Alice", ["Score"] = "85" },
            new Dictionary<string, string> { ["Id"] = "2", ["Name"] = "Bob", ["Score"] = "90" },
            new Dictionary<string, string> { ["Id"] = "1", ["Name"] = "Alice Updated", ["Score"] = "95" },  // duplicate by Id
            new Dictionary<string, string> { ["Id"] = "3", ["Name"] = "Charlie", ["Score"] = "75" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .DropDuplicates(keyColumns: new[] { "Id" })
            .ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(3);
        result.Rows[0]["Name"].Should().Be("Alice");  // keepFirst = true by default
        result.Rows[1]["Name"].Should().Be("Bob");
        result.Rows[2]["Name"].Should().Be("Charlie");
    }

    [Fact]
    public void DropDuplicates_WithKeepLast_ShouldKeepLastOccurrence()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Id"] = "1", ["Name"] = "Alice First", ["Score"] = "85" },
            new Dictionary<string, string> { ["Id"] = "2", ["Name"] = "Bob", ["Score"] = "90" },
            new Dictionary<string, string> { ["Id"] = "1", ["Name"] = "Alice Last", ["Score"] = "95" }  // duplicate by Id
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline
            .DropDuplicates(keyColumns: new[] { "Id" }, keepFirst: false)
            .ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(2);
        result.Rows[0]["Name"].Should().Be("Bob");
        result.Rows[1]["Name"].Should().Be("Alice Last");  // keepFirst = false, keeps last
    }

    [Fact]
    public void DropDuplicates_WithEmptyData_ShouldReturnEmptyPipeline()
    {
        // Arrange
        var data = Array.Empty<Dictionary<string, string>>();
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline.DropDuplicates().ToDataFrame();

        // Assert
        result.Rows.Should().BeEmpty();
    }

    [Fact]
    public void DropDuplicates_WithInvalidKeyColumn_ShouldThrowException()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["Score"] = "85" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act & Assert
        var action = () => pipeline.DropDuplicates(keyColumns: new[] { "NonExistent" });
        action.Should().Throw<ArgumentException>()
            .WithMessage("*NonExistent*not found*");
    }

    [Fact]
    public void StripCarriageReturn_ShouldRemoveCrFromAllFields()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice\r", ["Value"] = "hello\rworld" },
            new Dictionary<string, string> { ["Name"] = "Bob", ["Value"] = "clean" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline.StripCarriageReturn().ToDataFrame();

        // Assert
        result.Rows[0]["Name"].Should().Be("Alice");
        result.Rows[0]["Value"].Should().Be("helloworld");
        result.Rows[1]["Name"].Should().Be("Bob");
        result.Rows[1]["Value"].Should().Be("clean");
    }

    [Fact]
    public void StripCarriageReturn_WithNoCr_ShouldReturnUnchanged()
    {
        // Arrange
        var data = new[]
        {
            new Dictionary<string, string> { ["Name"] = "Alice", ["Value"] = "100" },
            new Dictionary<string, string> { ["Name"] = "Bob", ["Value"] = "200" }
        };
        var pipeline = DataPipeline.FromData(data);

        // Act
        var result = pipeline.StripCarriageReturn().ToDataFrame();

        // Assert
        result.Rows.Should().HaveCount(2);
        result.Rows[0]["Value"].Should().Be("100");
        result.Rows[1]["Value"].Should().Be("200");
    }
}
