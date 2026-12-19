using CsvHelper;

namespace FilePrepper.Tasks.Merge;

public class MergeTask : BaseTask<MergeOption>
{
    private HashSet<string> _allHeaders = [];
    private List<(List<Dictionary<string, string>> records, List<string> headers)> _allFilesData = new();

    public MergeTask(ILogger<MergeTask> logger) : base(logger)
    {
    }


    protected override async Task<List<Dictionary<string, string>>> PreProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        // 첫 번째 파일 데이터를 저장
        _allFilesData.Add((records, _originalHeaders));

        // 나머지 파일들을 읽어서 저장
        for (int i = 1; i < Options.InputPaths.Count; i++)
        {
            var (otherRecords, headers) = await ReadInputAsync(Options.InputPaths[i]);
            _allFilesData.Add((otherRecords, headers));
        }

        return records; // 원본 records 반환
    }

    protected override async Task<List<Dictionary<string, string>>> ProcessRecordsAsync(
        List<Dictionary<string, string>> records)
    {
        try
        {
            List<Dictionary<string, string>> allRecords;

            if (Options.MergeType == MergeType.Vertical)
            {
                allRecords = await MergeVerticalAsync();
            }
            else
            {
                allRecords = await MergeHorizontalAsync();
            }

            if (allRecords == null || !allRecords.Any())
            {
                throw new ValidationException("No records were produced during merge operation.", ValidationExceptionErrorCode.General);
            }

            return allRecords;
        }
        catch (Exception ex) when (ex is not ValidationException)
        {
            throw new ValidationException(ex.Message, ValidationExceptionErrorCode.General);
        }
    }

    private Task<List<Dictionary<string, string>>> MergeVerticalAsync()
    {
        var allRecords = new List<Dictionary<string, string>>();
        _allHeaders = new HashSet<string>();
        int? expectedColumnCount = null;

        foreach (var (records, headers) in _allFilesData)
        {
            // 세로 병합 시에는 모든 파일의 열 개수가 동일해야 함
            if (expectedColumnCount == null)
            {
                expectedColumnCount = headers.Count;
                _logger.LogDebug("Set expected column count to {Count}", expectedColumnCount);
            }
            else if (headers.Count != expectedColumnCount)
            {
                throw new ValidationException(
                    $"Column count mismatch. Expected: {expectedColumnCount}, Actual: {headers.Count}",
                    ValidationExceptionErrorCode.General);
            }

            headers.ForEach(h => _allHeaders.Add(h));
            _logger.LogDebug("Current headers: {Headers}", string.Join(", ", _allHeaders));

            allRecords.AddRange(records);
            _logger.LogDebug("Total records after merge: {Count}", allRecords.Count);
        }

        _logger.LogInformation("Vertical merge completed. Total records: {Count}", allRecords.Count);
        return Task.FromResult(allRecords);
    }

    private Task<List<Dictionary<string, string>>> MergeHorizontalAsync()
    {
        // 첫 번째 파일의 데이터 가져오기
        var (records, headers) = _allFilesData[0];
        var mergedRecords = records;
        _allHeaders = new HashSet<string>(headers);

        // Join Key가 없는 경우는 단순히 열 추가 (행 개수가 같아야 함)
        for (int i = 1; i < _allFilesData.Count; i++)
        {
            var (rightRecords, rightHeaders) = _allFilesData[i];

            // 행 개수가 같은지 검증
            if (rightRecords.Count != mergedRecords.Count)
            {
                throw new ValidationException(
                    $"Row count mismatch in file {i + 1}. " +
                    $"Expected: {mergedRecords.Count}, Actual: {rightRecords.Count}",
                    ValidationExceptionErrorCode.General);
            }

            // 중복 컬럼 이름 처리
            var headerMapping = new Dictionary<string, string>();
            foreach (var header in rightHeaders)
            {
                var finalHeader = _allHeaders.Contains(header) ? GetUniqueHeader(header) : header;
                headerMapping[header] = finalHeader;
                _allHeaders.Add(finalHeader);
            }

            // 데이터 병합
            for (int j = 0; j < mergedRecords.Count; j++)
            {
                foreach (var kvp in headerMapping)
                {
                    var originalHeader = kvp.Key;
                    var newHeader = kvp.Value;
                    mergedRecords[j][newHeader] = rightRecords[j][originalHeader];
                }
            }
        }

        return Task.FromResult(mergedRecords);
    }

    // MergeTask는 필수 컬럼 검증이 필요 없으므로 빈 배열 반환
    protected override IEnumerable<string> GetRequiredColumns() => Array.Empty<string>();

    private IReadOnlyList<JoinMapping> JoinKeys => Options.MergeType != MergeType.Horizontal
        ? []
        : Options.JoinMappings?.Count > 0
            ? Options.JoinMappings
            : Options.JoinKeyColumns?.Select(column => new JoinMapping { LeftColumn = column, RightColumn = column }).ToList() ?? [];

    /// <summary>
    /// A join by key reads the first file row by row and writes each joined row at once; what is held is the other files, which
    /// are looked up by key. So the large table goes first.
    /// </summary>
    protected override async Task<bool> TryWriteRowsAsReadAsync(TaskContext context)
    {
        var keys = JoinKeys;
        if (keys.Count == 0)
            return false;

        var (headers, rows) = await OpenTableAsync(Options.InputPaths[0]);
        foreach (var path in Options.InputPaths.Skip(1))
        {
            var (rightHeaders, rightRows) = await OpenTableAsync(path);
            var plan = JoinPlan.Of(headers, rightHeaders, keys);
            rows = Join(rows, rightRows, plan);
            headers = plan.Headers;
        }

        using var joined = rows.GetEnumerator();
        if (!joined.MoveNext())
            throw new ValidationException("No records were produced during merge operation.", ValidationExceptionErrorCode.General);

        await WriteRowsAsync(context.OutputPath!, headers, FromTheFirst(joined));
        return true;
    }

    private static IEnumerable<string[]> FromTheFirst(IEnumerator<string[]> rows)
    {
        do
        {
            yield return rows.Current;
        }
        while (rows.MoveNext());
    }

    /// <summary>The rows of the left table in their order, each with its matches, then the right rows that matched none.</summary>
    private IEnumerable<string[]> Join(IEnumerable<string[]> left, IEnumerable<string[]> right, JoinPlan plan)
    {
        var matches = right.ToLookup(plan.RightKeyOf, StringComparer.Ordinal);
        var keepsLeft = Options.JoinType is JoinType.Left or JoinType.Full;
        var keepsRight = Options.JoinType is JoinType.Right or JoinType.Full;
        var matched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in left)
        {
            var key = plan.LeftKeyOf(row);
            if (matches.Contains(key))
            {
                if (keepsRight)
                    matched.Add(key);
                foreach (var match in matches[key])
                    yield return plan.RowOf(row, match);
            }
            else if (keepsLeft)
            {
                yield return plan.RowOf(row, null);
            }
        }

        if (!keepsRight)
            yield break;

        foreach (var group in matches.Where(group => !matched.Contains(group.Key)))
        {
            foreach (var row in group)
                yield return plan.RowOf(null, row);
        }
    }

    private string GetUniqueHeader(string baseHeader)
    {
        int suffix = 2;
        string newHeader = $"{baseHeader}_{suffix}";
        while (_allHeaders.Contains(newHeader))
        {
            suffix++;
            newHeader = $"{baseHeader}_{suffix}";
        }
        return newHeader;
    }

    /// <summary>
    /// What the files hold, each read by its format: a vertical merge needs the same columns
    /// everywhere, a simple horizontal merge (no keys) the same number of rows, and a join by name
    /// its key columns in the files it joins.
    /// </summary>
    protected override string[] ValidateTaskSpecific(TaskContext context)
    {
        var errors = new List<string>();

        if (Options.MergeType == MergeType.Horizontal && Options.JoinKeyColumns?.Count > 0)
        {
            foreach (var keyCol in Options.JoinKeyColumns)
            {
                if (!keyCol.IsValid)
                    errors.Add("Invalid join key column configuration");
            }
        }

        if (JoinKeys.Count > 0)
        {
            errors.AddRange(MissingJoinColumns());
            return [.. errors.Distinct()];
        }

        var files = Options.InputPaths
            .Select(path => (Path: path, Read: ReadInputAsync(path).GetAwaiter().GetResult()))
            .ToList();
        var (primaryPath, (primaryRecords, primaryHeaders)) = files[0];

        foreach (var (path, headers) in files.Select(f => (f.Path, f.Read.headers)))
        {
            var duplicates = headers.GroupBy(h => h).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (duplicates.Count > 0)
                errors.Add($"Duplicate headers found in {(path == primaryPath ? "primary file" : $"file {Path.GetFileName(path)}")}: {string.Join(", ", duplicates)}");
        }
        if (errors.Count > 0)
            return [.. errors];

        foreach (var (path, (records, headers)) in files.Skip(1))
        {
            var name = Path.GetFileName(path);
            if (Options.MergeType == MergeType.Vertical)
            {
                if (headers.Count != primaryHeaders.Count)
                {
                    errors.Add($"Column count mismatch for vertical merge. Primary file has {primaryHeaders.Count} columns, but {name} has {headers.Count} columns.");
                    continue;
                }
                if (Options.HasHeader)
                {
                    var missing = primaryHeaders.Except(headers).ToList();
                    var extra = headers.Except(primaryHeaders).ToList();
                    if (missing.Count > 0 || extra.Count > 0)
                        errors.Add($"Headers mismatch in file {name}. Missing headers: {string.Join(", ", missing)}. Extra headers: {string.Join(", ", extra)}");
                }
            }
            else if (records.Count != primaryRecords.Count)
            {
                errors.Add($"Row count mismatch for horizontal merge. Primary file has {primaryRecords.Count} rows, but {name} has {records.Count} rows.");
            }
        }

        return [.. errors.Distinct()];
    }

    private IEnumerable<string> MissingJoinColumns()
    {
        var primaryHeaders = OpenTableAsync(Options.InputPaths[0]).GetAwaiter().GetResult().Headers;
        foreach (var path in Options.InputPaths.Skip(1))
        {
            var name = Path.GetFileName(path);
            var headers = OpenTableAsync(path).GetAwaiter().GetResult().Headers;
            foreach (var mapping in Options.JoinMappings ?? [])
            {
                if (mapping.LeftColumn.Name != null && !primaryHeaders.Contains(mapping.LeftColumn.Name))
                    yield return $"Left join column '{mapping.LeftColumn.Name}' not found in primary file";
                if (mapping.RightColumn.Name != null && !headers.Contains(mapping.RightColumn.Name))
                    yield return $"Right join column '{mapping.RightColumn.Name}' not found in file {name}";
            }

            foreach (var key in (Options.JoinKeyColumns ?? []).Where(key => key.Name != null))
            {
                if (!primaryHeaders.Contains(key.Name!))
                    yield return $"Join key column '{key.Name}' not found in primary file";
                if (!headers.Contains(key.Name!))
                    yield return $"Join key column '{key.Name}' not found in file {name}";
            }
        }
    }
}
