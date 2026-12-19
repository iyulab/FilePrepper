using Microsoft.Extensions.Logging;
using CsvHelper;

namespace FilePrepper.Tasks.ReorderColumns
{
    public class ReorderColumnsTask : BaseTask<ReorderColumnsOption>
    {
        public ReorderColumnsTask(ILogger<ReorderColumnsTask> logger) : base(logger)
        {
        }

        /// <summary>The named columns must exist unless <c>IgnoreMissingColumns</c> is set.</summary>
        protected override IEnumerable<string> GetRequiredColumns() => Options.IgnoreMissingColumns ? [] : Options.Order;

        protected override Task<List<Dictionary<string, string>>> ProcessRecordsAsync(
            List<Dictionary<string, string>> records)
        {
            _logger.LogInformation("Reordering columns as specified");

            var desiredOrder = Options.Order;

            // Names in the order that are not columns are ignored (one order can serve files that differ), but a
            // mistyped name leaves its column where it was: say so.
            WarnOfNamesNotInTheInput(desiredOrder, "ignored");
            var newHeaderOrder = new List<string>();

            // 재정렬된 헤더 순서 생성
            foreach (var col in desiredOrder)
            {
                if (_originalHeaders.Contains(col))
                {
                    newHeaderOrder.Add(col);
                }
            }

            // 지정되지 않은 나머지 컬럼들 추가
            foreach (var col in _originalHeaders)
            {
                if (!newHeaderOrder.Contains(col))
                {
                    newHeaderOrder.Add(col);
                }
            }

            _originalHeaders = newHeaderOrder;

            return Task.FromResult(records);
        }

        protected override async Task WriteOutputAsync(
            string outputPath,
            IEnumerable<string> headers,
            IEnumerable<Dictionary<string, string>> records)
        {
            string[] finalHeaders = [.. _originalHeaders];

            await using var writer = new StreamWriter(outputPath);
            await using var csv = CsvWriter.Create(writer, CsvUtils.WriterOptions());

            foreach (var header in finalHeaders)
            {
                csv.WriteField(header);
            }
            csv.EndRecord();

            foreach (var record in records)
            {
                foreach (var header in finalHeaders)
                {
                    csv.WriteField(record.GetValueOrDefault(header, string.Empty));
                }
                csv.EndRecord();
            }
        }
    }
}
