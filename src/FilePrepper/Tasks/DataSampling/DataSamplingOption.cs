namespace FilePrepper.Tasks.DataSampling;

public enum SamplingMethod
{
    Random,         // 임의 샘플링
    Systematic,     // 체계적 샘플링 (n번째 항목마다)
    Stratified     // 층화 샘플링 (특정 컬럼 기준)
}

public class DataSamplingOption : SingleInputOption
{
    public SamplingMethod Method { get; set; } = SamplingMethod.Random;
    /// <summary>Below 1, the share of the rows to take; from 1 on, their number. Not used by <see cref="SamplingMethod.Systematic"/>.</summary>
    public double SampleSize { get; set; }
    public int? Seed { get; set; }
    public string? StratifyColumn { get; set; }
    public int? SystematicInterval { get; set; }

    public bool IsSizeRatio => SampleSize > 0 && SampleSize < 1;

    protected override string[] ValidateInternal()
    {
        var errors = new List<string>();

        // Every n-th row is as many as there are.
        if (Method != SamplingMethod.Systematic)
        {
            if (!(SampleSize > 0))
            {
                errors.Add("Sample size must be greater than 0");
            }
            else if (SampleSize >= 1 && (SampleSize != Math.Floor(SampleSize) || SampleSize > int.MaxValue))
            {
                errors.Add($"Sample size must be a share of the rows below 1 or a whole number of them, not {Utils.NumberText.Format(SampleSize)}");
            }
        }

        if (Method == SamplingMethod.Stratified && string.IsNullOrWhiteSpace(StratifyColumn))
        {
            errors.Add("Stratify column must be specified for stratified sampling");
        }

        if (Method == SamplingMethod.Systematic)
        {
            if (!SystematicInterval.HasValue || SystematicInterval.Value <= 0)
            {
                errors.Add("Systematic interval must be greater than 0");
            }
        }

        return [.. errors];
    }
}