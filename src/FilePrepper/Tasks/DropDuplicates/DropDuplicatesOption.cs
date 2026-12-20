namespace FilePrepper.Tasks.DropDuplicates;

public class DropDuplicatesOption : SingleInputOption
{
    /// <summary>
    /// 첫 번째 발견된 중복 데이터를 유지할지 여부
    /// false인 경우 마지막 발견된 중복 데이터를 유지
    /// </summary>
    public bool KeepFirst { get; set; } = true;

    /// <summary>
    /// Refuses a run that names no <see cref="TargetColumns"/>, which would compare whole rows.
    /// </summary>
    public bool SubsetColumnsOnly { get; set; } = false;

    /// <summary>The columns to compare rows by; every column when none is named.</summary>
    public string[] TargetColumns { get; set; } = Array.Empty<string>();

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        if (SubsetColumnsOnly && (TargetColumns == null || TargetColumns.Length == 0))
        {
            errors.Add("Target columns must be specified when using subset columns");
        }

        return [.. errors];
    }
}