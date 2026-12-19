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

        protected override bool TakesColumnPatterns => true;

        protected override bool WorksRowByRow => true;

        protected override RowWork PlanRows(IReadOnlyList<string> headers, IEnumerable<Dictionary<string, string>> rows)
        {
            // Names in the order that are not columns are ignored (one order can serve files that differ), but a
            // mistyped name leaves its column where it was: say so.
            WarnOfNamesNotInTheInput(Options.Order, "ignored");

            // The columns named, in the order given, then the others as they stood.
            var order = ColumnsNamed(Options.Order).Union(headers).ToList();
            return new RowWork(order, record =>
                order.ToDictionary(column => column, column => record.GetValueOrDefault(column, string.Empty)));
        }
    }
}
