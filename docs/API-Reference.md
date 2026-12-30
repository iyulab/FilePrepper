# API Reference

**Version**: 0.4.9

Programmatic usage guide for integrating FilePrepper into .NET applications.

## Installation

```bash
dotnet add package FilePrepper
```

## Recommended: Pipeline API (v0.4.0+)

The Pipeline API provides a fluent interface for efficient data preprocessing: a chain of steps reads its input once and writes its output once, where *n* separate commands open 2*n* files.

### Quick Example

```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

var data = await DataPipeline.FromCsvAsync("data.csv");
await data
    .FilterRows(row => int.Parse(row["Age"]) >= 18)
    .FillMissing(columns: new[] { "Score" }, method: FillMethod.Mean)
    .Normalize(columns: new[] { "Age", "Salary" }, method: NormalizationMethod.MinMax)
    .ToCsvAsync("output.csv");
```

### DataPipeline Class

**Factory Methods**:
<!-- not compiled: signatures -->
```csharp
// From CSV file
Task<DataPipeline> FromCsvAsync(string path, bool hasHeader = true)

// From Excel file (.xls, .xlsx)
Task<DataPipeline> FromExcelAsync(string path, bool hasHeader = true, string? sheetName = null, int sheetIndex = 0)

// From JSON file (array of objects)
Task<DataPipeline> FromJsonAsync(string path)

// From XML file (simple flat structure: root/row/column)
Task<DataPipeline> FromXmlAsync(string path, string rowElement = "row")

// From in-memory data
DataPipeline FromData(IEnumerable<Dictionary<string, string>> data)
```

**Transformation Methods** (all can be chained; `FilterRows`, `DropDuplicates`, `Join`, `GroupBy`, `Resample` and the `Normalize` that adds a column return a new pipeline with rows of its own, the others change this one):
<!-- not compiled: signatures -->
```csharp
DataPipeline AddColumn(string columnName, Func<Dictionary<string, string>, string> valueSelector)
DataPipeline RemoveColumns(string[] columnNames)
DataPipeline RenameColumn(string oldName, string newName)
DataPipeline FilterRows(Func<Dictionary<string, string>, bool> predicate)
DataPipeline Normalize(string[] columns, NormalizationMethod method, double minValue = 0, double maxValue = 1)
DataPipeline FillMissing(string[] columns, FillMethod method, string? constantValue = null)
DataPipeline ReplaceValues(string[] columns, IReadOnlyDictionary<string, string> replacements)
// Dates; `unread` is told how many cells of the column could not be read, and the first of them
DataPipeline ParseDateTime(string columnName, string format, string outputFormat = "yyyy-MM-dd HH:mm:ss", Action<UnreadCells>? unread = null)
DataPipeline ParseKoreanTime(string columnName, string targetColumnName, DateTime? baseDate = null, Action<UnreadCells>? unread = null)
DataPipeline ParseExcelDate(string columnName, string outputFormat = "yyyy-MM-dd", Action<UnreadCells>? unread = null)
DataPipeline ExtractDateFeatures(string columnName, DateFeatures features, bool removeOriginal = false, Action<UnreadCells>? unread = null)

// NEW in v0.4.4: Advanced Analytics
GroupedDataPipeline GroupBy(string keyColumn)
DataPipeline Join(DataPipeline right, string leftKey, string rightKey, JoinType joinType = JoinType.Inner,
                  string[]? selectColumns = null, string? leftPrefix = null, string? rightPrefix = null)
ColumnStatistics GetStatistics(string column)
DataPipeline Normalize(string column, NormalizationMethod method, string? outputColumn = null)
```

**Output Methods**:
<!-- not compiled: signatures -->
```csharp
DataFrame ToDataFrame()  // Get immutable snapshot
Task ToCsvAsync(string path, bool hasHeader = true)
Task ToExcelAsync(string path, bool hasHeader = true, string sheetName = "Sheet1")
Task ToJsonAsync(string path, bool indented = true)
Task ToXmlAsync(string path, string rootElement = "data", string rowElement = "row")
IEnumerable<string> GetColumn(string columnName)
```

**Enums**:
<!-- not compiled: signatures -->
```csharp
public enum NormalizationMethod { MinMax, ZScore, Robust }  // Robust added in v0.4.4
public enum FillMethod { Mean, Median, Mode, Forward, Backward, Constant }
public enum JoinType { Inner, Left, Right, Outer }  // NEW in v0.4.4
public enum AggregationMethod {   // Extended in v0.4.4
    Mean, Sum, Min, Max, Count, Std,
    Var, Median, First, Last
}
```

### GroupedDataPipeline Class (NEW in v0.4.4)

Represents data grouped by a key column, ready for aggregation:

<!-- not compiled: signatures -->
```csharp
public class GroupedDataPipeline
{
    DataPipeline Aggregate(
        (string column, AggregationMethod method)[] aggregations,
        bool keepKey = true,
        string? suffixFormat = "_{method}")
}
```

### ColumnStatistics Record (NEW in v0.4.4)

Comprehensive statistical summary for numeric columns:

<!-- not compiled: signatures -->
```csharp
public record ColumnStatistics
{
    double Mean { get; }
    double Std { get; }           // Sample standard deviation
    double Min { get; }
    double Max { get; }
    double Median { get; }
    double Q1 { get; }            // 25th percentile
    double Q3 { get; }            // 75th percentile
    double IQR { get; }           // Interquartile range (Q3 - Q1)
    int Count { get; }            // Valid numeric values
    int NullCount { get; }        // Null/non-numeric values
    double Variance { get; }      // Sample variance
}
```

### DataFrame Class

Immutable data container for inspection:

<!-- not compiled: signatures -->
```csharp
public class DataFrame
{
    IReadOnlyList<Dictionary<string, string>> Rows { get; }
    IReadOnlyList<string> ColumnNames { get; }
    int RowCount { get; }
    int ColumnCount { get; }

    IEnumerable<string> GetColumn(string columnName)
    DataFrame Select(params string[] columnNames)
    DataFrame Where(Func<Dictionary<string, string>, bool> predicate)
    string ToCsv()
    string ToJson()
}
```

### Pipeline Examples

**ML Feature Engineering**:
```csharp
var orders = await DataPipeline.FromCsvAsync("orders.csv");
var result = orders
    .AddColumn("Year", row => DateTime.Parse(row["OrderDate"]).Year.ToString())
    .AddColumn("Month", row => DateTime.Parse(row["OrderDate"]).Month.ToString())
    .Normalize(columns: new[] { "Revenue", "Quantity" }, method: NormalizationMethod.MinMax)
    .FilterRows(row => int.Parse(row["Year"]) >= 2023)
    .ToDataFrame();
```

**In-Memory Processing**:
```csharp
var data = new List<Dictionary<string, string>>
{
    new() { ["Name"] = "Alice", ["Age"] = "25" },
    new() { ["Name"] = "Bob", ["Age"] = "30" }
};

var processed = DataPipeline
    .FromData(data)
    .Normalize(columns: new[] { "Age" }, method: NormalizationMethod.MinMax)
    .ToDataFrame();
```

**Multi-Format Processing - Excel to JSON**:
```csharp
var sales = await DataPipeline.FromExcelAsync("sales.xlsx", sheetName: "Q4_Data");
await sales
    .AddColumn("Total", row =>
        (double.Parse(row["Price"]) * double.Parse(row["Quantity"])).ToString())
    .FilterRows(row => double.Parse(row["Total"]) >= 1000)
    .ToJsonAsync("high_value_sales.json");
```

**Multi-Format Processing - JSON to Excel**:
```csharp
var response = await DataPipeline.FromJsonAsync("api_response.json");
await response
    .Normalize(columns: new[] { "Score", "Rating" }, method: NormalizationMethod.MinMax)
    .ToExcelAsync("normalized_data.xlsx", sheetName: "Results");
```

**Multi-Format Processing - XML to CSV**:
```csharp
var legacy = await DataPipeline.FromXmlAsync("legacy_data.xml", rowElement: "record");
await legacy
    .RenameColumn("OldName", "NewName")
    .RemoveColumns(new[] { "ObsoleteField" })
    .ToCsvAsync("modernized_data.csv");
```

**Convert to All Formats**:
```csharp
var pipeline = await DataPipeline.FromCsvAsync("source.csv");
await pipeline.ToExcelAsync("output.xlsx");
await pipeline.ToJsonAsync("output.json");
await pipeline.ToXmlAsync("output.xml");
```

**GroupBy/Aggregate (NEW in v0.4.4)** - Time-series batch aggregation:
```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.WindowOps;

var sensors = await DataPipeline.FromCsvAsync("sensor_data.csv");
var aggregated = sensors
    .GroupBy("batch_id")
    .Aggregate(new[]
    {
        ("temperature", AggregationMethod.Mean),
        ("temperature", AggregationMethod.Std),
        ("pressure", AggregationMethod.Min),
        ("pressure", AggregationMethod.Max),
        ("duration", AggregationMethod.Sum)
    });

// Result columns: batch_id, temperature_mean, temperature_std,
//                 pressure_min, pressure_max, duration_sum
```

**Join Operations (NEW in v0.4.4)** - Combine multiple data sources:
```csharp
var sensorData = await DataPipeline.FromCsvAsync("sensors.csv");
var qualityLabels = await DataPipeline.FromCsvAsync("quality.csv");

// Inner join
var joined = sensorData.Join(
    qualityLabels,
    leftKey: "batch_id",
    rightKey: "batch_id",
    joinType: JoinType.Inner,
    selectColumns: new[] { "defect_rate", "quality_score" }
);

// Left join with prefixes (avoid column collision)
var leftJoined = sensorData.Join(
    qualityLabels,
    leftKey: "id",
    rightKey: "sensor_id",
    joinType: JoinType.Left,
    leftPrefix: "sensor_",
    rightPrefix: "quality_"
);
```

Without prefixes, a column both tables have keeps its name on the left and gets a number on the right (`value`, `value_2`), as the `merge` command names
them. A key is one column, with the left name.

**Statistical Analysis (NEW in v0.4.4)** - Data exploration:
```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

var data = await DataPipeline.FromCsvAsync("measurements.csv");

// Get comprehensive statistics
var stats = data.GetStatistics("temperature");
Console.WriteLine($"Mean: {stats.Mean}, Std: {stats.Std}");
Console.WriteLine($"Median: {stats.Median}, IQR: {stats.IQR}");
Console.WriteLine($"Range: [{stats.Min}, {stats.Max}]");
Console.WriteLine($"Valid: {stats.Count}, Missing: {stats.NullCount}");

// Normalize data with different methods
var normalized = data
    .Normalize("temperature", NormalizationMethod.ZScore)      // Mean=0, Std=1
    .Normalize("pressure", NormalizationMethod.MinMax)         // [0, 1]
    .Normalize("humidity", NormalizationMethod.Robust);        // Robust to outliers
```

**Complete ML Pipeline (v0.4.4)** - Full preprocessing workflow:
```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;
using FilePrepper.Tasks.WindowOps;

var sensors = await DataPipeline.FromCsvAsync("raw_sensor_data.csv");
await sensors
    // 1. Aggregate by batch
    .GroupBy("batch_id")
    .Aggregate(new[]
    {
        ("temp_zone1", AggregationMethod.Mean),
        ("temp_zone1", AggregationMethod.Std),
        ("temp_zone2", AggregationMethod.Mean),
        ("pressure", AggregationMethod.Max)
    })
    // 2. Join with quality labels
    .Join(
        await DataPipeline.FromCsvAsync("quality_labels.csv"),
        leftKey: "batch_id",
        rightKey: "batch_id",
        joinType: JoinType.Inner,
        selectColumns: new[] { "defect_rate", "quality_score" }
    )
    // 3. Normalize features
    .Normalize("temp_zone1_mean", NormalizationMethod.ZScore)
    .Normalize("temp_zone2_mean", NormalizationMethod.ZScore)
    .Normalize("pressure_max", NormalizationMethod.MinMax)
    // 4. Export for ML training
    .ToCsvAsync("ml_ready_dataset.csv");
```

## Traditional: Task API (Backward Compatible)

All tasks follow a consistent pattern:

1. Create options object
2. Instantiate task with logger
3. Execute with TaskContext

```csharp
using FilePrepper.Tasks;
using FilePrepper.Tasks.NormalizeData;
using Microsoft.Extensions.Logging.Abstractions;

// 1. Configure options
var options = new NormalizeDataOption
{
    InputPath = "input.csv",
    OutputPath = "output.csv",
    TargetColumns = new[] { "Age", "Salary" },
    Method = NormalizationMethod.MinMax,
    MinValue = 0,
    MaxValue = 1
};

// 2. Create task (or pass an ILogger<NormalizeDataTask> of yours)
var task = new NormalizeDataTask(NullLogger<NormalizeDataTask>.Instance);

// 3. Execute
var context = new TaskContext(options);
bool success = await task.ExecuteAsync(context);
```

## Core Interfaces

### ITask
<!-- not compiled: signatures -->
```csharp
public interface ITask
{
    string Name { get; }
    Task<bool> ExecuteAsync(TaskContext context);
    ITaskOption Options { get; }
    TaskOutcome? Outcome { get; }   // rows and columns read and written, empty cells of each column written; null before a run
}
```

### ITaskOption
<!-- not compiled: signatures -->
```csharp
public interface ITaskOption
{
    string InputPath { get; set; }
    string OutputPath { get; set; }
    bool HasHeader { get; set; }
    bool IgnoreErrors { get; set; }
    string Encoding { get; set; }   // "auto", "utf-8", "cp949", "euc-kr" (default: "auto")
    int SkipRows { get; set; }      // Rows to skip before header (default: 0)
    string[] Validate();
}
```

### TaskContext
<!-- not compiled: signatures -->
```csharp
public class TaskContext
{
    public ITaskOption Options { get; }
    public TaskContext(ITaskOption options) { ... }
}
```

## Task Reference

### Data Manipulation

#### AddColumnsTask

```csharp
using FilePrepper.Tasks;
using FilePrepper.Tasks.AddColumns;
using Microsoft.Extensions.Logging.Abstractions;

var options = new AddColumnsOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    NewColumns = new Dictionary<string, string>
    {
        { "Status", "Active" },
        { "Priority", "High" }
    }
};

var task = new AddColumnsTask(NullLogger<AddColumnsTask>.Instance);
await task.ExecuteAsync(new TaskContext(options));
```

#### RemoveColumnsTask

```csharp
using FilePrepper.Tasks.RemoveColumns;

var options = new RemoveColumnsOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    RemoveColumns = new List<string> { "TempCol", "Debug", "Notes" }
};
```

#### RenameColumnsTask

```csharp
using FilePrepper.Tasks.RenameColumns;

var options = new RenameColumnsOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    RenameMap = new Dictionary<string, string>
    {
        { "OldName", "NewName" },
        { "Age", "Years" }
    }
};
```

#### ReorderColumnsTask

```csharp
using FilePrepper.Tasks.ReorderColumns;

var options = new ReorderColumnsOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    Order = new List<string> { "ID", "Name", "Email", "Age" }
};
```

### Data Transformation

#### DataTypeConvertTask

```csharp
using System.Globalization;
using FilePrepper.Tasks.DataTypeConvert;

var options = new DataTypeConvertOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    Conversions = new List<ColumnTypeConversion>
    {
        new()
        {
            ColumnName = "Date",
            TargetType = DataType.DateTime,
            DateTimeFormat = "yyyy-MM-dd"
        },
        new()
        {
            ColumnName = "Age",
            TargetType = DataType.Integer
        },
        new()
        {
            ColumnName = "Price",
            TargetType = DataType.Decimal,
            Culture = CultureInfo.GetCultureInfo("en-US")   // the invariant culture without it
        }
    }
};
```

**DataType Enum:** String, Integer, Decimal, DateTime, Boolean

#### NormalizeDataTask

```csharp
using FilePrepper.Tasks.NormalizeData;

var options = new NormalizeDataOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    TargetColumns = new[] { "Age", "Salary", "Score" },
    Method = NormalizationMethod.MinMax,
    MinValue = 0,
    MaxValue = 1
};
```

**NormalizationMethod:** MinMax, ZScore

#### ScaleDataTask

```csharp
using FilePrepper.Tasks.ScaleData;

var options = new ScaleDataOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    TargetColumns = new[] { "Height", "Weight" },
    ScaleColumns = new List<ScaleColumnOption>
    {
        new() { ColumnName = "Height", Method = ScaleMethod.Standardization },
        new() { ColumnName = "Weight", Method = ScaleMethod.MinMax }
    }
};
```

**ScalingMethod:** MinMax, Standardization

#### FillMissingValuesTask

```csharp
using FilePrepper.Tasks.FillMissingValues;

var options = new FillMissingValuesOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    FillMethods = new List<ColumnFillMethod>
    {
        new() { ColumnName = "Age", Method = FillMethod.Mean },
        new() { ColumnName = "Salary", Method = FillMethod.FixedValue, FixedValue = "0" }
    }
};
```

**FillMethod:** Mean, Median, Mode, Forward, Backward, Constant

#### DateExtractionTask

```csharp
using FilePrepper.Tasks.DateExtraction;

var options = new DateExtractionOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    Extractions = new List<DateColumnExtraction>
    {
        new()
        {
            SourceColumn = "OrderDate",
            Components = new List<DateComponent>
            {
                DateComponent.Year,
                DateComponent.Month,
                DateComponent.Day,
                DateComponent.DayOfWeek
            },
            OutputColumnTemplate = "{column}_{component}"
        }
    }
};
```

**DateComponent:** Year, Month, Day, Hour, Minute, Second, DayOfWeek, DayOfYear, Quarter, WeekOfYear

### Data Analysis

#### AggregateTask

```csharp
using FilePrepper.Tasks.Aggregate;
using FilePrepper.Tasks.WindowOps;

var options = new AggregateOption
{
    InputPath = "sales.csv",
    OutputPath = "summary.csv",
    GroupByColumns = new[] { "Region", "Category" },
    AggregateColumns = new List<AggregateColumn>
    {
        new()
        {
            ColumnName = "Sales",
            Function = AggregationMethod.Sum,
            OutputColumnName = "TotalSales"
        },
        new()
        {
            ColumnName = "OrderDate",
            Function = AggregationMethod.Last,
            OutputColumnName = "LastOrder"
        }
    },
    OrderByColumn = "OrderDate"   // which row of a group is its first and last; the file's order without it
};
```

**AggregationMethod** (`FilePrepper.Tasks.WindowOps`, the functions `window` takes too): Mean, Min, Max, Sum, Count, Std, Var, Median, First, Last. `Aggregations.Compute` is the one place each is computed; a group's Std and Var are a sample's (n - 1), a window's are the population's (n).

#### BasicStatisticsTask

```csharp
using FilePrepper.Tasks.BasicStatistics;

var options = new BasicStatisticsOption
{
    InputPath = "data.csv",
    OutputPath = "stats.csv",
    TargetColumns = new[] { "Age", "Salary", "Score" }
};
```

**Output includes:** Count, Mean, StdDev, Min, Q1, Median, Q3, Max

### Data Organization

#### DropDuplicatesTask

```csharp
using FilePrepper.Tasks.DropDuplicates;

var options = new DropDuplicatesOption
{
    InputPath = "data.csv",
    OutputPath = "unique.csv",
    TargetColumns = new[] { "Email", "PhoneNumber" },
    KeepFirst = true  // true = keep first, false = keep last
};
```

#### FilterRowsTask

```csharp
using FilePrepper.Tasks.FilterRows;

var options = new FilterRowsOption
{
    InputPath = "data.csv",
    OutputPath = "filtered.csv",
    Conditions = new List<FilterCondition>
    {
        new()
        {
            ColumnName = "Age",
            Operator = FilterOperator.GreaterThan,
            Value = "18"
        }
    }
};
```

**FilterOperator:** Equals, NotEquals, GreaterThan, LessThan, GreaterThanOrEqual, LessThanOrEqual, Contains, StartsWith, EndsWith

#### MergeTask

```csharp
using FilePrepper.Tasks;
using FilePrepper.Tasks.Merge;

// Vertical merge (stack rows)
var verticalOptions = new MergeOption
{
    InputPaths = new List<string> { "file1.csv", "file2.csv", "file3.csv" },
    OutputPath = "merged.csv",
    MergeType = MergeType.Vertical
};

// Horizontal merge (join)
var horizontalOptions = new MergeOption
{
    InputPaths = new List<string> { "customers.csv", "orders.csv" },
    OutputPath = "joined.csv",
    MergeType = MergeType.Horizontal,
    JoinType = JoinType.Left,
    JoinKeyColumns = new List<ColumnIdentifier>
    {
        ColumnIdentifier.ByName("CustomerID")
    }
};
```

**MergeType:** Vertical, Horizontal
**JoinType:** Inner, Left, Right, Outer

### Error Handling

All tasks support error handling options:

```csharp
using FilePrepper.Tasks.NormalizeData;

var options = new NormalizeDataOption
{
    InputPath = "data.csv",
    OutputPath = "output.csv",
    TargetColumns = new[] { "Age", "Salary" },
    Method = NormalizationMethod.MinMax,

    // Error handling
    IgnoreErrors = true,
    DefaultValue = "0"
};
```

### Validation

Options are validated before execution:

```csharp
using FilePrepper.Tasks.NormalizeData;

var options = new NormalizeDataOption
{
    TargetColumns = new string[0]  // Invalid!
};

string[] errors = options.Validate();
if (errors.Length > 0)
{
    foreach (var error in errors)
        Console.WriteLine($"Validation error: {error}");
}
```

## Dependency Injection

Integrate with ASP.NET Core or other DI frameworks:

<!-- not compiled: needs a web host -->
```csharp
// Startup.cs or Program.cs
services.AddTransient<NormalizeDataTask>();
services.AddTransient<FillMissingValuesTask>();
// ... register other tasks

// Usage in controller/service
public class DataProcessingService
{
    private readonly NormalizeDataTask _normalizeTask;
    private readonly ILogger<DataProcessingService> _logger;

    public DataProcessingService(
        NormalizeDataTask normalizeTask,
        ILogger<DataProcessingService> logger)
    {
        _normalizeTask = normalizeTask;
        _logger = logger;
    }

    public async Task<bool> ProcessData(string inputPath, string outputPath)
    {
        var options = new NormalizeDataOption
        {
            InputPath = inputPath,
            OutputPath = outputPath,
            TargetColumns = new[] { "Age", "Salary" },
            Method = NormalizationMethod.MinMax
        };

        return await _normalizeTask.ExecuteAsync(new TaskContext(options));
    }
}
```

## Azure Functions Example

<!-- not compiled: needs the Azure Functions packages -->
```csharp
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using FilePrepper.Tasks.NormalizeData;

public class DataProcessor
{
    private readonly ILogger<DataProcessor> _logger;

    public DataProcessor(ILogger<DataProcessor> logger)
    {
        _logger = logger;
    }

    [Function("ProcessData")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post")] HttpRequestData req)
    {
        // Get file from request
        var formData = await req.ReadFormAsync();
        var file = formData.Files["file"];

        // Save to temp location
        var inputPath = Path.GetTempFileName();
        var outputPath = Path.GetTempFileName();

        using (var stream = file.OpenReadStream())
        using (var fileStream = File.Create(inputPath))
        {
            await stream.CopyToAsync(fileStream);
        }

        // Process with FilePrepper
        var options = new NormalizeDataOption
        {
            InputPath = inputPath,
            OutputPath = outputPath,
            TargetColumns = new[] { "Age", "Salary" },
            Method = NormalizationMethod.MinMax
        };

        var task = new NormalizeDataTask(_logger);
        bool success = await task.ExecuteAsync(new TaskContext(options));

        if (!success)
        {
            var response = req.CreateResponse(HttpStatusCode.InternalServerError);
            return response;
        }

        // Return processed file
        var result = req.CreateResponse(HttpStatusCode.OK);
        result.Headers.Add("Content-Type", "text/csv");

        var bytes = await File.ReadAllBytesAsync(outputPath);
        await result.Body.WriteAsync(bytes);

        // Cleanup
        File.Delete(inputPath);
        File.Delete(outputPath);

        return result;
    }
}
```

## Best Practices

1. **Use DI** - Register tasks in DI container
2. **Validate options** - Call `Validate()` before execution
3. **Handle errors** - Check return value and log errors
4. **Dispose resources** - Tasks handle file cleanup automatically
5. **Use async** - Prefer `ExecuteAsync` over `Execute`
6. **Log appropriately** - Provide logger for diagnostics
7. **Test with small data** - Verify logic before large files

## Performance Considerations

For large files, consider:

1. Appropriate data types (Integer vs Decimal)
2. Error handling strategy (IgnoreErrors vs fail fast)
3. Memory availability (tasks load files into memory)
4. Batch processing for very large datasets


## Further Reading

- [CLI Guide](CLI-Guide.md) - Command-line usage
- [Common Scenarios](Common-Scenarios.md) - Practical examples
- [Quick Start](Quick-Start.md) - Getting started guide
