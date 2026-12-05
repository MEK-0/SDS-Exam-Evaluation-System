// Sayfaya sığmayacak genişlikteki tabloları sabit sütunları yineleyerek parçalara böler.
using SDS.Application.Reports;

namespace SDS.Infrastructure.Reports;

internal static class ReportTableSplitter
{
    private const int MaximumColumns = 28;

    public static IReadOnlyList<ReportTable> Split(ReportTable table)
    {
        if (table.Columns.Count <= MaximumColumns) return [table];
        var repeated = table.RepeatedColumns;
        var size = MaximumColumns - repeated;
        var parts = new List<ReportTable>();
        for (var start = repeated; start < table.Columns.Count; start += size)
        {
            var indexes = Enumerable.Range(0, repeated)
                .Concat(Enumerable.Range(start, Math.Min(size, table.Columns.Count - start)))
                .ToList();
            parts.Add(table with
            {
                Columns = indexes.Select(index => table.Columns[index]).ToList(),
                Rows = table.Rows.Select(row => (IReadOnlyList<ReportCell>)indexes.Select(index => row[index]).ToList()).ToList()
            });
        }
        return parts;
    }
}
