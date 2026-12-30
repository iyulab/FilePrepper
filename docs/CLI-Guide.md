# CLI Reference Guide

Every command and option below is read from the tool itself (`fileprepper <command> --help`); the tests check the documents against the same command tree.

## General Syntax

```bash
fileprepper <command> [options]

# Get help
fileprepper --help
fileprepper <command> --help
```

## Common Options

Every command takes these:

| Option | Aliases | Description | Default |
|--------|---------|-------------|---------|
| `--has-header` | `--header` | Whether input files have headers | true |
| `--ignore-errors` | - | Whether to ignore errors during processing | false |
| `--verbose` | `-v` | Enable verbose output | false |
| `--encoding` | - | File encoding (auto, utf-8, cp949, euc-kr) | auto |
| `--skip-rows` | - | Number of rows to skip before header | 0 |
| `--json` | - | Write what was read, written and warned of as one JSON document, and nothing else | false |
| `--quiet` | `-q` | Suppress non-error output | false |

Input and output are `-i, --input` and `-o, --output` on every command (`merge` and `merge-asof` take several input files).

An option that takes a list (`--columns a,b`) may also be given more than once (`--columns a --columns b`); every occurrence counts, in the order given.

### The answer as JSON

For a script or an agent that has to tell a run that did its work from one that only ended well, `--json` makes any command answer with one document on the standard output:

```bash
fileprepper extract-date -i orders.csv -o dated.csv -e "day:Year" --ignore-errors --json
```

```json
{
  "command": "extract-date",
  "succeeded": true,
  "exitCode": 0,
  "inputs": [ { "path": "orders.csv", "rows": 3, "columns": [ "day", "x" ] } ],
  "output": {
    "path": "dated.csv",
    "rows": 3,
    "columns": [ { "name": "day", "empty": 0 }, { "name": "x", "empty": 1 }, { "name": "day_Year", "empty": 1 } ]
  },
  "columnsAdded": [ "day_Year" ],
  "columnsRemoved": [],
  "namesNotInTheInput": [],
  "report": null,
  "warnings": [ { "count": 1, "messages": [ "Failed to parse date value 'nonsense' for column day" ] } ],
  "errors": []
}
```

- `empty` counts the cells of a column that are empty or only white space: a new column that is mostly empty was made from cells the command could not read.
- `rows` of an input is `null` when the command stopped before the end of the file. An input it did not come to is not in the list.
- `warnings` has one entry for each kind of warning, with how many there were and the first ten different ones.
- A run that fails answers in the same shape, with `succeeded` false, the reasons in `errors` and, unless a file was written, `output` null. So do arguments that cannot be read.
- `report` is the answer of `--report-only` (`remove-columns`, `remove-constants`), and `namesNotInTheInput` the names `--ignore-missing` skipped.
- The document is ASCII, with other characters as `\uXXXX`. With `--verbose` the log goes to the standard error.

### Columns by pattern

The list of columns of `remove-columns`, `reorder-columns`, `normalize`, `one-hot-encoding`, `stats`, `window`, `clean` and `drop-duplicates` takes patterns beside names: `*` is any run of characters, `?` is one, and case counts. A pattern gives its columns in the file's order.

```bash
fileprepper remove-columns -i wide.csv -o out.csv -c "*_delta,sensor_0?,notes"
```

A pattern that reaches no column is refused, as a name that is not there is. A column whose own name is written is that column (`Smokes?`); `\*` and `\?` are the characters themselves. Quote a pattern, or the shell may expand it into file names.

## Supported File Formats

- **CSV** (.csv) - Comma-Separated Values (a file named `.csv` whose header holds `;`, a tab or `|` and no comma, with the same count on every line, is read with that delimiter; output is always comma-separated)
- **TSV** (.tsv) - Tab-Separated Values
- **JSON** (.json) - JavaScript Object Notation
- **XML** (.xml) - Extensible Markup Language
- **Excel** (.xlsx, .xls) - Microsoft Excel Spreadsheet
- **Parquet** (.parquet) - read

### How cells are read

Every command reads a cell the same way, whatever the machine's locale or time zone:

- **Text** is put in NFC where a file is read: a Korean syllable written as its letters (the form macOS gives many files) is the same text as the syllable written whole, so the cells and column names of the output are in NFC whichever form the input was in.
- **Numbers** are finite and have no separators: `1200`, `-3`, `2.5`, `1e3`. `NaN`, `Infinity`, `1e400` and `1,200` are not numbers to any command. A comma may separate thousands or decimals depending on where a file was written (`1,234` is 1234 or 1.234), so say which with `clean`.
- **Dates** are read keeping the clock as written (`2026-01-02T23:30:00Z` is 23:30 on the 2nd on every machine), month first for `01/02/2026`, and `20260102`, `202601020304` and `20260102030405` are dates too.
- A file with **no columns** (empty) or with a **column name written twice** is refused; a file with a header and no rows keeps the columns its command makes, except for `one-hot-encoding` and `split-list`, which need rows to know them.

---

## Commands

### Data Transformation

#### normalize

Normalize numeric columns

```bash
fileprepper normalize --input <input> --output <output> --columns <columns> --method <method> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Columns to normalize (required) |
| `-m`, `--method` `<method>` | Normalization method (MinMax/ZScore/Robust) (required) |
| `--min` `<min>` | Min value for MinMax scaling [default: 0] |
| `--max` `<max>` | Max value for MinMax scaling [default: 1] |

#### scale

Scale numeric columns using specified methods

```bash
fileprepper scale --input <input> --output <output> --scaling <scaling> [options]
```

| Option | Description |
|--------|-------------|
| `-s`, `--scaling` `<scaling>` | Scaling methods in format column:method (e.g. Price:MinMax,Score:Standardization) (required) |

#### one-hot-encoding

Perform one-hot encoding on categorical columns

```bash
fileprepper one-hot-encoding --input <input> --output <output> --columns <columns> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Columns to encode (required) |
| `--drop-first` | Drop first category |
| `--keep-original` | Keep original columns |

#### convert-type

Convert data types of columns

```bash
fileprepper convert-type --input <input> --output <output> --conversions <conversions> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--conversions` `<conversions>` | Type conversions in format column:type[:format] (e.g. Date:DateTime:yyyy-MM-dd) (required) |
| `--culture` `<culture>` | Culture for parsing (e.g. en-US, ko-KR) [default: en-US] |

#### extract-date

Extract components from date columns

```bash
fileprepper extract-date --input <input> --output <output> --extractions <extractions> [options]
```

| Option | Description |
|--------|-------------|
| `-e`, `--extractions` `<extractions>` | Date extractions in format column:component1,component2[:format]; separate several extractions with ';' (e.g. OrderDate:Year,Month;ShipDate:Year) (required) |
| `--culture` `<culture>` | Culture for parsing dates [default: en-US] |
| `--append-to-source` | Append to source file |
| `--output-column` `<output-column>` | Output column template |

#### datetime

Parse DateTime and extract features

```bash
fileprepper datetime --input <input> --output <output> --column <column> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--column` `<column>` | Column to parse/transform (required) |
| `-m`, `--mode` `<mode>` | Operation mode: parse, excel, features [default: parse] |
| `-f`, `--format` `<format>` | Input format for parse mode (e.g., 'yyyy-MM-dd HH:mm', 'yyyyMMddHHmm') |
| `-of`, `--output-format` `<output-format>` | Output format [default: yyyy-MM-dd HH:mm:ss] |
| `-ft`, `--features` `<features>` | Features to extract (comma-separated): Year,Month,Day,Hour,Minute,DayOfWeek,DayOfYear,WeekOfYear,Quarter |
| `--remove-original` | Remove original column after feature extraction |

#### string

String operations (substring, concat, replace, trim, upper, lower)

```bash
fileprepper string --input <input> --output <output> [options]
```

| Option | Description |
|--------|-------------|
| `-m`, `--mode` `<mode>` | Operation mode: substring, concat, replace, trim, upper, lower [default: trim] |
| `-c`, `--column` `<column>` | Column to operate on |
| `-oc`, `--output-column` `<output-column>` | Output column name (default: same as input or auto-generated) |
| `-s`, `--start-index` `<start-index>` | Start index for substring (0-based) [default: 0] |
| `-l`, `--length` `<length>` | Length for substring (default: to end) |
| `-cols`, `--columns` `<columns>` | Columns to concatenate (comma-separated) |
| `-sep`, `--separator` `<separator>` | Separator for concat |
| `-old`, `--old-value` `<old-value>` | Value to replace |
| `-new`, `--new-value` `<new-value>` | Replacement value |
| `-tm`, `--trim-mode` `<trim-mode>` | Trim mode: both, start, end [default: both] |

#### conditional

Create a new column based on conditional logic (if-then-else)

```bash
fileprepper conditional --input <input> --output <output> --output-column <output-column> --conditions <conditions> [options]
```

| Option | Description |
|--------|-------------|
| `-oc`, `--output-column` `<output-column>` | Name of the new column to create (required) |
| `-c`, `--conditions` `<conditions>` | Condition-value pairs (format: 'Column operator Value : ResultValue'). Example: 'Price > 100 : High'. Multiple conditions evaluated in order (first match wins). (required) |
| `-e`, `--else` `<else>` | Default value if no conditions match (else value) |

#### expression

Create computed columns from arithmetic expressions

```bash
fileprepper expression --input <input> --output <output> --expressions <expressions> [options]
```

| Option | Description |
|--------|-------------|
| `-e`, `--expressions` `<expressions>` | Column expressions (format: 'output=expression' or 'output=expression@position', space-separated) (required) |
| `-r`, `--remove-source` | Remove source columns used in expressions |

### Data Cleaning

#### fill-missing

Fill missing values in columns

```bash
fileprepper fill-missing --input <input> --output <output> --methods <methods> [options]
```

| Option | Description |
|--------|-------------|
| `-m`, `--methods` `<methods>` | Fill methods in format column:method[:value] (e.g. Age:Mean or Score:FixedValue:0) (required) |
| `--append-to-source` | Keep each column as it is and add the filled one after the others |
| `--output-column` `<output-column>` | Name of an added column (with --append-to-source); {column} is replaced, e.g. {column}_filled |

#### drop-duplicates

Remove duplicate rows

```bash
fileprepper drop-duplicates --input <input> --output <output> [options]
```

| Option | Description |
|--------|-------------|
| `--keep-first` | Keep first occurrence of duplicates |
| `--subset-only` | Require --columns, rather than compare whole rows without it |
| `-c`, `--columns` `<columns>` | Columns to compare rows by (default: every column) |

#### replace

Replace values in specified columns

```bash
fileprepper replace --input <input> --output <output> --replacements <replacements> [options]
```

| Option | Description |
|--------|-------------|
| `-r`, `--replacements` `<replacements>` | Replacement rules in format column:oldValue=newValue[;oldValue2=newValue2] (required) |

#### remove-constants

Remove constant or low-variety columns from the input file

```bash
fileprepper remove-constants --input <input> --output <output> [options]
fileprepper remove-constants --input <input> --report-only [--json]
```

| Option | Description |
|--------|-------------|
| `-t`, `--threshold` `<threshold>` | Remove columns whose distinct values / rows is at or below this (0.0 = exact constants only, 0.01 = at most 1% distinct values) [default: 0] |
| `--report-only` | Say which columns would be removed and why, and write no file |

#### clean

Clean CSV numeric data (remove thousand separators)

```bash
fileprepper clean --input <input> --output <output> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Target columns to clean (if empty, all columns are cleaned, space-separated) |
| `-s`, `--separator` `<separator>` | Thousand separator character to remove [default: ,] |
| `-val`, `--validate` | Validate that cleaned values are valid numbers |
| `--strip-cr` | Strip carriage return (\r) characters from field values |

### Column Operations

#### add-columns

Add new columns to the CSV file with specified values

```bash
fileprepper add-columns --input <input> --output <output> --columns <columns> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Columns to add in format name=value (e.g. Age=30,City=Seoul) (required) |

#### remove-columns

Remove specified columns from the input file

```bash
fileprepper remove-columns --input <input> --output <output> --columns <columns> [options]
fileprepper remove-columns --input <input> --output <output> --where "missing>0.5"
fileprepper remove-columns --input <input> --where "missing>0.5" --report-only [--json]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Columns to remove, by name or pattern (*_delta); required unless --where is given |
| `--where` `<where>` | Remove the columns that meet every condition on what they hold: missing (share of empty cells) or distinct (number of values), e.g. missing>0.5 |
| `--ignore-missing` | Skip a name that is not a column of the input, with a warning, instead of failing |

`--where` takes `missing` (the share of the rows whose cell is empty or only white space, from 0 to 1; a text such as `NA` is a value) and `distinct` (how many different texts, an empty cell being one) with `>`, `>=`, `<`, `<=` or `=`. Several conditions (`"missing>0.5,distinct<=3"`) must all hold; `--columns` beside them adds its own columns. Quote a condition: `<` and `>` redirect in a shell.

`--report-only` gives the columns with the reason for each (`named`, or the conditions). With `--json` it is the `report` of the document, here and for `remove-constants` (`constant`, `low-variety`):

```json
{
  "rows": 4,
  "inputColumnCount": 5,
  "columns": [
    { "column": "gone", "reason": "missing>0.5", "distinct": 3, "missing": 0.75 }
  ]
}
```

#### rename-columns

Rename columns in the input file

```bash
fileprepper rename-columns --input <input> --output <output> --mappings <mappings> [options]
```

| Option | Description |
|--------|-------------|
| `-m`, `--mappings` `<mappings>` | Column rename mappings in format oldName:newName (required) |
| `--ignore-missing` | Skip a name that is not a column of the input, with a warning, instead of failing |

#### reorder-columns

Reorder columns in the specified order

```bash
fileprepper reorder-columns --input <input> --output <output> --order <order> [options]
```

| Option | Description |
|--------|-------------|
| `--order` `<order>` | Desired column order, by name or pattern (*_delta) (required) |
| `--ignore-missing` | Skip a name that is not a column of the input, with a warning, instead of failing |

#### column-interaction

Perform operations between columns

```bash
fileprepper column-interaction --input <input> --output <output> --source <source> --type <type> --column <column> [options]
```

| Option | Description |
|--------|-------------|
| `-s`, `--source` `<source>` | Source columns (required) |
| `-t`, `--type` `<type>` | Operation type (Add/Subtract/Multiply/Divide/Concat/Custom) (required) |
| `-c`, `--column` `<column>` | Output column name (required) |
| `-e`, `--expression` `<expression>` | Custom expression (use $1, $2, etc.) |
| `--default-value` `<default-value>` | Default value for errors |

### Data Organization

#### merge

Merge multiple files vertically (concatenate) or horizontally (join)

```bash
fileprepper merge --output <output> --type <type> [options]
```

| Option | Description |
|--------|-------------|
| `-p`, `--input-pattern` `<input-pattern>` | Glob pattern for input files (e.g., 'data/*.csv') |
| `-t`, `--type` `<type>` | Merge type: Vertical (concatenate rows) or Horizontal (join columns) (required) |
| `-j`, `--join-type` `<join-type>` | Join type for horizontal merge: Inner, Left, Right, Full [default: Inner] |
| `-k`, `--key-columns` `<key-columns>` | Key columns for horizontal merge (comma-separated) |
| `-m`, `--join-mappings` `<join-mappings>` | Join column mappings for heterogeneous column names (format: 'left:right' or 'left:right:output', space-separated) |

#### merge-asof

Merge two files based on nearest time matching (merge_asof)

```bash
fileprepper merge-asof --input <input> --output <output> --left-on <left-on> --right-on <right-on> [options]
```

| Option | Description |
|--------|-------------|
| `-l`, `--left-on` `<left-on>` | Column name in left file to use for matching (typically datetime) (required) |
| `-r`, `--right-on` `<right-on>` | Column name in right file to use for matching (typically datetime) (required) |
| `-d`, `--direction` `<direction>` | Matching direction: Backward (most recent <=; among equal times the last row in the file), Forward (nearest >=; the first row), or Nearest (closest; the earlier when equally close) [default: Backward] |
| `-t`, `--tolerance` `<tolerance>` | Maximum time difference allowed for matching (in seconds). If not specified, no tolerance limit is applied. |
| `-s`, `--suffix` `<suffix>` | Suffix to add to right file columns to avoid name conflicts [default: _right] |

#### data-sampling

Sample data from the input file

```bash
fileprepper data-sampling --input <input> --output <output> --method <method> [options]
```

| Option | Description |
|--------|-------------|
| `-m`, `--method` `<method>` | Sampling method (Random/Systematic/Stratified) (required) |
| `-s`, `--size` `<size>` | Sample size: a share of the rows below 1, or their number; not used by Systematic |
| `--seed` `<seed>` | Random seed for reproducibility |
| `--stratify` `<stratify>` | Column for stratified sampling |
| `--interval` `<interval>` | Interval for systematic sampling |

#### convert-format

Convert file format

```bash
fileprepper convert-format --input <input> --output <output> --target <target> [options]
```

| Option | Description |
|--------|-------------|
| `-t`, `--target` `<target>` | Target format (CSV/TSV/PSV/JSON/XML) (required) |
| `-e`, `--output-encoding` `<output-encoding>` | Output file encoding [default: utf-8] |
| `--pretty` | Pretty print for JSON/XML |
| `--root` `<root>` | Root element name for XML [default: root] |
| `--item` `<item>` | Item element name for XML [default: item] |

#### unpivot

Transform wide format data to long format (unpivot)

```bash
fileprepper unpivot --input <input> --output <output> --column-groups <column-groups> --value-columns <value-columns> [options]
```

| Option | Description |
|--------|-------------|
| `-b`, `--base-columns` `<base-columns>` | Base columns to keep in every output row (space-separated) |
| `-g`, `--column-groups` `<column-groups>` | Column groups to unpivot (space-separated) (required) |
| `-idx`, `--index-column` `<index-column>` | Name for the index column in output [default: Index] |
| `-vc`, `--value-columns` `<value-columns>` | Names for value columns in output (space-separated) (required) |
| `-se`, `--skip-empty` | Skip rows where all value columns are empty |

#### explode

Turn list columns (a JSON list per cell) into one row per element

```bash
fileprepper explode --input <input> --output <output> --columns <columns> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | List columns to explode together (comma-separated); in each row their lists must have the same length (required) |

#### split-list

Split list columns of one length (a JSON list per cell) into one column per position: name.0, name.1, …

```bash
fileprepper split-list --input <input> --output <output> --columns <columns> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | List columns to split (comma-separated); every list of a column must have the same length (required) |

#### filter-rows

Filter rows based on column conditions (e.g., Age:GreaterThan:30)

```bash
fileprepper filter-rows --input <input> --output <output> --conditions <conditions> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--conditions` `<conditions>` | Filter conditions in format column:operator:value (e.g., Age:GreaterThan:30). Operators: Equals, NotEquals, GreaterThan, GreaterOrEqual, LessThan, LessOrEqual, Contains, NotContains, StartsWith, EndsWith (required) |

### Data Analysis

#### stats

Calculate basic statistics on numeric columns

```bash
fileprepper stats --input <input> --output <output> --columns <columns> --stats <stats> [options]
```

| Option | Description |
|--------|-------------|
| `-c`, `--columns` `<columns>` | Target columns (required) |
| `-s`, `--stats` `<stats>` | Statistics to calculate (Mean/StandardDeviation/Min/Max/Median/Q1/Q3/ZScore/RobustZScore/PercentRank/MAD) (required) |
| `--suffix` `<suffix>` | Suffix for output column names [default: _stat] |
| `--default-value` `<default-value>` | Default value for errors |

#### aggregate

Aggregate data based on group by columns

```bash
fileprepper aggregate --input <input> --output <output> --group-by <group-by> --aggregates <aggregates> [options]
```

| Option | Description |
|--------|-------------|
| `-g`, `--group-by` `<group-by>` | Columns to group by (required) |
| `-a`, `--aggregates` `<aggregates>` | Aggregates as column:function:output (e.g. Sales:Sum:TotalSales); several are separated by commas or spaces, or given by repeating `-a`. Functions — the same as `window`: Sum, Mean (or Average), Count (0 for a group with no values), Min, Max, Median, Std and Var (of a sample: n - 1), First, Last. All but Count, First and Last read numbers only; First and Last give the first and the last cell that holds something, as written (required) |
| `--order-by` `<column>` | The column whose order says which row of a group is First and Last — numbers, dates or text; a row with an empty cell is neither, unless its whole group has none. Without it: the file's order |
| `--append-to-source` | Append result to source file |
| `--output-column` `<output-column>` | Output column name template when appending |

### Feature Engineering

#### create-lag-features

Create lag features from time series data for machine learning

```bash
fileprepper create-lag-features --input <input> --output <output> --group-by <group-by> --time-column <time-column> --lag-columns <lag-columns> --lag-periods <lag-periods> [options]
```

| Option | Description |
|--------|-------------|
| `-g`, `--group-by` `<group-by>` | Columns to group by, comma-separated (e.g., Part Number, Entity ID) (required) |
| `-t`, `--time-column` `<time-column>` | Column representing time/sequence for sorting within groups (numbers if all values are numbers, dates if all are dates, else text); not in the output unless it is also a keep column (required) |
| `-l`, `--lag-columns` `<lag-columns>` | Comma-separated list of columns to create lag features from (required) |
| `-p`, `--lag-periods` `<lag-periods>` | Comma-separated list of lag periods in rows, not time units (e.g., 1,2,3) (required) |
| `--target` `<target>` | Target column to predict (optional, will be kept in output) |
| `--drop-nulls` | Drop rows with null lag values |
| `-k`, `--keep-columns` `<keep-columns>` | Comma-separated list of additional columns to keep in output |

#### window

Apply window operations (resample or rolling aggregations)

```bash
fileprepper window --input <input> --output <output> --type <type> --columns <columns> [options]
```

| Option | Description |
|--------|-------------|
| `-t`, `--type` `<type>` | Window type: resample (time-based) or rolling (row-based) (required) |
| `-m`, `--method` `<method>` | Aggregation method: mean, min, max, sum, count, std, var, median, first, last [default: mean] |
| `-c`, `--columns` `<columns>` | Target columns to aggregate (comma-separated) (required) |
| `-tc`, `--time-column` `<time-column>` | Time column (required for resample). For rolling it is optional: a row earlier than the one before it in its group is then refused |
| `-w`, `--window` `<window>` | Window size for resample: a whole number and an upper-case unit, e.g., '5T' (5 minutes), '1H' (1 hour), '1D' (1 day) |
| `-ws`, `--window-size` `<window-size>` | Window size in rows for rolling aggregation [default: 3] |
| `-s`, `--suffix` `<suffix>` | Suffix for rolling aggregation output columns [default: _rolling] |
| `--offset` `<offset>` | For rolling: how many rows before its row a window ends. 0 includes the row itself, 1 leaves it out (for a feature made of the column to predict) [default: 0] |
| `-g`, `--group-by` `<group-by>` | Columns that tell the series of the table apart (comma-separated): a window covers rows of its own group only |

A rolling window reads the rows in the file's order. In a table of several series name the columns that tell them apart, or a window at the start of one
covers the end of another. The mean of the three rows before each, within its store and item, and refused if the days are out of order:

```bash
fileprepper window -i sales.csv -o out.csv -t rolling -m mean -c sales -ws 3 --offset 1 -g store,item -tc day
```

## Advanced Usage

### Multi-Column Processing

Most commands support processing multiple columns simultaneously for efficiency:

```bash
# Normalize 5 columns at once
fileprepper normalize -i data.csv -o normalized.csv \
  -c "Age,Height,Weight,Salary,Score" -m MinMax --verbose

# Convert 4 types simultaneously
fileprepper convert-type -i data.csv -o typed.csv \
  -c "Date:DateTime:yyyy-MM-dd,Age:Integer,Active:Boolean,Salary:Decimal"

# Fill missing values in 3 columns with different strategies
fileprepper fill-missing -i data.csv -o filled.csv \
  --methods "Age:Mean,City:Mode,Score:Median"
```

### Error Handling

```bash
# Ignore errors and continue processing
fileprepper normalize -i dirty.csv -o normalized.csv \
  -c "Age,Salary" -m MinMax --ignore-errors --verbose

# Use default value for calculation errors
fileprepper stats -i data.csv -o stats.csv \
  -c "Value" --stats "Mean" --default-value "0" --ignore-errors
```

### Pipeline Workflows

Chain multiple commands for complex data transformations:

```bash
# Complete data preparation pipeline
# Step 1: Clean missing values
fileprepper fill-missing -i raw.csv -o step1.csv \
  --methods "Age:Mean,City:Mode" --verbose

# Step 2: Filter valid data
fileprepper filter-rows -i step1.csv -o step2.csv \
  -c "Age:GreaterThan:0,Age:LessThan:120" --verbose

# Step 3: Normalize numeric columns
fileprepper normalize -i step2.csv -o step3.csv \
  -c "Age,Salary,Score" -m MinMax --verbose

# Step 4: Create lag features for time series
fileprepper create-lag-features -i step3.csv -o step4.csv \
  --group-by "ID" --time-column "Date" \
  --lag-columns "Score" --lag-periods "1,2,3" --verbose

# Step 5: Convert to JSON format
fileprepper convert-format -i step4.csv -o final.json \
  --target JSON --pretty --verbose

# Cleanup intermediate files
rm step1.csv step2.csv step3.csv step4.csv
```

### Batch Processing with Shell Scripts

Process multiple files with loops:

```bash
# Process all CSV files in a directory
for file in data/*.csv; do
    output="processed/$(basename "$file")"
    fileprepper normalize -i "$file" -o "$output" -c "Age,Salary" -m MinMax
done

# Apply same transformation to multiple files
files="jan.csv feb.csv mar.csv"
for file in $files; do
    fileprepper filter-rows -i "$file" -o "filtered_$file" \
      -c "Status:Equals:Active"
done
```

---

## Tips & Best Practices

1. **Test with small files first** - Verify commands work correctly on sample data before processing large datasets
2. **Use --help extensively** - Every command has detailed built-in help: `fileprepper <command> --help`
3. **Check headers** - Ensure `--has-header` matches your data (default is true)
4. **Enable verbose mode** - Use `--verbose` to see detailed progress and validation results
5. **Error handling** - Use `--ignore-errors` for dirty data that may have parsing issues
6. **Backup originals** - Always keep copies of original data before transforming
7. **Watch column names** - Column names are case-sensitive and must match exactly
8. **Quote arguments** - Use quotes for arguments with spaces or special characters
9. **Pipeline incrementally** - Build complex workflows step-by-step, validating each stage

---

## Troubleshooting

### Installation Issues

```bash
# Install as global .NET tool
dotnet tool install -g fileprepper-cli

# Update if already installed
dotnet tool update -g fileprepper-cli

# Uninstall and reinstall
dotnet tool uninstall -g fileprepper-cli
dotnet tool install -g fileprepper-cli

# Run from source for development
cd src/FilePrepper.CLI
dotnet run -- <command> [options]
```

### Command Not Found

- Ensure .NET global tools path is in your PATH environment variable
- On Windows: `%USERPROFILE%\.dotnet\tools`
- On Linux/Mac: `~/.dotnet/tools`

### Invalid Column Names

- Check for typos - column names are case-sensitive
- Use exact names from CSV headers
- Quote column names with spaces: `--columns "First Name,Last Name"`
- Verify the file has headers if using `--has-header true`

### File Format Issues

- Check file encoding (UTF-8 recommended)
- Verify CSV delimiter matches file (a tab for `.tsv`; for any other name `;`, a tab or `|` is recognised when every line holds it the same number of times, otherwise a comma)
- Look for malformed rows or inconsistent column counts
- Use `--ignore-errors` to skip problematic rows

### Performance Issues

- Large files (>1GB) may need increased memory
- Consider splitting large files into smaller batches
- Use appropriate data types (Integer vs Decimal) for better performance
- Close other applications to free up system resources
- For very large datasets, consider using a database or big data tools

### Common Error Messages

**"Input file not found"**
- Verify file path is correct (use absolute paths or correct relative paths)
- Check file exists: `ls <file>` (Linux/Mac) or `dir <file>` (Windows)

**"Invalid argument format"**
- Check command syntax with `--help`
- Ensure comma-separated lists have no spaces (or quote the entire argument)
- Verify operators and method names are spelled correctly

**"Column not found"**
- Verify column name matches exactly (case-sensitive)
- Check file has headers if using `--has-header true`
- List headers: `head -1 file.csv`

**"Failed to parse value"**
- Data may not match expected type (e.g., text in numeric column)
- Use `--ignore-errors` to skip invalid values
- Specify `--default-value` for error cases

---

## Getting Help

- **Built-in help**: `fileprepper --help` or `fileprepper <command> --help`
- **Documentation**: https://github.com/iyulab/FilePrepper
- **Issues**: https://github.com/iyulab/FilePrepper/issues
- **Examples**: See `docs/Common-Scenarios.md` for real-world examples

---
