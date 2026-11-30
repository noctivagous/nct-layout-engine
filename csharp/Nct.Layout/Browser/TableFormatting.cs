using Nct.Layout;

namespace Nct.Layout.Browser;

/// <summary>A measured cell; row and column indices are zero-based.</summary>
public sealed record TableCell(string Id, int Row, int Column, IntrinsicWidths Widths, double Height, int RowSpan = 1, int ColumnSpan = 1);
public sealed record TableLayout(IReadOnlyDictionary<string, Rect> Cells, IReadOnlyList<double> ColumnWidths, IReadOnlyList<double> RowHeights, IntrinsicWidths IntrinsicWidth, Rect Bounds, Scaffold Guidelines);

/// <summary>A measured, separated-border table grid with auto-sized columns.</summary>
public static class TableFormatting
{
    public static TableLayout Layout(Point origin, int rows, int columns, IReadOnlyList<TableCell> cells, double availableWidth, double columnGap = 0, double rowGap = 0)
    {
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y) || rows < 1 || columns < 1 || !double.IsFinite(availableWidth) || availableWidth < 0 || !double.IsFinite(columnGap) || columnGap < 0 || !double.IsFinite(rowGap) || rowGap < 0)
            throw new ArgumentException("Invalid table dimensions or spacing.");
        var occupied = new HashSet<(int, int)>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        var min = new double[columns]; var max = new double[columns]; var heights = new double[rows];
        foreach (var cell in cells)
        {
            if (string.IsNullOrWhiteSpace(cell.Id) || !ids.Add(cell.Id) || cell.Row < 0 || cell.Column < 0 || cell.RowSpan < 1 || cell.ColumnSpan < 1 || cell.RowSpan > rows - cell.Row || cell.ColumnSpan > columns - cell.Column || !double.IsFinite(cell.Height) || cell.Height < 0)
                throw new ArgumentException($"Invalid table cell: {cell.Id}");
            for (int row = cell.Row; row < cell.Row + cell.RowSpan; row++)
                for (int col = cell.Column; col < cell.Column + cell.ColumnSpan; col++)
                    if (!occupied.Add((row, col))) throw new ArgumentException($"Overlapping table cell: {cell.Id}");
        }
        // Resolve shorter spans first so spanning requirements build on single-cell widths.
        foreach (var cell in cells.OrderBy(c => c.ColumnSpan))
        {
            GrowTo(min, cell.Column, cell.ColumnSpan, Math.Max(0, cell.Widths.MinContent - columnGap * (cell.ColumnSpan - 1)));
            for (int i = 0; i < columns; i++) max[i] = Math.Max(max[i], min[i]);
            GrowTo(max, cell.Column, cell.ColumnSpan, Math.Max(0, cell.Widths.MaxContent - columnGap * (cell.ColumnSpan - 1)));
        }
        foreach (var cell in cells.OrderBy(c => c.RowSpan))
            GrowTo(heights, cell.Row, cell.RowSpan, Math.Max(0, cell.Height - rowGap * (cell.RowSpan - 1)));
        var gaps = columnGap * (columns - 1);
        var intrinsic = new IntrinsicWidths(min.Sum() + gaps, max.Sum() + gaps);
        var target = intrinsic.FitContent(availableWidth) - gaps;
        var widths = (double[])min.Clone(); var extra = target - min.Sum(); var flexibility = max.Sum() - min.Sum();
        if (flexibility > 0) for (int i = 0; i < columns; i++) widths[i] += extra * (max[i] - min[i]) / flexibility;
        var x = new double[columns]; var y = new double[rows]; x[0] = origin.X; y[0] = origin.Y;
        for (int i = 1; i < columns; i++) x[i] = x[i - 1] + widths[i - 1] + columnGap;
        for (int i = 1; i < rows; i++) y[i] = y[i - 1] + heights[i - 1] + rowGap;
        var boxes = new Dictionary<string, Rect>(StringComparer.Ordinal); var registry = new ElementRegistry();
        foreach (var cell in cells)
        {
            var rect = new Rect(x[cell.Column], y[cell.Row], widths.Skip(cell.Column).Take(cell.ColumnSpan).Sum() + columnGap * (cell.ColumnSpan - 1), heights.Skip(cell.Row).Take(cell.RowSpan).Sum() + rowGap * (cell.RowSpan - 1));
            boxes.Add(cell.Id, rect); registry.RegisterBox(cell.Id, rect);
        }
        return new(boxes, widths, heights, intrinsic, new Rect(origin.X, origin.Y, widths.Sum() + gaps, heights.Sum() + rowGap * (rows - 1)), registry.EmitInto(new Scaffold("BrowserTable"), origin));
    }

    private static void GrowTo(double[] tracks, int start, int count, double required)
    {
        var extra = required - tracks.Skip(start).Take(count).Sum();
        if (extra > 0) for (int i = start; i < start + count; i++) tracks[i] += extra / count;
    }
}
