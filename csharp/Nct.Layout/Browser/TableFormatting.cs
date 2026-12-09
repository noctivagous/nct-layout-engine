using Nct.Layout;

namespace Nct.Layout.Browser;

/// <summary>A measured cell; row and column indices are zero-based.</summary>
public sealed record TableCell(string Id, int Row, int Column, IntrinsicWidths Widths, double Height, int RowSpan = 1, int ColumnSpan = 1, double? SpecifiedWidth = null, double? SpecifiedPercent = null);
public sealed record TableLayout(IReadOnlyDictionary<string, Rect> Cells, IReadOnlyList<double> ColumnWidths, IReadOnlyList<double> RowHeights, IntrinsicWidths IntrinsicWidth, Rect Bounds, Scaffold Guidelines, double EdgeLeft = 0, double EdgeTop = 0, double EdgeRight = 0, double EdgeBottom = 0);

/// <summary>A measured, separated-border table grid with auto-sized columns.</summary>
public static class TableFormatting
{
    public static TableLayout Layout(Point origin, int rows, int columns, IReadOnlyList<TableCell> cells, double availableWidth, double columnGap = 0, double rowGap = 0, double? exactWidth = null, bool fixedLayout = false, IReadOnlyList<double?>? fixedColumns = null, IReadOnlyList<double?>? rowMinHeights = null, double edgeLeft = 0, double edgeTop = 0, double edgeRight = 0, double edgeBottom = 0)
    {
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y) || rows < 1 || columns < 1 || !double.IsFinite(availableWidth) || availableWidth < 0 || !double.IsFinite(columnGap) || columnGap < 0 || !double.IsFinite(rowGap) || rowGap < 0
            || !double.IsFinite(edgeLeft) || edgeLeft < 0 || !double.IsFinite(edgeTop) || edgeTop < 0 || !double.IsFinite(edgeRight) || edgeRight < 0 || !double.IsFinite(edgeBottom) || edgeBottom < 0)
            throw new ArgumentException("Invalid table dimensions or spacing.");
        // The collapsing model's edge allowances (section 277):
        // half of each resolved outer grid line sits inside the
        // table's border box, around the tracks. The distribution
        // below works in track space, so the edges come off the
        // available and exact widths at entry; the bounds and the
        // returned intrinsic widths add them back.
        availableWidth = Math.Max(0, availableWidth - edgeLeft - edgeRight);
        exactWidth = exactWidth is { } ex ? Math.Max(0, ex - edgeLeft - edgeRight) : null;
        var occupied = new HashSet<(int, int)>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        var min = new double[columns]; var max = new double[columns]; var heights = new double[rows];
        // A row's own specified height is its minimum height
        // (CSS 2.1 17.5.3): the tracks start there and cell
        // content grows them, never shrinks them. A cell-less
        // row keeps its specified height in the table.
        if (rowMinHeights is not null)
            for (int r = 0; r < rows && r < rowMinHeights.Count; r++)
                if (rowMinHeights[r] is { } minHeight && minHeight > 0) heights[r] = minHeight;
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
        // Spacing lives between tracks only; the caller offsets the
        // origin and pads the table's size for the separated model's
        // edge spacing (border-spacing applies at the table's edges).
        var gaps = columnGap * Math.Max(0, columns - 1);
        var trackIntrinsic = new IntrinsicWidths(min.Sum() + gaps, max.Sum() + gaps);
        var intrinsic = new IntrinsicWidths(trackIntrinsic.MinContent + edgeLeft + edgeRight, trackIntrinsic.MaxContent + edgeLeft + edgeRight);
        // A table with a specified width fills it exactly: its columns
        // take the full width (never below their min-content sum, where
        // the table overflows instead). An auto-width table shrink-wraps
        // to its fit-content size.
        var target = exactWidth is { } exact ? Math.Max(exact, min.Sum() + gaps) - gaps : trackIntrinsic.FitContent(availableWidth) - gaps;
        // Columns carrying a specified width (a cell's CSS width) get a
        // desired width: the larger of max-content and the specified
        // width. A percentage width resolves against the table's own
        // content width, which for an auto-width table is itself the sum
        // of the columns — a fixpoint: with P the total percentage and F
        // the other columns' desired sum, the content width is
        // (F + gaps) / (1 - P), capped at the available width. An
        // over-full table shrinks toward min-content in proportion to
        // (desired - min); an under-full one distributes the excess in
        // proportion to desired. Without any specified width, the plain
        // intrinsic distribution applies.
        var specified = new double?[columns];
        var percent = new double?[columns];
        foreach (var cell in cells)
        {
            if (cell.ColumnSpan != 1) continue;
            if (cell.SpecifiedWidth is { } sw && double.IsFinite(sw) && sw >= 0)
                specified[cell.Column] = Math.Max(specified[cell.Column] ?? 0, sw);
            if (cell.SpecifiedPercent is { } sp && double.IsFinite(sp) && sp >= 0)
                percent[cell.Column] = Math.Max(percent[cell.Column] ?? 0, sp);
        }
        double[] widths;
        if (fixedLayout)
        {
            // Fixed layout (CSS 2.1 §17.5.2.2): column widths come from
            // the column elements and the first row's cells alone —
            // content never sizes a column. Columns without an assigned
            // width share what the table's width leaves them; the
            // table's width is its specified width, else the available
            // width when any column is unassigned, else the sum.
            var assigned = new double?[columns];
            if (fixedColumns is not null) for (int i = 0; i < Math.Min(columns, fixedColumns.Count); i++) assigned[i] = fixedColumns[i];
            double assignedSum = assigned.Sum(a => a ?? 0);
            int unassigned = assigned.Count(a => a is null);
            double basis = exactWidth ?? (unassigned > 0 ? availableWidth : assignedSum + gaps);
            double share = unassigned > 0 ? Math.Max(0, basis - assignedSum - gaps) / unassigned : 0;
            widths = new double[columns];
            for (int i = 0; i < columns; i++) widths[i] = assigned[i] ?? share;
        }
        else if (specified.Any(s => s is not null) || percent.Any(s => s is not null))
        {
            var desired = new double[columns];
            double budget = target;
            if (percent.Any(s => s is not null))
            {
                double p = percent.Sum(s => s ?? 0);
                if (exactWidth is { } exactW)
                {
                    double basis = target + gaps;
                    // A percentage column's desired width is its
                    // percentage of the table's width, floored at
                    // min-content: max-content does NOT raise it
                    // (section 224 -- the archives.gov homepage
                    // cells at 37/37/26 percent stand at exactly
                    // those shares in Chrome however long their
                    // text runs; raising the 26 percent column to
                    // its max-content pushed all three columns
                    // into the over-full shrink and displaced the
                    // row by 241px). A column carrying both a
                    // percentage and a px width (different rows'
                    // cells) follows the percentage.
                    for (int i = 0; i < columns; i++) desired[i] = percent[i] is { } pcx ? Math.Max(pcx * basis, min[i]) : Math.Max(max[i], specified[i] ?? 0);
                }
                else if (p < 1)
                {
                    double f = 0;
                    for (int i = 0; i < columns; i++) if (percent[i] is null) f += Math.Max(max[i], specified[i] ?? 0);
                    double contentW = (f + gaps) / (1 - p);
                    if (contentW <= availableWidth)
                    {
                        budget = contentW - gaps;
                        for (int i = 0; i < columns; i++) desired[i] = percent[i] is { } pc ? Math.Max(pc * contentW, min[i]) : Math.Max(max[i], specified[i] ?? 0);
                    }
                    else { budget = availableWidth - gaps; for (int i = 0; i < columns; i++) desired[i] = percent[i] is { } pc2 ? Math.Max(pc2 * availableWidth, min[i]) : Math.Max(max[i], specified[i] ?? 0); }
                }
                else { budget = availableWidth - gaps; for (int i = 0; i < columns; i++) desired[i] = percent[i] is { } pc3 ? Math.Max(pc3 * availableWidth, min[i]) : Math.Max(max[i], specified[i] ?? 0); }
            }
            else for (int i = 0; i < columns; i++) desired[i] = Math.Max(max[i], specified[i] ?? 0);
            double minSum = min.Sum(), desiredSum = desired.Sum();
            widths = new double[columns];
            // Percentage columns hold their percentage of the table
            // width when the table is under-full: the excess goes to
            // the non-percentage columns in proportion to their
            // desired widths (the CSS 2.1 auto-layout distribution,
            // and what Chrome measures on the conformance fixture's
            // percentage table -- distributing to the percentage
            // columns too inflated a 25% column to over half the
            // table). Specified-width columns hold the same way at
            // their desired width (the larger of max-content and
            // the specified width): a column the author sized is
            // not a sponge for the table's excess -- growing it
            // pro-rata to desired was the second half of the HN
            // logo cell (a 24px column measured 47.63). When every
            // column is held, the excess still distributes in
            // proportion to desired.
            var isPercent = percent.Select(s => s is not null).ToArray();
            var isSpecified = specified.Select(s => s is not null).ToArray();
            double flexSum = 0;
            for (int i = 0; i < columns; i++) if (!isPercent[i] && !isSpecified[i]) flexSum += desired[i];
            var holdSet = flexSum > 0 && (isPercent.Any(p => p) || isSpecified.Any(s => s));
            if (desiredSum <= budget)
                for (int i = 0; i < columns; i++)
                    widths[i] = holdSet && (isPercent[i] || isSpecified[i]) ? desired[i]
                        : desired[i] + (desiredSum > 0 ? (budget - desiredSum) * desired[i] / (holdSet ? flexSum : desiredSum) : (budget - desiredSum) / columns);
            else
            {
                // Over-full. A px-specified column holds at its
                // desired width even here (fixture-pinned against
                // Chrome: a 100px column beside an over-long text
                // column stands at its 104 track width, a 500px
                // one at 504, while the un-sized columns absorb
                // the whole deficit). The remaining columns divide
                // what the held columns leave, shrinking toward
                // their min-content in proportion to
                // (desired - min); if even that does not fit they
                // take their min-content and the table overflows.
                // With no held columns this is the previous
                // shrink-toward-min distribution unchanged.
                // Percentage columns (section 224) hold the same
                // way while the un-sized columns can absorb the
                // deficit; when they cannot, the percentage
                // columns are satisfied in document order from
                // what remains -- each takes its desired width
                // or what is left after reserving the min-content
                // of the percentage columns after it, whichever
                // is smaller, floored at its own min-content
                // (Chrome: two 60 percent columns in a 1000px
                // table stand 600 and 400, not 500 and 500).
                double pxSum = 0, pctSum = 0, restDesired = 0, restMin = 0;
                for (int i = 0; i < columns; i++)
                {
                    if (isPercent[i]) pctSum += desired[i];
                    else if (isSpecified[i]) pxSum += desired[i];
                    else { restDesired += desired[i]; restMin += min[i]; }
                }
                double restBudget = budget - pxSum - pctSum;
                if (restBudget >= restMin)
                {
                    for (int i = 0; i < columns; i++)
                    {
                        if (isPercent[i] || isSpecified[i]) { widths[i] = desired[i]; continue; }
                        widths[i] = restDesired > restMin && restBudget > restMin
                            ? min[i] + (desired[i] - min[i]) * (restBudget - restMin) / (restDesired - restMin)
                            : min[i];
                    }
                }
                else
                {
                    // The un-sized columns sit at min-content and
                    // the percentage columns divide what the
                    // px-specified columns and those minima leave,
                    // in document order (see the comment above).
                    double remaining = budget - pxSum - restMin;
                    for (int i = 0; i < columns; i++)
                    {
                        if (isSpecified[i] && !isPercent[i]) { widths[i] = desired[i]; continue; }
                        if (!isPercent[i]) { widths[i] = min[i]; continue; }
                        double reserve = 0;
                        for (int j = i + 1; j < columns; j++) if (isPercent[j]) reserve += min[j];
                        widths[i] = Math.Max(min[i], Math.Min(desired[i], remaining - reserve));
                        remaining -= widths[i];
                    }
                }
            }
        }
        else
        {
            double maxSum = max.Sum(), minSum = min.Sum();
            if (target > maxSum && maxSum > 0)
            {
                // Beyond the max-content sum the columns scale in
                // proportion to max-content (each takes
                // max * target / maxSum): the auto-layout rule for
                // a table wider than its contents, and Chrome's
                // measure both on the kernel.org releases table
                // (the section 219 probes: a 24px-max column in a
                // 1280 table whose max-content sum is 593.2 stands
                // 51.78 wide) and on the section 223 fixtures. The
                // (max - min) interpolation below governs only the
                // regime between the min and max sums, where the
                // two engines already agreed.
                widths = new double[columns];
                for (int i = 0; i < columns; i++) widths[i] = max[i] * target / maxSum;
            }
            else
            {
                widths = (double[])min.Clone(); var extra = target - minSum; var flexibility = maxSum - minSum;
                if (flexibility > 0) for (int i = 0; i < columns; i++) widths[i] += extra * (max[i] - min[i]) / flexibility;
                else if (extra > 0) for (int i = 0; i < columns; i++) widths[i] += maxSum > 0 ? extra * max[i] / maxSum : extra / columns;
            }
        }
        var x = new double[columns]; var y = new double[rows]; x[0] = origin.X + edgeLeft; y[0] = origin.Y + edgeTop;
        for (int i = 1; i < columns; i++) x[i] = x[i - 1] + widths[i - 1] + columnGap;
        for (int i = 1; i < rows; i++) y[i] = y[i - 1] + heights[i - 1] + rowGap;
        var boxes = new Dictionary<string, Rect>(StringComparer.Ordinal); var registry = new ElementRegistry();
        foreach (var cell in cells)
        {
            var rect = new Rect(x[cell.Column], y[cell.Row], widths.Skip(cell.Column).Take(cell.ColumnSpan).Sum() + columnGap * (cell.ColumnSpan - 1), heights.Skip(cell.Row).Take(cell.RowSpan).Sum() + rowGap * (cell.RowSpan - 1));
            boxes.Add(cell.Id, rect); registry.RegisterBox(cell.Id, rect);
        }
        return new(boxes, widths, heights, intrinsic, new Rect(origin.X, origin.Y, widths.Sum() + gaps + edgeLeft + edgeRight, heights.Sum() + rowGap * Math.Max(0, rows - 1) + edgeTop + edgeBottom), registry.EmitInto(new Scaffold("BrowserTable"), origin), edgeLeft, edgeTop, edgeRight, edgeBottom);
    }

    private static void GrowTo(double[] tracks, int start, int count, double required)
    {
        var extra = required - tracks.Skip(start).Take(count).Sum();
        if (extra > 0) for (int i = start; i < start + count; i++) tracks[i] += extra / count;
    }
}
