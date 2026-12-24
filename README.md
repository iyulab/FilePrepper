# FilePrepper

[![NuGet SDK](https://img.shields.io/nuget/v/FilePrepper?label=SDK&logo=nuget&color=blue)](https://www.nuget.org/packages/FilePrepper)
[![NuGet CLI](https://img.shields.io/nuget/v/fileprepper-cli?label=CLI&logo=nuget&color=blue)](https://www.nuget.org/packages/fileprepper-cli)
[![SDK Downloads](https://img.shields.io/nuget/dt/FilePrepper?label=SDK%20Downloads&logo=nuget&color=blue)](https://www.nuget.org/packages/FilePrepper)
[![CLI Downloads](https://img.shields.io/nuget/dt/fileprepper-cli?label=CLI%20Downloads&logo=nuget&color=blue)](https://www.nuget.org/packages/fileprepper-cli)
[![.NET Version](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

A powerful .NET library and CLI tool for data preprocessing. Features a **Pipeline API** for efficient in-memory data transformations: a chain of steps reads and writes a file once, not once per step. Perfect for ML data preparation, ETL pipelines, and data analysis workflows.

## 🚀 Quick Start

### SDK Installation

```bash
# Install FilePrepper SDK for programmatic use
dotnet add package FilePrepper

# Or install CLI tool globally
dotnet tool install -g fileprepper-cli
```

### SDK Usage (Recommended)

```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

// CSV Processing: Only 2 file I/O operations (read + write)
var data = await DataPipeline.FromCsvAsync("data.csv");
await data
    .FilterRows(row => int.Parse(row["Age"]) >= 30)   // before Normalize: afterwards Age is 0 to 1
    .FillMissing(columns: new[] { "Score" }, method: FillMethod.Mean)
    .Normalize(columns: new[] { "Age", "Salary", "Score" },
               method: NormalizationMethod.MinMax)
    .ToCsvAsync("output.csv");

// Multi-Format Support: Excel → Transform → JSON
var sales = await DataPipeline.FromExcelAsync("sales.xlsx");
await sales
    .AddColumn("Total", row =>
        (double.Parse(row["Price"]) * double.Parse(row["Quantity"])).ToString())
    .FilterRows(row => double.Parse(row["Total"]) >= 1000)
    .ToJsonAsync("high_value_sales.json");

// Multi-File CSV Concatenation: Merge 33 files ⭐ NEW
var readings = await DataPipeline.ConcatCsvAsync("kemp-*.csv", "dataset/");
await readings
    .ParseKoreanTime("Time", "ParsedTime")  // Korean time format ⭐ NEW
    .ExtractDateFeatures("ParsedTime", DateFeatures.Hour | DateFeatures.Minute)
    .ToCsvAsync("processed.csv");
```

### CLI Usage

```bash
# Normalize numeric columns
fileprepper normalize --input data.csv --output normalized.csv \
  --columns "Age,Salary,Score" --method MinMax

# Fill missing values (column:method pairs)
fileprepper fill-missing --input data.csv --output filled.csv \
  --methods "Age:Mean,Salary:Mean"

# Get help
fileprepper --help
fileprepper <command> --help
```

## 📦 Supported Formats

Process data in multiple formats:
- **CSV** (Comma-Separated Values)
- **TSV** (Tab-Separated Values)
- **JSON** (JavaScript Object Notation) — an array of objects, one per row; a single object, which
  is one row (a file per record); or, for rows kept in a nested array, a record path:
  `DataPipeline.FromJsonAsync(path, "data.paragraphs.qas")` reads each item of that array as a row,
  carrying the fields of the items it sits in, named by their array (`paragraphs.context`)
- **JSON Lines** (`.jsonl`, `.ndjson`) — one JSON object per line, read as the array of its lines (a `.json` file holding that is read the same way)
- **XML** (Extensible Markup Language)
- **Excel** (XLSX/XLS files)
- **Parquet** (input only) — a struct column becomes one column per leaf, named by its dotted path
  (`labels.label`); a list or map column holds its value as JSON text
- **SVMlight / libsvm** (input only) — `label [qid:q] index:value …`, one row per line, as
  learning-to-rank sets publish it: a `label` column, `qid` when the rows are grouped, and one
  `f<index>` column per feature index that occurs (an absent pair is `0`). Groups may also come from a
  group-size file beside the data (`rank.train.query` or `rank.train.group`). Recognized by the
  `.svm`/`.svmlight`/`.libsvm` extensions, or by its lines when the extension names no format
- **A folder** of files in one format — `DataPipeline.FromDirectoryAsync("readings/")` reads every data
  file in it as one table, rows in file-name order (an export that writes a file per record)

## 🛠️ Feature Matrix (30 Tasks)

| Category | CLI Command | Task | Description |
|----------|-------------|------|-------------|
| **Data Transformation** | `normalize` | NormalizeData | MinMax, ZScore normalization |
| | `scale` | ScaleData | StandardScaler, MinMaxScaler, RobustScaler |
| | `one-hot-encoding` | OneHotEncoding | Categorical → binary columns |
| | `convert-type` | DataTypeConvert | Column data type conversion |
| | `extract-date` | DateExtraction | Extract Year, Month, Day, DayOfWeek |
| | `datetime` | DateTimeOps | Parse datetime and extract features |
| | `string` | StringOps | upper, lower, trim, substring, concat, replace |
| | `conditional` | Conditional | If-then-else column creation |
| | `expression` | Expression | Arithmetic expression-based columns |
| **Data Cleaning** | `fill-missing` | FillMissingValues | Mean, Median, Mode, Forward, Backward, Constant |
| | `drop-duplicates` | DropDuplicates | Remove duplicate rows by key columns |
| | `replace` | ValueReplace | Replace values in columns |
| | `remove-constants` | RemoveConstants | Remove constant/low-variety columns |
| | `clean` | CSVCleaner | Thousand separators, whitespace, `\r` strip |
| **Column Operations** | `add-columns` | AddColumns | Add computed columns |
| | `remove-columns` | RemoveColumns | Delete columns |
| | `rename-columns` | RenameColumns | Rename column headers |
| | `reorder-columns` | ReorderColumns | Change column order |
| | `column-interaction` | ColumnInteraction | Create interaction features between columns |
| **Data Organization** | `merge` | Merge | Vertical (concat) / Horizontal (join), glob support |
| | `merge-asof` | MergeAsOf | Time-series merge with tolerance |
| | `data-sampling` | DataSampling | Random, Stratified, Systematic sampling |
| | `convert-format` | FileFormatConvert | CSV ↔ TSV ↔ JSON ↔ XML ↔ Excel; Parquet in |
| | `unpivot` | Unpivot | Wide → Long format reshape |
| | `explode` | Explode | List columns (a JSON list per cell) → one row per element, parallel lists paired |
| | `split-list` | SplitList | A list column of one length → one column per position (`name.0`, `name.1`, …) |
| | `filter-rows` | FilterRows | Row filtering by conditions |
| **Data Analysis** | `stats` | BasicStatistics | Mean, Median, StdDev, ZScore |
| | `aggregate` | Aggregate | Group-by aggregations |
| **Feature Engineering** | `create-lag-features` | CreateLagFeatures | Time-series lag features |
| | `window` | WindowOps | Resample, rolling aggregations |
| **Common Options** | — | — | `--skip-rows`, `--has-header`, `--encoding`, `--ignore-errors` |


## 🧪 ML Data Preparation Cookbook

Common scenarios for machine learning data preparation:

### Large Dataset Sampling (100K+ rows → 10K sample)

```bash
# Random sampling with fixed seed for reproducibility
fileprepper data-sampling -i large_dataset.csv -o sampled.csv \
  --method Random --size 10000 --seed 42

# Stratified sampling (preserve label distribution)
fileprepper data-sampling -i large_dataset.csv -o sampled.csv \
  --method Stratified --size 10000 --stratify label
```

```csharp
using FilePrepper.Tasks;
using FilePrepper.Tasks.DataSampling;
using Microsoft.Extensions.Logging.Abstractions;

var options = new DataSamplingOption
{
    InputPath = "large_dataset.csv",
    OutputPath = "sampled.csv",
    Method = SamplingMethod.Random,
    SampleSize = 10000,
    Seed = 42
};
await new DataSamplingTask(NullLogger<DataSamplingTask>.Instance).ExecuteAsync(new TaskContext(options));
```

### Merging X/Y Split Files (Features + Labels)

```bash
# Horizontal merge: join X_train.csv (features) and Y_train.csv (labels) on a key column
fileprepper merge -i X_train.csv Y_train.csv -o merged_train.csv --type Horizontal --key-columns id
```

```csharp
using FilePrepper.Pipeline;

var features = await DataPipeline.FromCsvAsync("X_train.csv");
var labels = await DataPipeline.FromCsvAsync("Y_train.csv");
await features
    .Join(labels, leftKey: "id", rightKey: "id", joinType: JoinType.Inner)
    .ToCsvAsync("merged_train.csv");
```

### Multi-Row Header Files (Skip metadata rows)

```bash
# Skip first row (category header), use second row as actual column names
fileprepper convert-format -i messy_data.csv -o clean_data.csv --target CSV --skip-rows 1

# No header in file — use numeric column indices
fileprepper normalize -i raw.csv -o normalized.csv \
  --columns "0,1,2" --method MinMax --has-header false
```

### Cleaning External Data (Mixed line endings)

```bash
# Strip \r from quoted fields + remove thousand separators
fileprepper clean -i external_export.csv -o cleaned.csv --strip-cr -s ','
```

```csharp
// Pipeline API
var data = await DataPipeline.FromCsvAsync("external_export.csv");
await data
    .StripCarriageReturn()
    .ToCsvAsync("cleaned.csv");
```

## 💡 Common Use Cases

### Data Cleaning Pipeline (CLI)

```bash
# 1. Remove unnecessary columns
fileprepper remove-columns --input raw.csv --output step1.csv \
  --columns "Debug,TempCol,Notes"

# 2. Drop duplicates
fileprepper drop-duplicates --input step1.csv --output step2.csv \
  --columns "Email" --subset-only --keep-first

# 3. Fill missing values
fileprepper fill-missing --input step2.csv --output step3.csv \
  --methods "Age:Mean,Salary:Mean"

# 4. Normalize numeric columns
fileprepper normalize --input step3.csv --output clean.csv \
  --columns "Age,Salary,Score" --method MinMax
```

### Time-Series Processing

```bash
# 5-minute window aggregation for sensor data
fileprepper window --input sensor_current.csv --output aggregated.csv \
  --type resample --method mean \
  --columns "RMS[A]" --time-column "Time_s[s]" \
  --window 5T --header

# Rolling window for smoothing
fileprepper window --input noisy_data.csv --output smoothed.csv \
  --type rolling --method mean \
  --columns temperature,humidity --window-size 3 \
  --suffix "_smooth" --header
```

### ML Feature Engineering (SDK - Efficient!)

```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

// Single pipeline: Only 2 file I/O operations instead of 8!
var orders = await DataPipeline.FromCsvAsync("orders.csv");
await orders
    .AddColumn("Year", row => DateTime.Parse(row["OrderDate"]).Year.ToString())
    .AddColumn("Month", row => DateTime.Parse(row["OrderDate"]).Month.ToString())
    .Normalize(columns: new[] { "Revenue", "Quantity" },
               method: NormalizationMethod.MinMax)
    .FilterRows(row => int.Parse(row["Year"]) >= 2023)
    .ToCsvAsync("features.csv");

// Four CLI commands would open 8 files (one read and one write each); the pipeline opens 2.
```

### Format Conversion

```bash
# CSV to JSON
fileprepper convert-format -i data.csv -o data.json -t JSON

# Excel to CSV
fileprepper convert-format -i report.xlsx -o report.csv -t CSV

# Parquet to CSV (nested struct fields become dotted columns)
fileprepper convert-format -i pairs.parquet -o pairs.csv -t CSV

# SVMlight (learning-to-rank) to CSV — rank.train.query beside it supplies the groups
fileprepper convert-format -i rank.train -o rank.csv -t CSV

# CSV to XML
fileprepper convert-format -i data.csv -o data.xml -t XML
```

### Data Analysis

```bash
# Calculate statistics
fileprepper stats --input data.csv --output stats.csv \
  --columns "Age,Salary,Score" --stats Mean,Median,StandardDeviation,ZScore

# Aggregate by group
fileprepper aggregate --input sales.csv --output summary.csv \
  --group-by "Region,Category" --aggregates "Revenue:Sum:TotalRevenue,Quantity:Average:AvgQuantity"

# Sample data
fileprepper data-sampling --input large.csv --output sample.csv \
  --method Random --size 1000
```

## 🔧 Programmatic Usage (SDK)

FilePrepper provides a powerful SDK with **Pipeline API** for efficient data processing:

```bash
dotnet add package FilePrepper
```

### ✨ Pipeline API (Recommended)

**Benefits**: one read and one write however many steps are chained (*n* commands open 2*n* files), fluent API, in-memory processing

```csharp
using FilePrepper.Pipeline;
using FilePrepper.Tasks.NormalizeData;

// Efficient: Only 2 file I/O operations (read + write)
var data = await DataPipeline.FromCsvAsync("data.csv");
await data
    .FilterRows(row => int.Parse(row["Age"]) >= 30)   // before Normalize: afterwards Age is 0 to 1
    .FillMissing(columns: new[] { "Score" }, method: FillMethod.Mean)
    .Normalize(columns: new[] { "Age", "Salary", "Score" },
               method: NormalizationMethod.MinMax)
    .AddColumn("ProcessedDate", _ => DateTime.Now.ToString())
    .ToCsvAsync("output.csv");

// Or work in-memory without any file I/O
var result = DataPipeline
    .FromData([new() { ["Age"] = "25", ["Salary"] = "50000" }, new() { ["Age"] = "30", ["Salary"] = "60000" }])
    .Normalize(columns: new[] { "Age", "Salary" },
               method: NormalizationMethod.MinMax)
    .ToDataFrame();  // Get immutable snapshot
```

### Advanced Pipeline Features

```csharp
// Chain multiple transformations
var sales = await DataPipeline.FromCsvAsync("sales.csv");
var pipeline = sales
    .RemoveColumns(new[] { "Debug", "TempCol" })
    .RenameColumn("OldName", "NewName")
    .AddColumn("Total", row =>
        (double.Parse(row["Price"]) * double.Parse(row["Quantity"])).ToString())
    .FilterRows(row => double.Parse(row["Total"]) > 100)
    .Normalize(columns: new[] { "Total" }, method: NormalizationMethod.MinMax);

// Get intermediate results without file I/O
var dataFrame = pipeline.ToDataFrame();
Console.WriteLine($"Processed {dataFrame.RowCount} rows");

// Continue processing
await pipeline
    .AddColumn("ProcessedAt", _ => DateTime.UtcNow.ToString("o"))
    .ToCsvAsync("output.csv");
```

### In-Memory Processing

```csharp
// Work entirely in memory - zero file I/O
var data = new List<Dictionary<string, string>>
{
    new() { ["Name"] = "Alice", ["Age"] = "25", ["Salary"] = "50000" },
    new() { ["Name"] = "Bob", ["Age"] = "30", ["Salary"] = "60000" }
};

var result = DataPipeline
    .FromData(data)
    .AddColumn("Category", row =>
        int.Parse(row["Age"]) < 30 ? "Junior" : "Senior")
    .Normalize(columns: new[] { "Age", "Salary" },
               method: NormalizationMethod.MinMax)
    .ToDataFrame();

// Access results directly
foreach (var row in result.Rows)
{
    Console.WriteLine($"{row["Name"]}: {row["Category"]}");
}
```

### Traditional Task API

```csharp
using FilePrepper.Tasks;
using FilePrepper.Tasks.NormalizeData;
using Microsoft.Extensions.Logging.Abstractions;

var options = new NormalizeDataOption
{
    InputPath = "data.csv",
    OutputPath = "normalized.csv",
    TargetColumns = new[] { "Age", "Salary", "Score" },
    Method = NormalizationMethod.MinMax
};

var task = new NormalizeDataTask(NullLogger<NormalizeDataTask>.Instance);   // or an ILogger<NormalizeDataTask> of yours
var context = new TaskContext(options);
bool success = await task.ExecuteAsync(context);
```

See the [API Reference](docs/API-Reference.md) for an example of every task.

## 📖 Documentation

### Getting Started
- **[Quick Start Guide](docs/Quick-Start.md)** - Get started in 5 minutes
- **[CLI Guide](docs/CLI-Guide.md)** - Complete command reference
- **[Installation Guide](INSTALL.md)** - Detailed installation

### SDK & Programming
- **[API Reference](docs/API-Reference.md)** - Pipeline API and Task API reference
- **[Quick Start Guide](docs/Quick-Start.md)** - Get started with SDK in 5 minutes

### Advanced Features
- **[Common Scenarios](docs/Common-Scenarios.md)** - Real-world use cases

### Use Cases
- **[Common Scenarios](docs/Common-Scenarios.md)** - Real-world use cases

For more documentation, see the [docs/](docs/) directory.

## 🎯 Use Cases

- **Machine Learning** - Prepare datasets for training (normalization, encoding, feature engineering)
- **Time-Series Analysis** - Window aggregations, resampling, lag features - Prepare datasets for training (normalization, encoding, feature engineering)
- **Data Analysis** - Clean and transform data for analysis
- **ETL Pipelines** - Extract, transform, and load data workflows with minimal I/O overhead
- **Data Migration** - Convert between formats and clean legacy data
- **Automation** - Script data processing with SDK or CLI
- **In-Memory Processing** - Chain transformations without file I/O costs

## 📋 Requirements

- **.NET 10.0** or later
- **Cross-platform** - Windows, Linux, macOS
- **Flexible Usage** - CLI tool (no coding) or SDK (programmatic)

## 🤝 Contributing

Contributions are welcome! Please feel free to submit issues, feature requests, or pull requests.

## 📄 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## 🔗 Links

- **SDK NuGet Package**: https://www.nuget.org/packages/FilePrepper
- **CLI NuGet Package**: https://www.nuget.org/packages/fileprepper-cli
- **GitHub Repository**: https://github.com/iyulab/FilePrepper
- **Issues**: https://github.com/iyulab/FilePrepper/issues
- **Documentation**: [docs/](docs/)
- **Changelog**: [CHANGELOG.md](CHANGELOG.md)