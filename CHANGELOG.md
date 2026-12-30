# Changelog

All notable changes to FilePrepper will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **Every command takes `--json`** and then answers with one document, the same shape for all and for a run that failed: the rows and columns of each input, the
  rows of the output and how many cells of each column are empty, the columns added and removed, the warnings with their number, and the errors. A command said
  only that it had ended well, so a script could not tell a column made of unread cells from a good one without opening the file.
- `ITask.Outcome` (`TaskOutcome`) has the same counts for a caller of the library.
- **`window --group-by` keeps the windows of one series apart from the next.** A rolling window at the start of a series covered the end of the one before it, and
  resampling made one row of all the series in a window; both reported success. Rows keep their order; a resampled table has the group columns first.
  `DataPipeline.Rolling` and `Resample` take `groupByColumns`.
- **`window --type rolling --offset n` ends a window n rows before its row** (`offset` of `DataPipeline.Rolling`). With 1 the row itself is not in it, as a feature made of the column to predict needs.
- `window --type rolling --time-column` refuses a row earlier than the one before it in its group. The option was ignored for a rolling window.
- `create-lag-features --group-by` takes several columns, separated by commas.
- `DataPipeline.ParseDateTime`, `ParseKoreanTime`, `ParseExcelDate` and `ExtractDateFeatures` take `unread`, which is told how many cells of the column they could not
  read, and the first one. What becomes of such cells is as before: they stay, or give empty ones.

### Changed

- **Breaking: the JSON of `--report-only` is under `report`** of the document `--json` writes, and its `notInTheInput` is `namesNotInTheInput` beside it.
- **Breaking: `ITask` has `Outcome`.** A task made from `BaseTask<T>` has it already.
- **Breaking: `CreateLagFeaturesOption.GroupByColumn` is `GroupByColumns`**, a list. On the command line a group column whose name has a comma in it is now two.
- **Breaking: the z-score of a column of one value is 0** on every path. `normalize -m ZScore` wrote the column's mean in place of it, and `DataPipeline.Normalize`
  with an output column refused the column.
- **Breaking: a new column is refused when its name is taken.** `one-hot-encoding`, `stats`, `window --type rolling`, `create-lag-features` and `unpivot` wrote
  it over the column that had the name - one of the input, or another they had just made - and reported success. Rename the column that is in the
  way, or give another suffix.
- `create-lag-features --keep-columns` refuses a column the input does not have; it was left out without a word.
- **Breaking: the `DataPipeline.Normalize` that adds a column divides a z-score by the deviation over n**, as the one that normalizes in place, `normalize` and `scale` do. It divided
  by the sample deviation (n - 1), which `GetStatistics` still reports as `Std`.
- **Breaking: `stats` gives the quartiles `DataPipeline.GetStatistics` and `normalize` use**, by linear interpolation between the ranks: the `Q1` of 1, 2, 3, 4 is 1.75. It took the median of each half, 1.5.
- **Breaking: `stats --stats RobustZScore` scores an outlier by its distance**, (x - median) / (1.4826 x MAD) as documented. Values were first cut to three MADs
  from the median, so no score went beyond 2.02 however far out the value was. `MathUtils.GetWinsorizedValue`, which did that, is gone.
- **Breaking: `unpivot` keeps a row whose values are 0.** A `0` counted as an empty cell (`0.0` did not), so by default those rows were missing from the
  output, though the option speaks of empty ones. `DataPipeline.Unpivot` did the same. To drop them, use `filter-rows` on the long table.
- **Breaking: `drop-duplicates --columns` compares rows by those columns**, with or without `--subset-only`. Without it the columns were ignored and whole rows
  compared. `--subset-only` is still taken, and refuses a run that names no column.
- **Breaking: `data-sampling` refuses a `--size` like 2.7**, which is neither a share of the rows nor a number of them; it took 2. `--method Systematic` no longer asks for
  a size, which it never used.
- **Breaking: `DataPipeline` refuses a new column whose name is taken**, as the commands do: `Rolling`, `ExtractDateFeatures`, `RenameColumn`, `Resample`, `Aggregate`, `Unpivot`, `Normalize` under
  its default name, and the source and metadata columns of `ConcatCsvAsync`. They wrote over the column or made a second of its name, which cannot be read back.
  The refusal is an `ArgumentException`.
- **Breaking: `DataPipeline` refuses a column it does not have** in `RemoveColumns`, `RenameColumn`, `Normalize`, `FillMissing`, `ParseDateTime`, `ParseKoreanTime`, `ParseExcelDate`,
  `ExtractDateFeatures`, `Rolling` and `Resample`, as it did in the others. A mistyped name was passed over, or gave an empty column. A table made of no rows has no columns and takes any name.
- `drop-duplicates`, `unpivot`, `explode`, `split-list`, `stats`, `window --type rolling` and `data-sampling` read a delimited file a row at a time instead of
  holding it: 1,000,000 rows of 7 columns (46 MB) took 0.7 to 2.1 GB and take 50 to 270 MB. `drop-duplicates` keeps the cells it compares, `stats` the numbers
  of its columns, `data-sampling` the rows it takes. The output replaces an existing file only when it is complete.
- `create-lag-features` holds the cells its output is made of, not the table, and writes the output as it makes it: 1,000,000 rows of 7 columns (37 MB) took 1.6 GB and 8.6 s,
  and take 0.3 GB and 3.3 s. The output is the same, and replaces an existing file only when it is complete.
- `stats` says once per column how many cells are not numbers, where it wrote a line for each.
- **Breaking: `BaseTask<T>.RowWork` makes any number of rows of one**: its `Make` gives an `IEnumerable` of rows, for a task of yours that works row by row. One made
  with a function that gives a row or null still works, by a second constructor; a lambda that only ever gives `null` fits both and must say which it is
  (`row => (Dictionary<string, string>?)null`).
- **Breaking:** `MathUtils.PercentRankIn` takes numbers that are already sorted, in place of `CalculatePercentRank`, which sorted them for every value.

### Fixed

- `extract-date` names a cell that is not a date once; its message had the same sentence twice.
- **A column of one value that a double does not hold exactly (`0.1` on every row) is seen as one value.** Its deviation came out as a rounding error
  instead of zero, so `scale` with `Standardization`, the `ZScore` of `stats` and the pipeline wrote 1 (or -1) where 0 belongs.
- **`normalize` keeps the differences of very small numbers.** A column whose range or deviation is under 1e-12 was taken for a column of one value, and every row got the
  same number.
- **Breaking: `data-sampling --method Stratified` takes as many rows as it was asked for.** Every group's share was rounded down by itself, so 10 rows of three groups of
  a third came out as 9. The rows still missing go to the largest remainders. Other rows than before are taken for the same seed.
- **A sample of 0.29 of 100 rows is 29 rows**, not 28.
- **Breaking: `DataPipeline.Normalize(columns, NormalizationMethod.Robust)` is robust.** It wrote the z-score, so a model trained on its output must be trained again. It refuses a column whose interquartile range is zero, as `normalize` does.
- `DataPipeline.Normalize` normalizes a column named twice once; the second time used the numbers of before the first.
- **Breaking: a pipeline keeps a column the first row has no value for.** `DataPipeline.FromData` and the `Normalize` that adds a column took the columns from the first row, so
  one that only later rows had - the year of a date, when the first date is not one - was gone. An aggregate of no groups keeps its columns too.
- `DataPipeline.ConcatCsvAsync` joins files that have a `SourceFile` column of their own; the second was refused for a header that does not match.
- `DataPipeline.ParseKoreanTime` leaves an empty cell for a time that does not exist (`오후 13:00:00`, `오전 9:61:00`), as for any other it cannot read; one ended the run. `오전 13:00:00` is such a time too; it was read as one in the afternoon.
- `DataPipeline.ParseExcelDate` leaves a number no date has (`10000000000`) as it is; one ended the run.
- **The pipeline `FilterRows` and `DropDuplicates` return has rows of its own.** It shared them, so filling or scaling a part of a table changed the table it came from.
- **`stats --stats PercentRank` sorts a column once**, not once for every row: 20,000 rows took 35 seconds and take less than one.
- `stats` gives the number itself as `Q1` and `Q3` of a column with one number; it gave 0.
- `window` says a mistake of the caller in one line, as the other commands do; it wrote the stack as well.
- `unpivot` writes the long columns also when every row is left out as empty; the output was headed as the input.
- **The C# examples of the README and of `docs/` compile.** `await DataPipeline.FromCsvAsync(path).Normalize(...)`, the shape most of them had,
  does not: the file is read by an awaited call and the steps follow on its result (`var data = await DataPipeline.FromCsvAsync(path);` then
  `await data.Normalize(...)`). Others named options that do not exist (`ScalingMethod`, `JoinKeys`, `Sample`), and the first one filtered on
  `int.Parse(row["Age"]) >= 30` after `Age` had been normalized to 0..1, which threw or dropped every row. CI now compiles every example.
- "67-90% reduction in file I/O" is replaced by what it counted: a chain opens two files, *n* separate commands open 2*n*. It was never a
  measurement of time.

## [0.18.0] - 2026-12-20

### Added

- **`remove-columns --where` removes columns by what they hold**: `--where "missing>0.5"` (the share of empty cells), `"distinct<=1"` (how many
  different values, an empty cell being one). Several conditions must all hold; columns named with `--columns` are removed beside them.
- `remove-columns --report-only` says which columns would go and why, and `--json` (here and on `remove-constants`) gives the report to a program:
  each column with its reason, its number of values and its share of empty cells.
- **Columns can be named by pattern**: `*_delta`, `sensor_0?`. Every option that is a plain list of columns takes them beside names - `remove-columns`,
  `reorder-columns`, `normalize`, `one-hot-encoding`, `stats`, `window`, `clean`, `drop-duplicates`, and the same lists of the tasks' options in code.
  A pattern that reaches no column is refused like a mistyped name. The other commands do not read patterns and refuse one as a name that is not
  there. `ColumnSelector` (`FilePrepper.Utils`) is the same reading for a program of yours.

### Changed

- **Breaking: `replace` finds a number however it is spelled.** A value to replace that is a number (`99`) also replaces `99.0` and `9.9e1`,
  which were left as they were: a column of whole numbers with gaps is often written with decimals by the program that saved it, so a code
  replaced in one file stayed in the next. A spelling listed itself comes first, a number written with a leading zero (`007`) is still
  compared as text, and so is everything that is not a number. To keep one spelling apart, list it with itself as the replacement.
- **Breaking: `DataPipeline.Join` names a column both tables have `value_2`**, as the `merge` command does, where it was `value_right`. To keep the old
  name, rename the column after the join, or give `rightPrefix`.
- `DataPipeline.Join` refuses a name in `selectColumns` that the right table does not have; the column was left out of matched rows and empty in the others.
- **Breaking: `remove-constants --report-only` writes no file.** It asked for an `--output` and wrote a copy of the input there; it now needs none, and
  writes none when one is given. `--output` is still required otherwise.
- **Breaking: `fill-missing --output-column` without `--append-to-source` is refused**; it was ignored. Leave it out to fill in place, or add
  `--append-to-source` for a column beside it.
- **Breaking:** `CsvUtils.ParseNumericColumns` and `CsvUtils.ValidateNumericColumns` are gone; nothing used them. `CsvUtils.TryParseNumeric` reads one cell.
- `remove-constants` reads a delimited file a row at a time instead of holding it.
- `fill-missing`, `scale`, `normalize`, `extract-date`, `datetime` and `column-interaction` do too: 2,000,000 rows of 8 columns (80 MB) took 1.8 to 2.0 GB
  and take 50 to 75 MB. `scale` and `normalize` keep a few running values of a column and read the file once or twice more to have them; a mean, a median
  and `Robust` keep the numbers of their column, a backward fill and an interpolation the ends of its gaps. The output replaces an existing file only when
  it is complete. `column-interaction` refuses an output column the file already has also when the file has no rows.

### Fixed

- **`column-interaction --expression` reads `$10` as the tenth source column**, not as the first followed by a 0. A number past the last source column is
  refused by name.
- **`fill-missing --append-to-source` adds the filled column**, named by `--output-column` (`{column}_filled`), and leaves the one it came from. Both options
  were accepted and ignored, and the column was filled in place. A name that another column has is refused.
- **`fill-missing` with `LinearInterpolation` fills a gap after a 0 in the first row**; the gap was left empty. It no longer searches the whole column for
  each gap.
- **`normalize` no longer leaves a number as it was because another column of its row is empty.** With two columns or more, a row that had no number
  in one of them was passed over whole, so a column came out with scaled and unscaled numbers side by side and success reported, and its least,
  greatest and mean were those of the complete rows only. Each cell is now taken by itself, as `scale` does.
- **`normalize --method Robust` is (value - median) / interquartile range**, as in `DataPipeline.Normalize`. It gave z-scores. A column whose quartiles
  are one value is refused.
- `DataPipeline.Join` with keys of different names lost the key of a right row with no match (`Right`, `Outer`), wrote over a left column whose name a
  prefixed right column came to, and gave no columns when no row matched.

## [0.17.0] - 2026-12-19

### Added

- **`DataPipeline.ReplaceValues`** replaces whole cells of the named columns by their text, as the `replace` command does: a code that stands
  for "unknown" becomes an empty cell, several spellings become one. A column the pipeline does not have is refused.

### Changed

- **Breaking: `aggregate` takes the functions `window` takes, from one table.** `Median`, `Std`, `Var`, `First` and `Last` join `Sum`, `Count`, `Min` and `Max`, and the mean is named `Mean` - `Average` (and `avg`) are still read on the command line. `First` and `Last` give the first and the last cell of a group that holds something, as it is written - a name or a date as much as a number - in the file's order, or in the order of the column `--order-by` names (`AggregateOption.OrderByColumn`: numbers, dates or text; a row with an empty cell is neither, unless its whole group has none). A group's `Std` and `Var` are a sample's (n - 1, and 0 for one value), as in the grouped pipeline; a window's stay the population's. To move: in code, `AggregateFunction` is gone - use `AggregationMethod` (`FilePrepper.Tasks.WindowOps`), `Average` becoming `Mean`; with `--append-to-source`, a column named through `{function}` for an average is now `…Mean…` where it was `…Average…`. The grouped pipeline's `First` and `Last` give the cell as written too (a number was reformatted, and a cell that is not a number was passed over).
- `window --method` reads a function's name the same way (`average` is `mean`), and its message for an unknown name lists the functions.

### Fixed

- **`drop-duplicates` no longer drops a row that only looks like another once its cells are joined.** Rows were compared as their cells
  joined with `|`, so `a|b, c` and `a, b|c` were one row and the second was lost. `DataPipeline.DropDuplicates` did the same.
- **`rename-columns` refuses a new name that another column has.** The two became one column and the values of one were lost, with
  success reported. Names may still be swapped.
- **The commands that make one row from one row pass a delimited file through a row at a time**: `filter-rows`, `expression`,
  `conditional`, `one-hot-encoding`, `add-columns`, `remove-columns`, `rename-columns`, `reorder-columns`, `replace`, `string`,
  `convert-type` and `clean`. They look at one
  row to make one row and held the whole table: 2,000,000 rows of 8 columns (78 MB) took 1.8 to 3.1 GB. The output replaces an
  existing file only when it is complete. A cell that a short row does not have reads as an empty one, as in the other commands, and a
  column name in a condition or an expression that the file does not have is an error also when the file has no rows. `reorder-columns`
  no longer writes a line of column numbers on top of a file that has no header line.
- **A horizontal `merge` by key reads its first file row by row and writes each joined row at once.** It held every file and the
  result, some 100 bytes a cell: 300,000 rows of 120 columns with 80 more joined on passed 9 GB. The other files are still held, to be
  looked up by key, so the large table goes first. The output replaces an existing file only when it is complete.
- **`aggregate` reads its rows once and keeps running values per group, so its memory follows the number of groups and not the
  size of the file.** It held every cell of every column, about 1 KB a row: 3 million rows of 8 columns (148 MB of CSV) took 3.2 GB,
  and a table of ten million did not fit. A median keeps the numbers of its
  column; every other function, `First` and `Last` with `--order-by` included, keeps a few values per group. This covers delimited
  text without `--append-to-source`; appending writes every row back
  with its group's values, and Excel, Parquet and JSON are read whole as before.
- `aggregate` counts a cell that is not a number once in its warning. A column read by two functions had each such cell counted twice.
- Reading a delimited file no longer builds a debug line for every row when debug logging is off.

## [0.16.0] - 2026-12-19

### Changed

- **Breaking: `remove-columns`, `rename-columns` and `reorder-columns` refuse a name that is not a column of the input**, as every other command that acts on a column does: the run fails before anything is written and the message lists the input's columns (`Column 'Pricee' not found in the input file (columns: Id, Price, ...)`). They used to skip such a name with a warning and exit 0, so a mistyped name — or a pattern such as `*_delta`, which is not expanded — left its column in the output, and under `--quiet` nothing at all said so. To keep skipping (one list of names serving files whose columns differ), pass `--ignore-missing`, or set `IgnoreMissingColumns` on the task's options.
- `remove-columns`, `rename-columns` and `reorder-columns` say how many columns their names reached, of how many, and how many of the given names are not columns of the input (`Columns removed: 2 of 5, 3 left; 1 name is not a column of the input: out.csv`, `Columns renamed: 1 of 5`, `Columns placed first: 2 of 5`). The line was the same whether every named column was acted on or none was; a name that is not a column is still skipped with a warning, by design. A task records what it did with the names in `NamedColumns`.

### Fixed

- **A horizontal `merge` by key keeps both columns when the files share a column name.** With `-k` the right file's values were
  written over the left file's, and a left row with no match lost its value to an empty cell, with exit code 0; with `-m` every row
  opened another column (`amount_2`, `amount_3`, …). The right file's column is now named `amount_2`, as in a merge without keys.
- `merge` by several key columns no longer joins rows whose values only look alike when put together (`a|b`,`c` and `a`,`b|c`).
- `merge -j Left` (or `Full`) with a right file that has a header and no rows gives that file's columns, empty, instead of leaving them out.
- `merge -m left:right -j Right` (or `Full`) keeps the key of a right row with no match; the cell came out empty unless an output name was given.
- **`aggregate`'s `Count` counts the cells that hold something, and is 0 for a group with none.** It counted only cells that read
  as numbers, so a count of a date or a name column (`OrderDate:Count:Orders`, as the guide shows) came out empty, and a group
  whose cells were all empty got an empty cell rather than 0. It now counts every non-empty cell, as a count of rows with a value
  is commonly understood. The other functions still read numbers only and leave the cell empty when there are none. The same
  holds for `Count` in the library's grouped pipeline.
- **`aggregate -a` takes several aggregates separated by spaces**, as `merge -i` takes several files — the form was refused as an
  unrecognized argument. Commas and a repeated `-a` work as before, and the help now names all three.

## [0.15.2] - 2026-12-14

### Fixed

- **A JSON file that does not parse is described in the reader's words.** The message carried the parser's own text («Expected depth to be zero at the end of the JSON payload … LineNumber: 0 | BytePositionInLine: 24»); it now says where the text stops being JSON, and that a file which ends before an object or array is closed may be cut off.
- **A zip file that holds no workbook is refused by its file name.** The message named the library and the file's full path, which a server passed on to its caller.

## [0.15.1] - 2026-12-07

### Fixed

- **A workbook, Parquet, JSON, SVMlight or XML file gives its text in one form (NFC), as delimited text already did.** A syllable written as its letters (NFD — the form many files written on macOS hold) was handed on as written by `ExcelUtils.ReadExcelFileAsync`, `ParquetUtils.ReadParquetFileAsync`, `JsonUtils.ReadJsonFileAsync`, `SvmLightUtils.ReadSvmLightFileAsync`, `DataPipeline.FromXmlAsync` and every `DataPipeline.FromFileAsync` of those formats, so the same table converted from one of them did not match itself read from CSV. The CLI's tasks were not affected.

### Changed

- **The `Preprocessor006` example takes its folders and the CLI as options** (`--input-dir`, `--output-dir`, `--cli`; the CLI is looked up on `PATH` by default). It had absolute paths to one machine's disk written into it.

## [0.15.0] - 2026-11-16

### Added

- **JSON Lines (`.jsonl`, `.ndjson`) is read as a table** — one JSON object per line, the shape logs and dataset exports are written in. A `.jsonl` file used to be read as delimited text (one column headed by its first record, so a label "was not found" among columns that were never columns), and the same lines under a `.json` name stopped at the parser's `'{' is invalid after a single JSON value`. Both now read as the array of their lines, null fields as empty cells, blank lines skipped, a record path applying to every line; a `.json` file that is neither one document nor one object per line says what the reader accepts instead of quoting a parser position, and a `.jsonl` line that is no JSON is named by its number. `DataFileFormats.JsonLinesExtensions` lists the extensions (they are in `ReadableExtensions`).

### Fixed

- **A macro-enabled workbook (`.xlsm`), an Excel template (`.xltx`, `.xltm`) and a zip that is no table are no longer read as delimited text.** An extension that named no format was read as CSV, and these files are zips: a template came back as tens of thousands of «rows» of archive bytes under a header such as `PK\u0003\u0004…`, with no error. The first three are read as workbooks (the same zip of XML parts a plain workbook is; `DataFileFormats.ExcelExtensions` is the one list, `ExcelUtils.IsExcelFile` and the CLI read it); a workbook under an extension that names no format is Excel by its content (`xl/workbook.xml`); any other zip is refused with a message that says what it is, as XML is.

## [0.14.0] - 2026-11-09

### Fixed

- **Writing a table with no column to CSV leaves an empty file again.** The CSV 34 writer refuses a record of no fields, so `DataPipeline.ToCsvAsync` on an empty table (a JSON document of `[]` or `{}`, a workbook with no cells) threw `A CSV record must contain at least one field.` instead of writing the empty file the caller can name.
- **A quoted cell with a line break no longer hides a file's delimiter.** The sniffer compared line by line, so the lines of such a record each held fewer delimiters than the others and the file read as one comma column; it now compares records, cutting them as a CSV reader does (a quote opens at the start of a field).

### Changed

- **BREAKING (0.x): CSV reading and writing move to CsvHelper 34.** The library is a rewrite, so the public `CsvUtils.GetDefaultConfiguration` (which returned a CsvHelper 33 `CsvConfiguration`) is replaced by `CsvUtils.ReaderOptions(hasHeader, delimiter)` and `CsvUtils.WriterOptions(delimiter)`, which return CsvHelper 34 option records. What a file means does not change: a short row reads its missing cells as empty, a malformed quote is still refused (CsvHelper 34 would recover from it by default, and an unclosed quote would then swallow the rest of the file as one cell), a cell with a leading or trailing space is still quoted, and a cell that looks like a formula is written as it was read. An application that also references CsvHelper must move to 34 with this version.
- **A one-column table keeps a row whose cell is empty when it is written.** The empty cell is written as `""`; it used to be a blank line, which every reader skips, so the row was gone on the next read.
- **Converting to another delimiter writes every row under the whole header.** A row shorter than the header is padded with empty cells, and a short first data row no longer cuts the header down to its own cells (`a,b,c` with `1,2` first came out as `a b`, then `1 2`).
- `DataPipeline.FromCsvAsync(path, hasHeader: false)` and the file-concatenating pipeline methods with `hasHeader: false` say that a file without a header is not supported there (`NotSupportedException`); they always failed, with an error from the CSV library.

### Fixed

- **A semicolon-, tab- or pipe-delimited file with a quote inside a value (`12" pipe`) was read as one column.** The check that proves a delimiter from the first lines opened a quoted span at any quote, so every delimiter after the mark in that line was hidden and the lines no longer agreed with the header. A quote now opens a span only at the start of a field, as the reader reads it; inside a quoted field a doubled quote is a quote.
- **`DataFrame.ToCsv()` did not quote a header name that holds a comma, a quote or a line break, nor a value with a carriage return.** The header was joined as it was, so a column named `price, usd` became two columns and `size"` an open quote in whatever read the text back (DataLens profiles a frame through this text). Names and values are quoted by one rule.
- **A semicolon-, tab- or pipe-delimited file named `.csv` was read as one column, and every command that named a column said it was not there.** Excel in many locales writes `;` under the name `.csv`, and a database export writes a tab or `|`: read as a comma table the file is a single column headed by its whole first line, so `filter-rows`, `normalize`, `datetime` … failed on "column not found" (the columns listed as one string) or, worse, read the one column. The delimiter of a file not named `.tsv` is now the one its own first lines prove: the header holds no comma outside quotes, holds `;`, a tab or `|` at least once, and the first 50 lines hold it exactly as often (blank lines are skipped). A comma table is untouched, whatever its cells hold (its header has commas), as are a one-column file and a file whose lines disagree on the count or fit two candidates (the comma stays). `DataFileFormats.DelimiterFor` returns it, so the task input, `DataPipeline.FromCsvAsync` and `DataFrame.FromCsvAsync` all read it; output is always comma-separated, so a command run on a semicolon file writes a comma file. A decimal comma stays text (`1,5` is not a number here: run `clean` first).

## [0.13.2] - 2026-11-02

### Fixed

- **`extract-date` gave a different answer on a machine in another time zone, and dates were read by four different lists of forms.** It read with `DateTime.Parse`, so a value ending in `Z` or a UTC offset came back in the machine's own zone: `2026-01-02T23:30:00Z` was the 3rd at 8 o'clock on a UTC+9 machine and the 2nd at 23 o'clock on any other (`datetime` kept the clock as written). `datetime`, `merge-asof` and `extract-date` each took a different set of forms — `20260102` was a date to the first two and an error to the third. `DateText` is the one reader now, with the compact forms (`20260102`, `202601020304`, `20260102030405`) in it, and `convert-type` reads dates through it too.
- **A cell was a number to some commands and not to others, and `aggregate` summed `1,5` as 15.** Two readers were in use: `aggregate`, `stats` and `column-interaction` stripped every comma before reading (`1,5` was 15, `12,34` was 1234, `1,200` was 1200), while `expression`, `filter-rows`, `conditional`, `fill-missing`, `normalize` and `scale` did not read any of them as a number; and the latter took `Infinity` and a value too large for a double (`1e400`) as numbers and wrote `Infinity` into the output. There is one reader now (`NumberText`): a number is finite and has no separators, so `NaN`, `Infinity`, `1e400` and `1,200` are not numbers to any command. Whether a comma separates thousands or decimals is a fact about the file (`1,234` is 1234 or 1.234); run `clean` first to say it is thousands. **`aggregate`, `stats` and `column-interaction` no longer read comma-formatted numbers.**
- **`aggregate` left out cells that were not numbers without saying so.** It now names how many cells of a column it left out and the first one, as `stats` and `expression` already did. Its group key joined the group columns' values with `|` and split them again, so a value holding a `|` broke its group and (`a|b`, `c`) was the group of (`a`, `b|c`).
- **Numbers were written three ways.** `stats` wrote every statistic to four decimals (a column of values near 0.00001 reported a mean of `0.0000`), `aggregate` and `column-interaction` wrote the shortest round-trip form, and `expression` and `normalize` wrote 15 significant digits. All of them write `NumberText.Format` now (15 significant digits).
- **A table written as letters (NFD) answered differently from the same table written as syllables (NFC), with exit code 0.** A Korean syllable written whole and the same syllable written as its letters (the form macOS gives many files) are the same text and different strings, so `filter-rows City:Equals:서울` kept no row of a file in the letters form, `replace` replaced nothing and `conditional` took every row for the else; a name written in one form did not find the column written in the other, and two files in different forms did not concatenate. Text is now put in NFC where an input is read (every task, `DataFrame.FromCsvAsync`, `DataPipeline.FromCsvAsync` and `ConcatCsvAsync`), cells and column names alike, so the output is in NFC whichever form the input was in. **The cells of a file in the letters form change bytes in the output** (not meaning). Two columns that differ only in form are one name and are refused like a repeated one. A file in CP949 was already read correctly and is unchanged.
- **`--quiet` did not silence the spinner's text, and a `remove-constants --report-only` run reported nothing under it.** Every command wrote its line of progress ("Adding columns...", "Analyzing columns...") whether or not the terminal was interactive, and `window` its success line; under `--quiet` a successful run now says nothing. The report a report-only `remove-constants` run exists to give ("Constant or low-variety columns (2): a, b", or that there are none) went only to the log, which `--quiet` turns off: it is now written to the console and `--quiet` does not turn it off. A run that removes columns names them in its success line.
- **`stats` said "Validation failed" without saying what was invalid.** `--stats Mean,Typo` computed the reason ("Invalid statistic: 'Typo'") and dropped it; the table of checks every other command prints on a refusal had been lost from the one of thirteen copies of it that mattered. The thirteen copies are one method now, so they cannot drift apart again.
- **A column the first row did not get was dropped from the whole output.** The output header was the first row's keys alone, so a column made only for some rows vanished when the first row was not one of them while the rows that had it were written without it. `datetime --mode features` made its year, month, … columns only for a row whose date it could read: with a blank date in the first row, the five rows with a date lost the feature columns. The header is now every column any row has, in the order they first appear, and `datetime` gives every row every feature column (empty where the date could not be read).
- **A file with a header and no rows came out headed as the input was, whatever the command did to the columns.** The output header was read off the first row, so with none it fell back to the input's header: `add-columns` without its new column, `aggregate` without its group and total, `unpivot` as wide as it came, `datetime`/`extract-date`/`window`/`stats`/`expression`/`conditional`/`column-interaction` without the columns they add (twelve of thirty commands), and `create-lag-features` on a one-row file (no row has a lag, so no row comes out) the same. The empty output now has the columns the command makes: the task is run once on a probe row to learn them, and `create-lag-features` declares them from its options. `one-hot-encoding` and `split-list` decide their columns from the values, so they refuse a file with no rows instead of writing a guessed schema (`remove-constants` keeps the header: with no rows nothing shows a column to be constant).
- **A file whose header names a column twice was read as a table with one of them gone, and every command reported success.** A row is held by column name, so the second value overwrote the first: with `Id,Price,Price` the first `Price` column left the output and the one that stayed carried the last column's values (29 of 31 commands succeeded on it). The task input, `DataFrame.FromCsvAsync` and `DataPipeline.FromCsvAsync` and `ConcatCsvAsync` now refuse such a file and say which names repeat and in which columns; rename or remove the repeats in the source first. Names that differ only by case are two columns.
- **An empty file made nine commands write a `NoData` table and succeed, while twenty-two others failed on it in ways of their own.** A file with no columns (empty, or a JSON list with no records) is now refused by every command with one message, and no output is written. A file with a header and no rows is a different case and is not changed here.
- **`create-lag-features` ordered the time column as text: with a numeric sequence every lag was the value of the wrong row.** Within a group the rows were sorted by the time column as ordinal text, so `1, 2, ..., 12` came out `1, 10, 11, 12, 2, 3, ...` - the lag-1 of `2` was the value at `12`, the lag-1 of `10` the value at `1` - and the command said it had worked. The time column is now read as numbers when every value is a number, as dates when every value is a date (any form a data file writes), and as text only otherwise, with a warning that says so; rows with the same time keep file order and are counted in a warning, as are rows with no time (they sort first). The guide and the help now say what was true all along: a lag of `n` is the value `n` rows earlier in the group, not `n` periods earlier, and the time column is in the output only if it is a keep column. `--lag-periods 1,x` threw out of the parser with a stack trace; it is now a command-line error that names `x`. The task had no test; it has seven.

- **`merge-asof` compared every left row with every right row, picked among equal times by the luck of an unstable sort, dropped unreadable right rows without a word, and had an option that did nothing.** Each left row now finds its match by binary search in the right file's sorted times, so a join of 200,000 by 200,000 rows takes a moment instead of minutes; the result is the same where it was well defined. Where several right rows have the same time, `Backward` takes the last in the file and `Forward` the first (as pandas does), and `Nearest` takes the closer, the earlier when equally close - before, which row won followed `List.Sort`, which is not stable. A row whose time cannot be read is counted in a warning, left (`1 of 2 left row(s) have no readable time in column 't' and match nothing`) or right (`... cannot be matched`), with the first example; right rows were dropped silently. An empty left file gave "Left column 't' not found in left file"; the matching columns are now checked against each file's header (the message lists the columns) and an empty left file produces the header alone, right columns included. The right file is read in whatever format it is in, not as CSV. `MergeAsOfOption.AllowMultipleMatches` - never exposed on the command line and never read past the first match - is removed. The task had no test; it has ten.

- **A failed command printed the same stack trace three times before the line that said what to change, and `--quiet` and `-v` did nothing.** A task logged the failure with its stack, rethrew it with `throw ex` (which restarts the stack at the logging call), and the command logged it again, then wrote `Error: ...`. A task now lets an exception reach its caller as it is (a validation error is thrown and not also logged), and the command logs a mistake of the caller - a bad value, a column that is not there, a file that cannot be read - at debug level and writes one `Error:` line; an exception that is a defect in the tool keeps its stack in the log. With `--ignore-errors` a task still returns false and logs the failure. `--quiet` ("suppress non-error output") was declared and read by nothing; it now sets the log level to errors and drops the banner and the success, info and warning lines. `-v` after a command (or `--verbose`) now turns on debug logging; on its own `-v` still shows the version. The read of an input file is logged once instead of twice.

- **Thirteen commands succeeded on a column that is not in the file, having done nothing to it.** `normalize -c Pricee`, `scale`, `replace`, `clean`, `filter-rows`, `extract-date`, `datetime`, `string`, `window` and `column-interaction` (and `string --mode concat` with a name that is not a column, which joined an empty piece and its separator) wrote a file and said it worked; a mistyped name is the commonest mistake there is and these were the commands where it passed unnoticed. `BaseTask.GetRequiredColumns` was meant to catch it - nine tasks overrode it, one comment said column existence "will be validated by GetRequiredColumns" - but nothing ever called it. It is now called once, before anything is read or written: a name that is not a column of the input is a validation error that lists the columns (`Column 'Pricee' not found in the input file (columns: Id, Price, ...)`), and the tasks that act on a column say which columns those are (`clean`, `extract-date`, `replace`, `scale`, `string`, `window`'s targets and its time column, and `normalize`, which returned none on purpose). `remove-columns`, `rename-columns` and `reorder-columns` stay tolerant - one list of names can serve files that differ, and tests pin that - but they now log a warning naming the names that matched nothing, so a mistyped name no longer leaves its column untouched in silence. A command-line sweep over every command with a column name that does not exist (32 cases) fails the build if one of them succeeds again.

- **`window` resample lost a column that had no value in its first window, divided by zero for `0T`, dropped rows without a word, and wrote a mistyped column as an empty one.** The output header was taken from the first window's keys, and a window with no number for a column left the key out: with `w` blank in the first five minutes, `--columns v,w` wrote `ts,v` and the later windows' `w` values were gone, with a success. The result now carries every column of the resample in every row (empty where a window had no value). `--window 0T` passed the format check and then divided by zero, and a number too large for an integer overflowed; a window must now be a whole number of at least one minute, hour or day and small enough to be a time span (one reading of it serves the option and the pipeline). A row whose time cell is empty or unreadable belongs to no window; it is still left out, but the log now says how many and shows the first (`2 of 4 row(s) left out: no readable time in column 'ts'`), and a resample in which no row has a readable time is refused instead of writing a header over nothing. A target column with no number to aggregate (a mistyped name, a text column) is named in a warning rather than appearing as an unexplained empty column. The documentation now says what a rolling window does at the start (the first `WindowSize - 1` rows aggregate the rows there are so far) and with blank cells (they take a place in the window and add no value). The task had no test; it has fifteen.

- **`datetime --mode features` skipped a mistyped feature with a warning and exited 0.** `--features Year,Mnth` added `d_Year` only, said "Extracted 1 features", and the file lacked a column the caller asked for; `extract-date` already refused its own mistyped component. An unknown name is now a validation error that lists the valid ones (`Year, Month, Day, Hour, Minute, DayOfWeek, DayOfYear, WeekOfYear, Quarter`), and nothing is written. A number (`3`, which `Enum.TryParse` read as flag bits) and `None` are not features either. Names stay case-insensitive. `DateTimeOption.ParseFeatures` is the one reading of the list, public so a caller can check its own.

- **A list option given more than once used only its first occurrence.** `remove-columns -c a -c b` removed `a` and nothing else, said "Columns removed" and exited 0: 25 list options (`--columns`, `--order`, `--source`, `--group-by`, `--aggregates`, `--conversions`, `--methods`, `--mappings`, `--conditions`, `--extractions`, ... in 21 commands) read the first token of their argument and dropped the rest without a word. They now read every occurrence through one helper, `ListOption`, in the order given - `-c a,b -c c` is `a`, `b`, `c`. A test fails the build if a command reads a token by its position again. `create-lag-features --lag-periods` also reads its numbers in the invariant culture.

- **A task that left a table with no columns reported success: `remove-columns` over every column wrote the old header over blank cells.** `remove-columns a,b,c` on a three-column file removed the values from every row but left the header list untouched, so the writer fell back to it and the output was `a,b,c` over `,,` lines, with "Columns removed" and exit code 0 - the data gone, the shape looking intact. With no rows it wrote a `NoData` placeholder header instead. A task that is given columns and leaves none now stops with `The <task> task left no columns, so there is nothing to write` (nothing is written); an input that had no columns to begin with (an empty file) is unchanged. The check is in the base task, so every task that can empty a table (`remove-columns`, `remove-constants`, and any other) gets it.

- **`remove-constants` wrote a placeholder table when every column was constant, accepted a `NaN` threshold, and called a few-level category "near-constant".** With one data row every column has one value, so all were removed and the output was a `NoData` header over blank lines, reported as a success with exit code 0; the task now refuses to remove every column (the error names the count and suggests `--report-only` or a lower threshold) and writes nothing. `--threshold NaN` passed the range check and silently meant `0`; it is now invalid. The ratio is distinct values / rows and the cut is *at or below* the threshold, so a three-level category over many rows is removed at `0.01` although no value dominates it: the log, the help texts and the guide now say "low-variety" instead of "near-constant", say "at or below" (the guide said "below"), and the task documents that values are compared exactly as text and an empty cell is a value. The task had no test; it has eleven.

- **Output ordered by text is ordered ordinally, the same on every machine.** The one-hot columns of a category, the rows of a grouped aggregation, the files a merge glob matches and the rows of `create-lag-features` within a group were sorted with the default comparer, which is the current culture's: it puts `a` before `B` where an ordinal sort puts `B` before `a`, so the column order of a one-hot encoding and the row order of an aggregation depended on where the program ran. They sort ordinally now.

- **`expression` failed on small and large numbers, ignored `@position`, read `1,5` as 15 and an empty cell as 0, and could not report a mistyped column.** The evaluator wrote each cell back into the expression as text, so a cell such as `0.00001` (`1E-05` as text) was read as `1E` minus `05` and the run failed with `Invalid number: 1E`; the same for `1E+15`. Cells are now the numbers they are. `output=expression@position` was accepted, parsed and ignored - every computed column went last; it is placed now (0 first, `n` after n columns, -1 or past the end last; a column named like a source column replaces it). A cell was read with the loosest number style, so `1,5` became 15, `1,234` 1234 and `$5` 5, and an empty or non-numeric cell became 0 without a word; cells are read as every other task reads them (a point for the decimal, an exponent allowed, no thousands separator or currency sign), and a record in which a column the expression reads is empty or not a number gets an empty result (the run logs how many) instead of a sum over a 0 nobody wrote. The check for non-existent columns could never fire (it only listed names already known to be columns), so a mistyped name surfaced per record as `Invalid number: bb`; it names the mistyped columns before any record is computed. Column names may hold spaces and punctuation (`unit price`, `price($)`), the longest name wins, a sign after another operator (`a*-b`) and an exponent (`1e-3*a`) are read, a divisor is zero only when it is zero (it was refused below 1e-10), and the unused header builder is gone.

- **`conditional`: a cell that is not a number was greater than 100, an empty cell was less than 100, and a value holding a colon could not be compared.** When the value in `Column > 100` is a number, the ordering operators fell back to comparing text for a cell that is not one, so `abc > 100` was true (the junk cell became `High`) and an empty cell was `< 100` (a missing price became `Cheap`). A cell that is empty or not a number now meets none of `>` `<` `>=` `<=` against a numeric value; against a value that is not a number (an ISO date, a word) they still compare text. The condition was split from its result at the first colon, so `Time == 12:30 : Peak` compared with `12` and never matched; a line is split at its first ` : ` (a colon with spaces around it) when it has one and at its first colon otherwise, in validation and in parsing alike. `==`, `!=` and the word operators ignore case, which is now written down.

- **`filter-rows`: `NotContains` was not the opposite of `Contains`, and `StartsWith`/`EndsWith` depended on the machine's culture.** `Contains` ignored case but `NotContains` did not, so with `Name:Contains:al` and `Name:NotContains:al` the row `ALBERT` could pass both; `StartsWith` and `EndsWith` compared case-sensitively in the machine's culture, so on a Turkish machine `Istanbul` did not start with `i`, and an ignorable character such as a soft hyphen made every row 'start with' it. The four text operators now follow one rule - ordinal, ignoring case, the same everywhere - and `NotContains` is exactly the rows `Contains` leaves out. `Equals`/`NotEquals` still compare exactly. A string comparison without a `StringComparison` is now a build error in the library (CA1310), and the Korean AM/PM prefix and the expression parser compare ordinally.

- **Dates were read and written in the machine's culture and time zone, and `WeekOfYear` meant three different things.** Every date went through the current culture: on a Thai machine the output format `yyyy-MM-dd` wrote the Buddhist year (2569); where the time separator is not a colon `HH:mm:ss` wrote `23.30.00`; a day-first culture read `01/02/2026` as 1 February; and a value ending in `Z` or a UTC offset was moved into the machine's zone, so the hour of `23:30Z` came out as 8 (and the day as the next) on a UTC+9 machine. They now go through `DateText`, the counterpart of `NumberText`: the invariant culture, Gregorian calendar, month-first slash dates, and the clock as written - in `DataPipeline.ParseDateTime`, `ParseExcelDate`, `ParseKoreanTime`, `ExtractDateFeatures` and `Resample`, and in the `datetime` and `merge-asof` commands. `WeekOfYear` was the ISO 8601 week in `extract-date`, a Monday-first 'week of Jan 1' counted in the machine's calendar in `DataPipeline.ExtractDateFeatures`, and .NET's four-day rule (not ISO at year ends) in `datetime`; it is the ISO 8601 week everywhere (1 March 2027 is week 9, 31 December 2012 week 1). A default value of a `DataTypeConvert` conversion is checked in the conversion's culture.

- **`string` refused a space to replace, read a mistyped `--trim-mode` as `both`, wrote empty cells for a negative `--length`, and changed letters by the machine's culture.** `replace --old-value " "` failed validation because "required" meant "not blank" - only the empty text is refused now (it matches between every two characters). `--trim-mode tail` trimmed both ends without a word; a value other than `both`, `start` or `end` is now an error. A negative `substring` length silently produced an empty column; it is now a validation error. `upper` and `lower` used the current culture, so on a Turkish machine `title` became `TİTLE`; they are invariant now, as are the `--mode` parsing of `string` and `datetime` and the `{method}` suffix of grouped aggregations. Every command's validation summary was shown only with `--verbose`, so a failed check read "Validation failed. Please check your inputs." and nothing else; it is shown whenever a check fails.

- **`DataPipeline.FillMissing` filled `0` for `Mode`, `Forward` and `Backward`, and for a `Constant` given no value.** Only `Mean`, `Median` and a given `Constant` were implemented; the other three fell through to the text `0`, so a text column filled with `Mode` came out as zeros, and a numeric-looking column lost its gaps' neighbours. They now do what their names say - `Mode` the most frequent non-blank value (text included, a tie takes the one met first), `Forward` and `Backward` the nearest earlier or later non-blank value (gaps before the first or after the last stay empty) - and `Constant` without a value throws instead of writing `0`. `Constant` also fills a column that holds no numbers. A column with nothing to read the fill from is left as it is.

- **`window` and `DataPipeline.Rolling`/`Resample` can aggregate with `var`, `median`, `first` and `last`.** `AggregationMethod` listed ten methods, but the pipeline computed six and refused the rest with "Unknown aggregation method: Median", and the `window --method` option accepted six names. All ten work now; `var` is the population variance, the square of `std`, which already divided by n.

- **The public documentation covers `DataPipeline`'s `FillMethod`, `DateFeatures`, `RowCount` and `ColumnNames`, and the options and tasks of `string`, `datetime`, `filter-rows`, `conditional` and `expression`.**

- **`scale`, `replace` and `extract-date` failed on any input from the command line.** `scale` and `replace` built their task options without the list of
  columns the task validates ("At least one columns must be specified"); `extract-date` split `--extractions` on the comma that separates a column's
  components, so a column could be given one component only, and without `--append-to-source` it asked for an output column template the command never
  passed on. They now run: `--extractions` separates several extractions with `;` (`OrderDate:Year,Month;ShipDate:Year`; a list that used a comma between
  one-component extractions needs the `;`), and the output columns default to `{column}_{component}` (`--output-column` changes it).

- **The README's command-line examples named commands and options the tool does not have.** The first example, `fileprepper normalize-data`, failed
  (the command is `normalize`), as did `fill-missing-values`, `basic-statistics`, and `--sample-size`, `--stratify-column`, `--agg-columns`, `--direction`
  and `--keep` on the commands that take `--size`, `--stratify`, `--aggregates`, `--type` with `--key-columns`, and `--keep-first`. The README and
  `docs/README.md`, the quick start and the scenarios guide now show invocations that run, the CLI guide is written from each command's `--help`, and a test checks every `fileprepper <command> ...` in the documents against the real command tree. A progress write-up (`FILEPREPPER_PHASE2_COMPLETE.md`) is removed from `docs/`.

- **The package ships its XML documentation.** The library carried doc comments in the source but never generated the `.xml` file, so IntelliSense and any reader of the
  package saw none of them. The file is generated now. A public member without a summary is still allowed (about 490 have none), but a comment the compiler
  reports as malformed fails the build: two were fixed (an unescaped `<=`, and a summary left over from a method that no longer exists).

### Removed

- **The old `CommandLineParser`-based command layer is removed from the CLI source tree.** `src/FilePrepper.CLI/Tools` (45 files: a handler and a parameters class per command) was excluded from the build with a note that it would go "during migration", which finished with the `System.CommandLine` commands; fixes made to it - the `NaN` threshold check among them - changed nothing anyone ran. The `Spectre.Console.Cli` package, which no code used, is no longer a dependency of the CLI tool.


## [0.13.1] - 2026-10-29

### Changed

- Depends on `Microsoft.Extensions.*` 10.0.14 (was 10.0.13) and, for the CLI, `System.CommandLine` 2.0.14.

## [0.13.0] - 2026-10-26

### Added

- `DataFrame.FromCsvAsync(path, encoding)` reads a CSV or TSV file straight into a frame, with the encoding and delimiter
  `DataPipeline.FromCsvAsync` detects — the frame it gives equals that pipeline's `ToDataFrame()`, without a row
  dictionary per row on the way.
- `ColumnStatistics.Of(column, values)`: a column's statistics from its values wherever they are held — what
  `DataPipeline.GetStatistics` computes (it now calls this), without making a pipeline of the table first.

### Changed

- Dependencies: Spectre.Console and Spectre.Console.Cli 0.57.2, System.CommandLine 2.0.13.
- **Breaking:** `DataFrame` holds its values by column, and `DataFrame.Rows` is
  `IReadOnlyList<IReadOnlyDictionary<string, string>>` — views over the columns, read in place. A frame was a
  dictionary per row and `Rows` copied all of them on every read: a 22 MB, million-row CSV held about 450 MB per copy,
  and a reader that took `Rows` once per column held a copy per column. `DataFrame.Where` takes an
  `IReadOnlyDictionary` predicate. A frame still owns its values — changing the rows it was made from does not change
  it — and a row still holds only the columns it was given. Code that changed `Rows` in place builds a new frame or a
  pipeline instead; `DataPipeline.FromData` takes a frame's `IReadOnlyDictionary` rows and works on copies of them.

### Fixed

- Numbers are read from and written into cells in the invariant culture (`NumberText`), whatever the machine's
  culture. On a comma-decimal machine (de-DE) the cells `1.5` and `2.5` were read as 15 and 25 — statistics, scaling,
  filters, fills and aggregations all computed on them — and a computed 0.5 was written back as `0,5`, which splits
  into two fields in a comma-separated file. A source guard keeps every number read and write on that path.

## [0.12.0] - 2026-10-23

### Added

- `explode` (command, `ExplodeTask`, `DataPipeline.Explode`): list columns — a list per cell as JSON text, the way
  a Parquet or JSON list is read — become one row per element. Several columns explode together, their lists
  paired by position, and a row whose lists differ in length is refused with the lengths. The other columns are
  repeated on each row; an empty cell or empty list keeps the row with the listed columns empty; an element that is
  itself a list stays JSON text.
- `split-list` (command, `SplitListTask`, `DataPipeline.SplitList`): a list column whose lists all have one length
  becomes one column per position, in place — `features` holding `[0.5,1]` becomes `features.0` and `features.1`,
  named by path as a Parquet struct's fields are. A list of another length is refused with its row; an empty cell
  leaves the columns empty. With `explode`, a file holding a group per row (a query and its documents' grades and
  feature vectors) becomes one row per document with one column per feature.

### Fixed

- Strings inside a Parquet list or map were written as arrays of one-letter strings (`["ab"]` came out as
  `[["a","b"]]`).
- A task that checks its columns before running (`unpivot`, `one-hot-encoding`, `fill-missing`,
  `create-lag-features`) read every input as comma-separated text for that check, so a TSV, JSON, Excel or
  Parquet input was refused for lacking columns it had. The check now reads the input by its format, and the file
  is read once.
- `merge` read every file after the first as comma-separated text, and checked the columns and rows of all of them
  the same way, so a JSON, TSV, Excel or Parquet input was misread or refused. Each input is now read by its format,
  once, for the checks and for the merge; the checks of what the files hold moved from `MergeOption` into
  `MergeTask`, and the unused `MergeOption.ColumnMappings` is gone.

### Removed

- `docs/TASKS.md`, a development-progress note last updated at 0.4.9.

## [0.11.1]

### Security

- The package now resolves `System.Security.Cryptography.Pkcs` and `System.Security.Cryptography.Xml`
  at 10.0.13, the first versions outside GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7, GHSA-7hqp-7c5m-4vq6
  and GHSA-r955-8q5j-3h83. 0.11.0 handed every consumer 10.0.10 through EPPlus. EPPlus 8.7.2 declares
  the fixed floors itself, so the direct `System.Security.Cryptography.Xml` reference that 0.7.x added
  as a stopgap is gone: the floor now comes from the dependency that needs it.

### Changed

- EPPlus 8.6.1 → 8.7.2; `Microsoft.Extensions.*` 10.0.10 → 10.0.13.

## [0.11.0]

### Added

- **SVMlight / libsvm input.** `label [qid:q] index:value … [# comment]` reads as a table: `label`,
  `qid` when the rows are grouped, and one `f<index>` column per feature index that occurs, in index
  order, with `0` where a line leaves a feature out. Without `qid:`, a group-size file beside the data
  (`<file>.query`, LightGBM's convention, or `<file>.group`, XGBoost's) numbers the groups; one that
  does not cover the rows exactly is refused. `DataFileFormat.SvmLight`,
  `DataPipeline.FromSvmLightAsync` and `SvmLightUtils.ReadSvmLightFileAsync`.
- The `.svm`, `.svmlight` and `.libsvm` extensions name the format. A file whose extension names no
  format is recognized by its lines (`rank.train`): before, it was read as CSV — one column, headed by
  its first data row.
- **A folder of data files is one table.** `DataPipeline.FromDirectoryAsync(directory, jsonRecordPath)`
  reads every data file directly inside a folder — the shape of exports that write a file per record
  or per day — each as it would be read alone, their rows in file-name order. Files of more than one
  format, or a file whose columns are not the first file's, are refused by name; files FilePrepper
  does not read (`.done` markers, notes) are left out. `DataFileFormats.FilesIn(directory)` lists the
  files and their order.

### Fixed

- `ConcatCsvAsync` orders files by name ordinally. It used a culture-aware comparison, which can
  ignore characters such as `-`, so `a_1.csv` could come before `a-2.csv` — and the rows with it.

## [0.10.0]

### Added

- **A JSON object is one row.** A document that is a single object — the shape of exports that write
  one file per record, such as a sensor reading per timestamp — reads as a one-row table: its fields
  are the columns, an object or array field is one column of JSON text, and `{}` is an empty table.
  An object that keeps rows of its own in an array of objects is still refused, since which array is
  the table is the caller's to say with a record path.
- `JsonShapeException` (a `FormatException`) is what a JSON document that is not a table throws. Its
  `RecordPaths` lists the record paths that would read it — empty when there are none — so a caller
  can offer them in its own terms instead of reading the message.

### Changed

- A JSON document that is not a table throws `JsonShapeException` rather than `InvalidDataException`.

## [0.9.0]

### Added

- **JSON record paths.** `DataPipeline.FromJsonAsync(path, recordPath)`, `FromFileAsync(path,
  jsonRecordPath)` and a task's `JsonRecordPath` read the rows of a nested array: `data.paragraphs.qas`
  walks `data[]`, each item's `paragraphs[]`, and those items' `qas[]`, and each question becomes a
  row. A row also carries the other fields of every item it was reached through, named by the array
  that item came from — `paragraphs.context` — so a question keeps its passage although the two are
  stored at different levels. The file's top-level fields are not carried; a field only some rows have
  is an empty cell in the others; an object or array field is one column of JSON text.

### Changed

- A JSON document that is not a table now names the record paths that would read it, however deep
  its rows are (`'data.paragraphs.qas.answers'`), not only the arrays at its top level.

## [0.8.0]

### Added

- **Parquet input.** Every command, and `DataPipeline.FromParquetAsync`, reads Apache Parquet
  files. A table has one level of columns, so nested data is flattened on the way in: a struct
  becomes one column per leaf, named by its dotted path (`labels.label`), and a list or map stays one
  column holding its value as JSON text. Values are written in the invariant culture; a null is an
  empty cell.
- `DataPipeline.FromFileAsync` — chooses the reader by extension (`.xls`/`.xlsx`, `.parquet`,
  `.json`, `.tsv`, CSV otherwise), so a caller that accepts "a data file" does not repeat that
  dispatch. `DataFileFormats` is where that choice is made, for commands, tasks and the pipeline
  alike.

### Fixed

- **JSON and TSV input to commands.** The commands accepted `.json` and `.tsv` files but every task
  read anything that was not Excel as comma-separated text, so a JSON array failed with a parser
  dump and a TSV file came back as one column per line. Tasks now read JSON as JSON and split TSV on
  tabs, and `DataPipeline.FromCsvAsync` splits a `.tsv` file on tabs too.

### Changed

- **A JSON document that is not a table says so.** A file whose rows sit under a property
  (`{"annotation": [...]}`) failed with the parser's own message about `List<Dictionary<…>>`. It now
  says a table is an array of objects and names the array properties the rows may be under.
- **XML is an output format only.** An `.xml` input used to be read as comma-separated text, so a
  conversion "succeeded" with the markup as its header. Reading one now fails with a
  `NotSupportedException` that names the formats FilePrepper reads.

## [0.7.4]

### Security

- **Lifted the transitive `System.Security.Cryptography.Xml` floor to 10.0.10.** EPPlus 8.6.1 (the latest stable) resolves it at 10.0.7, against which four High-severity advisories were published (GHSA-cvvh-rhrc-wg4q, GHSA-g8r8-53c2-pm3f, GHSA-23rf-6693-g89p, GHSA-8q5v-6pqq-x66h) — a new batch, distinct from the pair fixed by the 0.7.2 EPPlus upgrade. The package now carries a direct reference so the fixed floor ships in FilePrepper's own dependency graph and every consumer inherits it, instead of each consumer re-pinning downstream. To be dropped when EPPlus raises its own floor.

## [0.7.3]

### Fixed

- **`EncodingDetector` no longer misdetects large UTF-8 files as CP949** when a multibyte UTF-8 sequence straddles the 64KB detection-buffer boundary. `IsValidUtf8` previously treated a sequence truncated at the sample boundary as *invalid* (returning `false`), so the file fell through to the Korean-pattern check and could be classified as CP949 — corrupting Korean column names/labels on read. Truncation at the buffer boundary is now treated as *incomplete-but-valid* (the detector stops scanning), matching a correct UTF-8 validator. Detection of genuine CP949/EUC-KR and small UTF-8 files is unchanged. This makes `EncodingDetector` a reliable single authority for consumers converging their own CP949→UTF-8 duplication onto it.

## [0.7.2]

### Changed

- **Dependency modernization** — EPPlus 8.5.4 → 8.6.1, ExcelDataReader / ExcelDataReader.DataSet 3.8.0 → 3.9.0, `Microsoft.Extensions.*` 10.0.8 → 10.0.10, System.CommandLine 2.0.8 → 2.0.10. Verified `dotnet list package --vulnerable --include-transitive` is clean (EPPlus 8.6.1 carries no known advisories) and all 370 tests pass. `Spectre.Console` deliberately held at 0.55.2 to stay paired with `Spectre.Console.Cli` 0.55.0 (latest stable `.Cli`); bumping the core ahead of `.Cli` risks pre-1.0 API skew.

## [0.7.1]

### Security

- **Transitive vulnerability remediated (EPPlus 8.5.3 → 8.5.4)** — EPPlus 8.5.3 pulled `System.Security.Cryptography.Xml` 10.0.0, which carries known high-severity advisories (GHSA-37gx-xxp4-5rgx, GHSA-w3x6-4m5h-cxqf). EPPlus 8.5.4 raises its declared floor to the patched 10.0.7. This release publishes that already-in-main dependency bump so consumers resolve a non-vulnerable graph without needing a consumer-side pin. Verified via `dotnet list package --vulnerable --include-transitive` (no vulnerable packages) and by a downstream consumer (MLoop) building clean after removing its temporary pin.

### Changed

- Accumulated dependency bumps since 0.7.0 (all Dependabot, no public API change): System.CommandLine 2.0.7 → 2.0.8, Microsoft.Extensions group (5 packages), Microsoft.NET.Test.Sdk 18.4.0 → 18.5.1.

> **Note (changelog drift):** the `[Unreleased]` entries below predate 0.7.0 and were already shipped in 0.5.x–0.7.0 releases (no corresponding feature commits exist after the 0.7.0 version bump); they remain here pending a separate history-reconciliation pass and are **not** newly introduced by 0.7.1.

## [Unreleased]

### Added

- **Auto Encoding Detection** - Automatic file encoding detection for CP949/EUC-KR Korean files
  - `--encoding` option for all commands (auto, utf-8, cp949, euc-kr)
  - BOM detection, UTF-8 validation, and CP949 Korean pattern detection
  - Default `auto` mode detects encoding automatically
  - New `EncodingDetector` utility in FilePrepper.Utils

- **Skip Rows (Multi-Header CSV)** - Skip metadata rows before the actual CSV header
  - `--skip-rows` option for all commands (default: 0)
  - Handles files with title rows, notes, or multi-line headers above actual data

- **Remove Constants** - Auto-detect and remove constant/near-constant columns
  - `remove-constants` command with `--threshold` and `--report-only` options
  - `UniqueRatioThreshold` for fine-grained control (0.0 = exact constants only)
  - Report-only mode for analysis without data modification

- **Merge Glob Pattern** - Merge multiple files using glob patterns
  - `--input-pattern` / `-p` option for merge command (e.g., `data/*.csv`)
  - Alternative to listing files individually with `--input`

### Changed

- Renamed `FileFormatConvertOption.Encoding` to `OutputEncoding` to avoid conflict with base encoding option
- `--encoding` on `convert-format` command renamed to `--output-encoding`

## [0.4.9] - 2026-01-11

### Added

- 🔄 **Unpivot (Wide-to-Long Transformation)** - Transform columnar data into row format
  - `Unpivot()` method for complex multi-column group transformations
  - `UnpivotSimple()` helper for simple single-value column unpivoting
  - `UnpivotColumnGroup` class for defining column groupings with index values
  - Support for multiple value columns per group (e.g., Date + Quantity pairs)
  - `skipEmptyRows` option to exclude rows with all empty values
  - Validation for column group consistency and value column matching
  - ✅ 6 comprehensive tests (100% passing)

- 📁 **Filename Metadata Extraction** - Extract metadata from filenames during CSV concatenation
  - New `ConcatCsvAsync()` overload with `FilenameMetadataOptions` parameter
  - `FilenameMetadataOptions` class for configuring extraction behavior
  - `FilenameMetadataPreset` enum with 4 built-in patterns:
    - `DateOnly`: Extract dates from `data_2024-01-15.csv` format
    - `SensorDate`: Extract dates from `sensor-2021.09.06.csv` format
    - `Manufacturing`: Extract BatchId and Category from `batch_001_normal.csv` format
    - `Category`: Extract category labels (normal, outlier, train, test, valid)
  - Custom regex patterns via `CustomPatterns` dictionary
  - Configurable source column and date column names
  - ✅ 5 comprehensive tests (100% passing)

### Usage Examples

**Unpivot - Transform Shipment Data:**
```csharp
// Wide format: Order, 1차_Date, 1차_Qty, 2차_Date, 2차_Qty
var result = pipeline.Unpivot(
    baseColumns: new[] { "Order", "Product" },
    columnGroups: new[]
    {
        new UnpivotColumnGroup { Columns = new[] { "1차_Date", "1차_Qty" }, IndexValue = "1" },
        new UnpivotColumnGroup { Columns = new[] { "2차_Date", "2차_Qty" }, IndexValue = "2" }
    },
    indexColumn: "Shipment",
    valueColumns: new[] { "Date", "Qty" });
// Result: Order, Product, Shipment, Date, Qty (long format)
```

**Simple Unpivot - Quarterly Data:**
```csharp
var result = pipeline.UnpivotSimple(
    baseColumns: new[] { "Region" },
    unpivotColumns: new[] { "Q1", "Q2", "Q3", "Q4" },
    indexColumn: "Quarter",
    valueColumn: "Sales");
// Result: Region, Quarter, Sales
```

**Filename Metadata - Sensor Data with Dates:**
```csharp
var data = await DataPipeline.ConcatCsvAsync(
    "sensor-*.csv",
    "dataset/",
    hasHeader: true,
    new FilenameMetadataOptions
    {
        Preset = FilenameMetadataPreset.SensorDate
    });
// Result: Original columns + SourceFile + FileDate
```

**Custom Metadata Extraction:**
```csharp
var data = await DataPipeline.ConcatCsvAsync(
    "region-*.csv",
    directory,
    hasHeader: true,
    new FilenameMetadataOptions
    {
        CustomPatterns = new Dictionary<string, string>
        {
            ["Region"] = @"region-(\w+)_",
            ["Period"] = @"_(\d{4}-\d{2})"
        }
    });
// Result: Original columns + SourceFile + Region + Period
```

## [0.4.8] - 2026-01-10

### Changed

- 🔧 **System.CommandLine Migration** - Upgraded from 2.0.0-beta4.22272.1 to 2.0.0 stable
  - **Breaking API Changes Implemented:**
    - `SetHandler` → `SetAction` with `ParseResult` parameter
    - Handler signature: `context.ExitCode = await ...` → `return await ...`
    - `GetValueForOption()` → `GetValue()`
    - `AddCommand()` → `Add()` for subcommands
    - `AddGlobalOption()` → `Add()` + `Recursive = true`
    - Option constructor: old 2-param format → object initializer syntax
    - Option properties: `getDefaultValue` → `DefaultValueFactory`, `parseArgument` → `CustomParser`
    - `Symbol.Name` is now read-only (removed from object initializer)
    - Test methods: `command.InvokeAsync(args)` → `command.Parse(args).InvokeAsync()`
  - **Migration Results:**
    - All 28 command files successfully migrated
    - All 32 source files updated
    - Build: ✅ 0 errors
    - Tests: ✅ 344/344 passed (281 core + 63 CLI tests)
  - **Impact:** Internal CLI implementation only - no changes to user-facing commands or options

## [0.4.4] - 2025-11-11

### Added

- 📊 **GroupBy/Aggregate Operations (P0 - Critical)** - Time-series batch aggregation
  - `GroupBy(string keyColumn)` returns `GroupedDataPipeline` for aggregation
  - `Aggregate()` with 10 aggregation methods: Mean, Sum, Min, Max, Count, Std, Var, Median, First, Last
  - Hash-based grouping with Dictionary for O(1) lookup performance
  - Sample standard deviation (n-1 denominator) for statistical accuracy
  - Multiple aggregations per column with automatic suffix naming
  - Custom suffix format support for output column names
  - Handles edge cases: empty groups, null keys, non-numeric values
  - ✅ 19 comprehensive tests (100% passing)

- 🔗 **Join Operations (P1 - High)** - Combine multiple data sources
  - 4 join types: `Inner`, `Left`, `Right`, `Outer` (JoinType enum)
  - `Join()` method with hash join algorithm (O(1) lookup using Dictionary)
  - Duplicate key handling (creates Cartesian product for 1:N joins)
  - Column selection with `selectColumns` parameter
  - Column collision resolution with automatic `_right` suffix
  - Prefix support (`leftPrefix`, `rightPrefix`) for namespace control
  - Smart key preservation: Right/Outer joins preserve right key value when left row is null
  - ✅ 18 comprehensive tests (100% passing)

- 📈 **Statistical Functions (P2 - Enhancement)** - Data exploration and analysis
  - `GetStatistics(string column)` returns comprehensive `ColumnStatistics` record
    - Mean, Std (sample standard deviation), Min, Max
    - Median, Q1, Q3 (quartiles with linear interpolation)
    - IQR (Interquartile Range), Variance (sample variance)
    - Count (valid numeric values), NullCount (null/non-numeric)
  - `Normalize(string column, NormalizationMethod method, string? outputColumn)` with 3 methods
    - **ZScore**: (x - mean) / std → Mean=0, Std=1
    - **MinMax**: (x - min) / (max - min) → [0, 1] range
    - **Robust**: (x - median) / IQR → Robust to outliers
  - Extended `NormalizationMethod` enum with Robust method
  - Validation for edge cases (constant values, zero IQR)
  - ✅ 22 comprehensive tests (100% passing)

### Usage Examples

**GroupBy/Aggregate - Batch Sensor Data:**
```csharp
var aggregated = await DataPipeline
    .FromCsvAsync("sensor_data.csv")
    .GroupBy("batch_id")
    .Aggregate(new[]
    {
        ("temperature", AggregationMethod.Mean),
        ("temperature", AggregationMethod.Std),
        ("pressure", AggregationMethod.Min),
        ("pressure", AggregationMethod.Max)
    });
// Output: batch_id, temperature_mean, temperature_std, pressure_min, pressure_max
```

**Join Operations - Sensor + Quality Labels:**
```csharp
var joined = aggregatedSensorData.Join(
    qualityLabels,
    leftKey: "batch_id",
    rightKey: "batch_id",
    joinType: JoinType.Inner,
    selectColumns: new[] { "defect_rate", "quality_score" }
);
```

**Statistical Analysis:**
```csharp
var stats = data.GetStatistics("temperature");
Console.WriteLine($"Mean: {stats.Mean}, Std: {stats.Std}, IQR: {stats.IQR}");

var normalized = data
    .Normalize("temperature", NormalizationMethod.ZScore)
    .Normalize("pressure", NormalizationMethod.MinMax);
```

**Complete ML Pipeline:**
```csharp
var result = await DataPipeline
    .FromCsvAsync("raw_sensor_data.csv")
    .GroupBy("batch_id")
    .Aggregate(new[] {
        ("temp_zone1", AggregationMethod.Mean),
        ("temp_zone1", AggregationMethod.Std)
    })
    .Join(await DataPipeline.FromCsvAsync("quality.csv"),
          "batch_id", "batch_id", JoinType.Inner)
    .Normalize("temp_zone1_mean", NormalizationMethod.ZScore)
    .ToCsvAsync("ml_ready.csv");
```

### Technical Details

**GroupBy/Aggregate Architecture:**
- New `GroupedDataPipeline` class for fluent aggregation API
- Single-pass grouping algorithm with Dictionary<string, List<row>>
- Extended `AggregationMethod` enum (Var, Median, First, Last added)
- Comprehensive error messages with available column suggestions

**Join Operations Architecture:**
- New `JoinType` enum (Inner, Left, Right, Outer)
- Hash join implementation using Dictionary<key, List<rows>>
- Duplicate key handling with Cartesian product generation
- Column collision detection and automatic resolution
- Optimized CreateJoinedRow() helper for row construction

**Statistical Functions Architecture:**
- New `ColumnStatistics` record with comprehensive metrics
- Percentile calculation using linear interpolation
- Robust error handling for constant values and edge cases
- Extended `NormalizationMethod` enum (ZScore, MinMax, Robust)

### Changed

- 📚 **API Documentation Updated** - docs/API-Reference.md
  - Version updated to v0.4.4
  - Added GroupedDataPipeline class reference
  - Added ColumnStatistics record reference
  - Added comprehensive usage examples for new features
  - Updated enum documentation (JoinType, AggregationMethod)

### Test Coverage

- ✅ **59 New Tests Added** (All Passing)
  - GroupByAggregateTests: 19 tests
  - JoinOperationsTests: 18 tests
  - StatisticalFunctionsTests: 22 tests
- ✅ **Total: 276 tests** (100% passing)
- ✅ **Performance validated** with 10K row datasets

### Impact

- **Unblocks**: Dataset 012 preprocessing (sensor aggregation + quality label join)
- **Reduces Code**: 80+ lines → 10 lines (87% reduction for Dataset 012 scenario)
- **Enables**: Advanced analytics workflows with fluent API pattern
- **Performance**: Hash-based algorithms ensure O(1) or O(n) efficiency

### Bug Fixes

- 🐛 **Join Key Preservation** - Fixed Right/Outer join key value handling
  - Issue: Right-only rows had empty key column instead of right key value
  - Fix: Smart key preservation logic in CreateJoinedRow() when leftRow is null
  - Impact: Right and Outer joins now correctly preserve join key values

## [0.4.3] - 2025-11-10

### Added
- 🚀 **Multi-File CSV Concatenation** - `ConcatCsvAsync()` for Dataset Support
  - Concatenate multiple CSV files matching a pattern (e.g., `kemp-*.csv`)
  - Automatic header validation with clear error messages
  - Alphabetical file ordering for predictable results
  - Optional source tracking column to identify file origin
  - Memory-efficient streaming processing for 100+ files
  - Enables processing of split datasets (e.g., Dataset 010 with 33 files)

- 🌏 **Korean Time Format Parsing** - `ParseKoreanTime()` for Localization
  - Parse Korean AM/PM time format ("오전 9:01:18", "오후 2:15:30")
  - Automatic 12/24-hour conversion with edge case handling
  - Configurable base date for time-only data
  - Seamless integration with `ExtractDateFeatures()`
  - Supports Korean manufacturing dataset preprocessing

### Usage Examples

**Multi-File Concatenation:**
```csharp
// Concatenate 33 CSV files into single pipeline
var data = await DataPipeline.ConcatCsvAsync(
    pattern: "kemp-*.csv",
    directory: "dataset/",
    hasHeader: true,
    addSourceColumn: true  // Track source file
);

Console.WriteLine($"Loaded {data.RowCount} rows from multiple files");
```

**Korean Time Parsing:**
```csharp
var pipeline = await DataPipeline.FromCsvAsync("data.csv")
    .ParseKoreanTime("Time", "ParsedTime")
    .ExtractDateFeatures("ParsedTime", DateFeatures.Hour | DateFeatures.Minute)
    .ToDataFrame();

// "오전 9:01:18" → Hour: 9, Minute: 1
// "오후 2:15:30" → Hour: 14, Minute: 15
```

**Combined Workflow (Dataset 010 Scenario):**
```csharp
var result = await DataPipeline.ConcatCsvAsync("kemp-*.csv", datasetDir)
    .ParseKoreanTime("Time", "ParsedTime")
    .ExtractDateFeatures("ParsedTime", DateFeatures.Hour | DateFeatures.Minute)
    .Select(new[] { "ParsedTime_Hour", "Temp", "Press", "Vib" })
    .ToCsvAsync("processed_data.csv");
```

### Technical Details

**ConcatCsvAsync Features:**
- Streaming file processing (no full dataset in memory)
- Header schema validation across all files
- Graceful handling of empty file matches
- Informative exceptions with filename context
- Compatible with all Pipeline transformations

**ParseKoreanTime Features:**
- Edge case handling: 오전 12:00:00 (midnight), 오후 12:00:00 (noon)
- Graceful error handling for invalid formats
- Configurable base date for time-only columns
- Returns ISO 8601 format ("yyyy-MM-dd HH:mm:ss")

### Test Coverage
- ✅ 14 new comprehensive tests (100% passing)
  - 5 ConcatCsvAsync tests (basic, source tracking, validation, ordering, empty)
  - 6 ParseKoreanTime tests (AM, PM, edge cases, invalid, integration)
  - 1 Dataset010 end-to-end scenario test
  - Total test count: 212 tests

### Impact
- **Unblocks**: Dataset 010 (33 files), Dataset 012 (6 files), Dataset 013 (5 files)
- **Enables**: Korean manufacturing dataset support
- **Use Cases**: Multi-file ML datasets, localized time data, split CSV processing

## [0.4.1] - 2025-01-09

### Added
- ✨ **Multi-Format Support for Pipeline API** - Excel, JSON, and XML
  - `FromExcelAsync()` - Read Excel files (.xls, .xlsx) with sheet selection
  - `FromJsonAsync()` - Read JSON array of objects
  - `FromXmlAsync()` - Read XML with customizable row element
  - `ToExcelAsync()` - Write to Excel with custom sheet names
  - `ToJsonAsync()` - Write to JSON with indentation control
  - `ToXmlAsync()` - Write to XML with customizable root and row elements
  - Seamless format conversion (e.g., Excel → JSON, CSV → XML)
  - All Pipeline API transformations work across all formats

- 📊 **Enhanced Documentation**
  - Multi-format Pipeline API examples in README.md
  - Complete API reference with format methods
  - Cross-format transformation examples
  - Format conversion best practices

- ✅ **Comprehensive Test Coverage** - 198 total tests (100% passing)
  - 9 new multi-format integration tests (MultiFormatPipelineTests)
  - Excel read/write with EPPlus 8.2.1
  - JSON serialization/deserialization
  - XML parsing and generation
  - Cross-format transformation validation
  - Custom sheet names and XML element names

### Changed
- 🔧 **EPPlus License Configuration** - Updated for version 8+
  - NonCommercial license setup using `SetNonCommercialPersonal()`
  - Proper EPPlus 8.2.1 API usage
  - No compilation warnings for license configuration

### Technical Details

**New Dependencies:**
- EPPlus 8.2.1 (already present, now fully utilized)
- System.Text.Json (built-in .NET)
- System.Xml.Linq (built-in .NET)

**Pipeline API Enhancements:**
- 6 new factory methods (FromExcelAsync, FromJsonAsync, FromXmlAsync)
- 3 new output methods (ToExcelAsync, ToJsonAsync, ToXmlAsync)
- ExcelUtils.WriteExcelFileAsync() for Excel file creation
- Full bidirectional format support (read any format, write to any format)

**Performance:**
- Maintains 67-90% file I/O reduction efficiency
- In-memory transformations across all formats
- Minimal overhead for format conversion

### Known Issues

None at this time.

---

## [0.4.0] - 2025-01-04

### Added
- ✨ **System.CommandLine Integration** - Microsoft's official command-line framework
  - Robust argument parsing and validation
  - Comprehensive help system with detailed command descriptions
  - Consistent command structure across all 20 commands

- 🎨 **Spectre.Console Rich UI** - Beautiful terminal experience
  - Color-coded output for success, errors, and warnings
  - Progress indicators with spinners for long-running operations
  - Formatted validation tables showing parameter status
  - Summary panels with operation details

- 📝 **Enhanced CLI Commands** - All 20 commands with improved syntax
  - `filter-rows` - Filter with multiple conditions and operators
  - `merge` - Vertical and horizontal merge with join types
  - `fill-missing` - Multiple fill strategies (Mean, Median, Mode, etc.)
  - `create-lag-features` - Time series lag feature engineering
  - `stats` - Comprehensive statistics (Mean, Median, StdDev, Quartiles, etc.)
  - `aggregate` - Group by and aggregate operations
  - `normalize` / `scale` - Data normalization and scaling
  - `one-hot-encoding` - Categorical variable encoding
  - `convert-type` - Type conversion with format support
  - `extract-date` - Date component extraction
  - `drop-duplicates` - Duplicate row removal
  - `data-sampling` - Random, systematic, and stratified sampling
  - `convert-format` - Format conversion (CSV, JSON, XML, Excel)
  - `add-columns` / `remove-columns` / `rename-columns` / `reorder-columns` - Column operations
  - `column-interaction` - Mathematical operations between columns
  - `replace` - Value replacement in columns

- ✅ **Integration Test Suite** - Comprehensive test coverage
  - CommandTestBase with test helpers and utilities
  - FilterRowsCommandTests (13 tests)
  - MergeCommandTests (14 tests)
  - FillMissingValuesCommandTests (14 tests)
  - CreateLagFeaturesCommandTests (13 tests)
  - BasicStatisticsCommandTests (15 tests)
  - Total: 69 integration tests

- 📚 **Complete Documentation Update** - Updated CLI-Guide.md
  - System.CommandLine syntax for all commands
  - Detailed examples with real-world use cases
  - Advanced usage patterns and pipeline workflows
  - Comprehensive troubleshooting section
  - Tips and best practices

### Changed
- 🔄 **Complete CLI Architecture Rewrite**
  - Migrated from CommandLineParser to System.CommandLine
  - BaseCommand class with shared functionality
  - Improved error handling and user feedback
  - Better validation with detailed error messages

- 📊 **Enhanced User Experience**
  - Rich terminal output with colors and formatting
  - Progress indicators for all operations
  - Validation tables showing parameter status
  - Success/error messages with icons
  - Verbose mode for detailed operation logging

- 🛠️ **Improved Command Options**
  - Consistent flag naming across all commands
  - Short aliases for common options (-i, -o, -c, -v)
  - Better default values and optional parameters
  - Clear required vs optional distinction

### Deprecated
- ⚠️ **CommandLineParser-based CLI** - Legacy Tools/ directory
  - Old command implementations excluded from build
  - CommandLineParser package dependency removed
  - Legacy ICommandHandler and ICommandParameters interfaces removed
  - Users should migrate to new System.CommandLine syntax (see Migration Guide below)

### Migration Guide

#### Command Syntax Changes

**Old (CommandLineParser):**
```bash
fileprepper filter-rows input.csv -c "Age:>:30"
```

**New (System.CommandLine):**
```bash
fileprepper filter-rows -i input.csv -o output.csv -c "Age:GreaterThan:30" --verbose
```

#### Key Differences

1. **Required Flags**: Input (`-i`) and output (`-o`) now use explicit flags
2. **Operator Names**: Use full names (GreaterThan, LessThan) instead of symbols (>, <)
3. **Verbose Mode**: New `--verbose` or `-v` flag for detailed output
4. **Better Help**: All commands have comprehensive `--help` documentation

#### Breaking Changes

- ❌ Positional arguments no longer supported (must use `-i` and `-o` flags)
- ❌ Operator symbols replaced with named operators (Equals, GreaterThan, Contains, etc.)
- ❌ Some command aliases changed for consistency
- ✅ All functionality preserved with improved syntax

#### Migration Examples

```bash
# OLD: fileprepper merge file1.csv file2.csv -o merged.csv
# NEW:
fileprepper merge -i file1.csv file2.csv -o merged.csv --type Vertical

# OLD: fileprepper fill-missing input.csv -c Age -m mean
# NEW:
fileprepper fill-missing -i input.csv -o output.csv --methods "Age:Mean"

# OLD: fileprepper stats input.csv -c Score
# NEW:
fileprepper stats -i input.csv -o output.csv -c "Score" --stats "Mean,Median,StdDev"
```

### Technical Details

**Dependencies Updated:**
- Added: `System.CommandLine` v2.0.0-beta4.22272.1
- Added: `Spectre.Console` v0.49.2
- Added: `Spectre.Console.Cli` v0.49.2
- Removed: `CommandLineParser`

**Project Structure:**
- New `Commands/` directory with all command implementations
- BaseCommand class for shared functionality
- CommonOptions static class for consistent options
- ExitCodes constants for standardized error handling

**Testing Infrastructure:**
- xUnit test framework
- FluentAssertions for readable test assertions
- CommandTestBase for test utilities
- Integration tests for core commands

### Known Issues

None at this time.

### Security

- No security vulnerabilities identified
- All dependencies up to date with latest stable versions
- Input validation improved with System.CommandLine

---

## [0.3.1] - 2024-12-XX

### Added
- Excel file format support (.xlsx, .xls)
- create-lag-features command for time series analysis
- Enhanced error handling and logging

### Changed
- Improved performance for large file processing
- Better memory management for Excel operations

### Fixed
- CSV parsing issues with special characters
- Memory leaks in large file operations

---

## [0.3.0] - 2024-11-XX

### Added
- Initial CLI implementation
- Core data processing commands (15 commands)
- CSV, TSV, JSON, XML format support
- Basic statistics and data transformation operations

### Changed
- Refactored core library for better modularity
- Improved logging throughout application

---

## [0.2.x] - 2024-10-XX

### Added
- Core library functionality
- Task-based processing architecture
- Dependency injection support
- Logging infrastructure

---

## [Unreleased]

### Planned Features
- Interactive mode for step-by-step operations
- Configuration file support (.fileprep.json)
- Batch processing with job definitions
- Plugin system for custom transformations
- Performance optimizations for very large files (>10GB)
- Cloud storage integration (S3, Azure Blob)

---

## Release Notes

For detailed release notes and upgrade guides, see:
- [v0.4.0 Release Notes](docs/RELEASE_NOTES_v0.4.0.md)

## Links

- [GitHub Repository](https://github.com/iyulab/FilePrepper)
- [NuGet Package](https://www.nuget.org/packages/fileprepper-cli/)
- [Documentation](https://github.com/iyulab/FilePrepper/tree/main/docs)
- [Issue Tracker](https://github.com/iyulab/FilePrepper/issues)
