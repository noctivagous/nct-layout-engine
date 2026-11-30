using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

/// <summary>One painted unit in paint order: a block box's rects, or one inline fragment (a word or an inline-block).</summary>
public sealed record Fragment(string BoxId, string? SourceNodeId, Rect BorderBox, Rect ContentBox, string? Text);

/// <summary>The laid-out document: fragments in paint order (parents before descendants, later paints on top).</summary>
public sealed record LayoutResult(IReadOnlyList<Fragment> Fragments, double ContentHeight, IReadOnlyList<string> Diagnostics)
{
    /// <summary>Deepest fragment under the point, scanning paint order from the top.</summary>
    public Fragment? HitTest(double x, double y)
    {
        for (int i = Fragments.Count - 1; i >= 0; i--)
        {
            var r = Fragments[i].BorderBox;
            if (x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height) return Fragments[i];
        }
        return null;
    }
}

/// <summary>
/// Orchestrates the formatting primitives over a generated box tree: block containers
/// stack through BlockFormatting (with margin collapse), inline runs go through
/// InlineFormatting, flex containers resolve their main axis through FlexFormatting,
/// grid containers size explicit tracks through GridFormatting, and every box
/// produces fragments in paint order.
/// Limits, each reported as a diagnostic when met: table containers are laid out as
/// block containers; floated and positioned boxes stay in flow; nested inline
/// elements are flattened into their parent's run; percentage heights are treated
/// as auto; flex-basis is treated as a border-box size; reverse flex directions
/// lay out in source order. Text is split into word fragments (whitespace
/// collapsed), so every word boundary is a legal line break.
/// </summary>
public static class DocumentLayout
{
    public static LayoutResult Layout(GeneratedBoxes boxes, IReadOnlyDictionary<string, ComputedStyle> styles, double viewportWidth, ITextMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(boxes); ArgumentNullException.ThrowIfNull(styles); ArgumentNullException.ThrowIfNull(measurer);
        if (!double.IsFinite(viewportWidth) || viewportWidth < 0) throw new ArgumentException("Invalid viewport width.");
        var diagnostics = new List<string>(boxes.Diagnostics);
        var noted = new HashSet<string>(StringComparer.Ordinal);
        void Note(string message) { if (noted.Add(message)) diagnostics.Add(message); }
        if (boxes.RootId is null || !boxes.Document.TryGet(boxes.RootId, out var root) || root is null)
            return new([], 0, diagnostics);
        var engine = new Engine(styles, measurer, Note);
        var (borderBox, fragments) = engine.LayoutBox(root, 0, 0, viewportWidth, 16);
        return new(fragments, borderBox.Y + borderBox.Height, diagnostics);
    }

    private sealed class Engine(IReadOnlyDictionary<string, ComputedStyle> styles, ITextMeasurer measurer, Action<string> note)
    {
        public ComputedStyle? StyleOf(TreeDocument<BoxData>.Node box) =>
            box.Value.SourceNodeId is { } id && styles.TryGetValue(id, out var style) ? style : null;

        private static double? Length(ComputedStyle? style, string property, CssLengthContext context)
        {
            var raw = style?.Get(property);
            if (raw is null || raw == "auto") return null;
            try { return CssLength.Parse(raw).Resolve(context); } catch (FormatException) { return null; }
        }

        private CssEdges<double> Edges(ComputedStyle? style, string name, CssLengthContext context)
        {
            CssEdges<double> result = new(0, 0, 0, 0);
            var shorthand = style?.Get(name);
            if (shorthand is not null)
            {
                try
                {
                    var parsed = CssShorthand.ParseEdges(shorthand);
                    result = new(parsed.Top.Resolve(context) ?? 0, parsed.Right.Resolve(context) ?? 0, parsed.Bottom.Resolve(context) ?? 0, parsed.Left.Resolve(context) ?? 0);
                }
                catch (FormatException) { }
            }
            double Side(string side, double fallback) => Length(style, $"{name}-{side}", context) ?? fallback;
            return new(Side("top", result.Top), Side("right", result.Right), Side("bottom", result.Bottom), Side("left", result.Left));
        }

        private double FontSize(ComputedStyle? style, double parentFontSize)
        {
            var raw = style?.Get("font-size");
            if (raw is null) return parentFontSize;
            try { return CssLength.Parse(raw).Resolve(new(parentFontSize, 16, parentFontSize, 0, 0)) ?? parentFontSize; }
            catch (FormatException) { return parentFontSize; }
        }

        private (double Row, double Column) Gaps(ComputedStyle? style, CssLengthContext context)
        {
            double row = 0, column = 0;
            var gap = style?.Get("gap");
            if (gap is not null)
            {
                var parts = gap.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                try
                {
                    if (parts.Length >= 1) row = CssLength.Parse(parts[0]).Resolve(context) ?? 0;
                    column = parts.Length >= 2 ? CssLength.Parse(parts[1]).Resolve(context) ?? 0 : row;
                }
                catch (FormatException) { }
            }
            row = Length(style, "row-gap", context) ?? row;
            column = Length(style, "column-gap", context) ?? column;
            return (row, column);
        }

        private static List<Fragment> Translate(List<Fragment> fragments, double dx, double dy) =>
            fragments.Select(f => f with
            {
                BorderBox = new Rect(f.BorderBox.X + dx, f.BorderBox.Y + dy, f.BorderBox.Width, f.BorderBox.Height),
                ContentBox = new Rect(f.ContentBox.X + dx, f.ContentBox.Y + dy, f.ContentBox.Width, f.ContentBox.Height)
            }).ToList();

        // ----- max-content -----

        private double InlineMaxWidth(TreeDocument<BoxData>.Node node, double parentFontSize)
        {
            var fontSize = FontSize(StyleOf(node), parentFontSize);
            if (node.Value.Text is { } text)
            {
                var parts = text.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries);
                double total = 0;
                for (int i = 0; i < parts.Length; i++) total += measurer.Measure(i + 1 < parts.Length ? parts[i] + " " : parts[i], fontSize).Size.Width;
                return total;
            }
            if (node.Value.Kind == BoxKind.InlineBlock) return MaxContentOuter(node, parentFontSize);
            return node.Children.Sum(c => InlineMaxWidth(c, fontSize));
        }

        /// <summary>Outer (margin-inclusive) max-content width of a box, approximating CSS max-content sizing.</summary>
        private double MaxContentOuter(TreeDocument<BoxData>.Node box, double parentFontSize)
        {
            var style = StyleOf(box);
            var fontSize = FontSize(style, parentFontSize);
            var context = new CssLengthContext(fontSize, 16, null, 0, 0);
            var margin = Edges(style, "margin", context);
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            double extras = padding.Left + padding.Right + border.Left + border.Right;
            double borderWidth;
            var specified = Length(style, "width", context);
            if (specified is { } w) borderWidth = style?.Get("box-sizing") == "border-box" ? Math.Max(0, w) : Math.Max(0, w) + extras;
            else
            {
                double content = 0, inlineSum = 0;
                foreach (var child in box.Children)
                {
                    if (child.Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table)
                        content = Math.Max(content, MaxContentOuter(child, fontSize));
                    else inlineSum += InlineMaxWidth(child, fontSize);
                }
                borderWidth = Math.Max(content, inlineSum) + extras;
            }
            return borderWidth + margin.Left + margin.Right;
        }

        // ----- box layout -----

        public (Rect BorderBox, List<Fragment> Fragments) LayoutBox(TreeDocument<BoxData>.Node box, double cbX, double cbY, double cbWidth, double parentFontSize, double? forcedWidth = null, double? forcedHeight = null)
        {
            var style = StyleOf(box);
            var fontSize = FontSize(style, parentFontSize);
            var widthContext = new CssLengthContext(fontSize, 16, cbWidth, cbWidth, 0);
            var margin = Edges(style, "margin", widthContext);
            var padding = Edges(style, "padding", widthContext);
            var border = Edges(style, "border-width", widthContext);
            bool borderBoxSizing = style?.Get("box-sizing") == "border-box";
            if (box.Value.Kind is BoxKind.Table)
                note("Table containers are laid out as block containers in this slice; TableFormatting consumes explicit cells separately.");
            if (style?.Get("float") is not null and not "none") note("Floated boxes are laid out in flow in this slice.");
            if (style?.Get("position") is not null and not "static") note("Positioned boxes are laid out in flow in this slice.");

            double borderWidth, contentWidth;
            var specifiedWidth = forcedWidth ?? Length(style, "width", widthContext);
            if (specifiedWidth is { } w)
            {
                if (forcedWidth is not null || borderBoxSizing) { borderWidth = Math.Max(0, w); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }
                else { contentWidth = Math.Max(0, w); borderWidth = contentWidth + padding.Left + padding.Right + border.Left + border.Right; }
            }
            else { borderWidth = Math.Max(0, cbWidth - margin.Left - margin.Right); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }

            double borderX = cbX + margin.Left, borderY = cbY + margin.Top;
            double contentX = borderX + border.Left + padding.Left, contentY = borderY + border.Top + padding.Top;

            double naturalHeight; List<Fragment> childFragments;
            if (box.Value.Kind == BoxKind.Flex)
                (naturalHeight, childFragments) = LayoutFlexChildren(box, style, contentX, contentY, contentWidth, fontSize);
            else if (box.Value.Kind == BoxKind.Grid)
                (naturalHeight, childFragments) = LayoutGridChildren(box, style, contentX, contentY, contentWidth, fontSize);
            else
                (naturalHeight, childFragments) = LayoutBlockChildren(box, contentX, contentY, contentWidth, fontSize);

            var specifiedHeight = forcedHeight ?? Length(style, "height", new CssLengthContext(fontSize, 16, null, cbWidth, 0));
            double contentHeight, borderHeight;
            if (specifiedHeight is { } h)
            {
                if (forcedHeight is not null || borderBoxSizing) { borderHeight = Math.Max(0, h); contentHeight = Math.Max(0, borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom); }
                else { contentHeight = Math.Max(0, h); borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom; }
            }
            else { contentHeight = naturalHeight; borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom; }
            var borderBox = new Rect(borderX, borderY, borderWidth, borderHeight);
            var contentBox = new Rect(contentX, contentY, contentWidth, contentHeight);
            var fragments = new List<Fragment> { new(box.Id, box.Value.SourceNodeId, borderBox, contentBox, null) };
            fragments.AddRange(childFragments);
            return (borderBox, fragments);
        }

        private (double Height, List<Fragment> Fragments) LayoutBlockChildren(TreeDocument<BoxData>.Node box, double contentX, double contentY, double contentWidth, double fontSize)
        {
            var items = new List<BlockItem>();
            var pending = new List<(List<Fragment> Fragments, Rect Provisional, string ItemId)>();
            var children = box.Children;
            int runCounter = 0;
            for (int i = 0; i < children.Count;)
            {
                if (children[i].Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table)
                {
                    var child = children[i];
                    var (childBorder, childFragments) = LayoutBox(child, 0, 0, contentWidth, fontSize);
                    var childStyle = StyleOf(child);
                    var childMargin = Edges(childStyle, "margin", new CssLengthContext(FontSize(childStyle, fontSize), 16, contentWidth, contentWidth, 0));
                    items.Add(new(child.Id, childBorder.Width, childBorder.Height, childMargin.Top, childMargin.Bottom, childMargin.Left, childMargin.Right));
                    pending.Add((childFragments, childBorder, child.Id));
                    i++;
                }
                else
                {
                    var run = new List<TreeDocument<BoxData>.Node>();
                    while (i < children.Count && children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock) { run.Add(children[i]); i++; }
                    var (runFragments, runHeight) = LayoutRun(run, contentWidth, fontSize);
                    var runId = $"run{++runCounter}:{box.Id}";
                    items.Add(new(runId, contentWidth, runHeight));
                    pending.Add((runFragments, new Rect(0, 0, contentWidth, runHeight), runId));
                }
            }
            var stack = BlockFormatting.Layout(new Rect(contentX, contentY, contentWidth, 0), items);
            var fragments = new List<Fragment>();
            foreach (var (childFragments, provisional, itemId) in pending)
            {
                var placed = stack.Boxes[itemId];
                fragments.AddRange(Translate(childFragments, placed.X - provisional.X, placed.Y - provisional.Y));
            }
            return (stack.ContentHeight, fragments);
        }

        // ----- flex -----

        private (double Height, List<Fragment> Fragments) LayoutFlexChildren(TreeDocument<BoxData>.Node box, ComputedStyle? style, double contentX, double contentY, double contentWidth, double fontSize)
        {
            var direction = style?.Get("flex-direction") ?? "row";
            bool column = direction.StartsWith("column", StringComparison.Ordinal);
            if (direction.EndsWith("reverse", StringComparison.Ordinal)) note("Reverse flex directions lay out in source order in this slice.");
            bool wrap = style?.Get("flex-wrap") == "wrap";
            var widthContext = new CssLengthContext(fontSize, 16, contentWidth, contentWidth, 0);
            var (rowGap, columnGap) = Gaps(style, widthContext);
            double mainGap = column ? rowGap : columnGap, crossGap = column ? columnGap : rowGap;
            string justify = style?.Get("justify-content") ?? "flex-start";
            string align = style?.Get("align-items") ?? "stretch";

            // Collect items: element children, and inline runs as anonymous items.
            var entries = new List<(string Id, TreeDocument<BoxData>.Node? Node, List<TreeDocument<BoxData>.Node>? Run)>();
            var children = box.Children;
            for (int i = 0; i < children.Count;)
            {
                if (children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock)
                {
                    var run = new List<TreeDocument<BoxData>.Node>();
                    while (i < children.Count && children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock) { run.Add(children[i]); i++; }
                    entries.Add(($"flexrun{entries.Count}:{box.Id}", null, run));
                }
                else { entries.Add((children[i].Id, children[i], null)); i++; }
            }

            var flexItems = new List<FlexItem>();
            var margins = new Dictionary<string, CssEdges<double>>(StringComparer.Ordinal);
            foreach (var (id, node, run) in entries)
            {
                if (node is null) { flexItems.Add(new(id, column ? LayoutRun(run!, contentWidth, fontSize).Height : run!.Sum(r => InlineMaxWidth(r, fontSize)))); margins[id] = new(0, 0, 0, 0); continue; }
                var itemStyle = StyleOf(node);
                var itemFont = FontSize(itemStyle, fontSize);
                var itemContext = new CssLengthContext(itemFont, 16, contentWidth, contentWidth, 0);
                var m = Edges(itemStyle, "margin", itemContext);
                margins[id] = m;
                double grow = 0, shrink = 1; string? basisRaw = null;
                if (itemStyle?.Get("flex") is { } flex)
                {
                    try { var parsed = FlexFormatting.ParseShorthand(flex); grow = parsed.Grow; shrink = parsed.Shrink; basisRaw = parsed.Basis; }
                    catch (FormatException) { }
                }
                if (double.TryParse(itemStyle?.Get("flex-grow"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var g)) grow = g;
                if (double.TryParse(itemStyle?.Get("flex-shrink"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) shrink = s;
                basisRaw = itemStyle?.Get("flex-basis") ?? basisRaw;
                double hypothetical;
                double? basisLength = null;
                if (basisRaw is not null and not "auto")
                {
                    try { basisLength = CssLength.Parse(basisRaw).Resolve(itemContext); } catch (FormatException) { }
                }
                if (basisLength is { } b) hypothetical = b;
                else if (!column && Length(itemStyle, "width", itemContext) is { } w) hypothetical = itemStyle?.Get("box-sizing") == "border-box" ? w : w + Edges(itemStyle, "padding", itemContext).Left + Edges(itemStyle, "padding", itemContext).Right + Edges(itemStyle, "border-width", itemContext).Left + Edges(itemStyle, "border-width", itemContext).Right;
                else if (column && Length(itemStyle, "height", new CssLengthContext(itemFont, 16, null, contentWidth, 0)) is { } h) hypothetical = itemStyle?.Get("box-sizing") == "border-box" ? h : h + Edges(itemStyle, "padding", itemContext).Top + Edges(itemStyle, "padding", itemContext).Bottom + Edges(itemStyle, "border-width", itemContext).Top + Edges(itemStyle, "border-width", itemContext).Bottom;
                else if (!column) hypothetical = MaxContentOuter(node, fontSize) - m.Left - m.Right;
                else hypothetical = LayoutBox(node, 0, 0, contentWidth, fontSize).BorderBox.Height;
                double minMain = (column ? Length(itemStyle, "min-height", new CssLengthContext(itemFont, 16, null, contentWidth, 0)) : Length(itemStyle, "min-width", itemContext)) ?? 0;
                double maxMain = (column ? Length(itemStyle, "max-height", new CssLengthContext(itemFont, 16, null, contentWidth, 0)) : Length(itemStyle, "max-width", itemContext)) ?? double.PositiveInfinity;
                flexItems.Add(new(id, Math.Max(0, hypothetical), grow, shrink, minMain, maxMain, column ? m.Top : m.Left, column ? m.Bottom : m.Right));
            }

            double containerMain = column
                ? Length(style, "height", new CssLengthContext(fontSize, 16, null, contentWidth, 0)) ?? double.PositiveInfinity
                : contentWidth;
            var resolved = FlexFormatting.ResolveMain(flexItems, containerMain, wrap, mainGap, justify);

            var fragments = new List<Fragment>();
            double lineStart = 0, totalCross = 0, usedMain = 0;
            for (int line = 0; line < resolved.LineCount; line++)
            {
                var linePlacements = resolved.Placements.Where(p => p.Line == line).ToList();
                // Lay out each item at its resolved main size to learn its cross size.
                var laid = new List<(FlexPlacement Placement, Rect Border, List<Fragment> Fragments, CssEdges<double> Margin, bool CrossAuto)>();
                foreach (var placement in linePlacements)
                {
                    var entry = entries.Single(e => e.Id == placement.Id);
                    var m = margins[placement.Id];
                    if (entry.Run is not null)
                    {
                        var (runFragments, runHeight) = LayoutRun(entry.Run, column ? contentWidth : placement.MainSize, fontSize);
                        double runMain = column ? runHeight : placement.MainSize;
                        var runBorder = new Rect(0, 0, column ? contentWidth : placement.MainSize, column ? runMain : runHeight);
                        laid.Add((placement, runBorder, runFragments, m, true));
                    }
                    else
                    {
                        var (itemBorder, itemFragments) = column
                            ? LayoutBox(entry.Node!, 0, 0, contentWidth, fontSize, forcedHeight: placement.MainSize)
                            : LayoutBox(entry.Node!, 0, 0, contentWidth, fontSize, forcedWidth: placement.MainSize);
                        var itemStyle = StyleOf(entry.Node!);
                        bool crossAuto = column ? Length(itemStyle, "width", widthContext) is null : Length(itemStyle, "height", new CssLengthContext(fontSize, 16, null, contentWidth, 0)) is null;
                        laid.Add((placement, itemBorder, itemFragments, m, crossAuto));
                    }
                }
                double lineCross = laid.Count == 0 ? 0 : laid.Max(l => (column ? l.Border.Width : l.Border.Height) + (column ? l.Margin.Left + l.Margin.Right : l.Margin.Top + l.Margin.Bottom));
                foreach (var (placement, border, itemFragments, m, crossAuto) in laid)
                {
                    double crossSize = column ? border.Width : border.Height;
                    double crossMarginStart = column ? m.Left : m.Top, crossMarginEnd = column ? m.Right : m.Bottom;
                    double alignOffset = align switch
                    {
                        "center" => (lineCross - crossMarginStart - crossMarginEnd - crossSize) / 2,
                        "flex-end" or "end" => lineCross - crossMarginStart - crossMarginEnd - crossSize,
                        _ => 0.0
                    };
                    double finalMain = (column ? contentY : contentX) + placement.MainOffset;
                    double finalCross = (column ? contentX : contentY) + lineStart + alignOffset + crossMarginStart;
                    double dx = (column ? finalCross : finalMain) - border.X;
                    double dy = (column ? finalMain : finalCross) - border.Y;
                    var translated = Translate(itemFragments, dx, dy);
                    if (align == "stretch" && crossAuto)
                    {
                        int own = translated.FindIndex(f => f.BoxId == placement.Id);
                        if (own >= 0)
                        {
                            var f = translated[own];
                            double stretched = Math.Max(0, lineCross - crossMarginStart - crossMarginEnd);
                            translated[own] = column
                                ? f with { BorderBox = new Rect(f.BorderBox.X, f.BorderBox.Y, stretched, f.BorderBox.Height), ContentBox = new Rect(f.ContentBox.X, f.ContentBox.Y, Math.Max(0, stretched - (f.BorderBox.Width - f.ContentBox.Width)), f.ContentBox.Height) }
                                : f with { BorderBox = new Rect(f.BorderBox.X, f.BorderBox.Y, f.BorderBox.Width, stretched), ContentBox = new Rect(f.ContentBox.X, f.ContentBox.Y, f.ContentBox.Width, Math.Max(0, stretched - (f.BorderBox.Height - f.ContentBox.Height))) };
                        }
                    }
                    fragments.AddRange(translated);
                    usedMain = Math.Max(usedMain, placement.MainOffset + placement.MainSize + (column ? m.Bottom : m.Right));
                }
                lineStart += lineCross + crossGap;
                totalCross = lineStart - (resolved.LineCount > 0 ? crossGap : 0);
            }
            return (column ? usedMain : totalCross, fragments);
        }

        // ----- grid -----

        private (double Height, List<Fragment> Fragments) LayoutGridChildren(TreeDocument<BoxData>.Node box, ComputedStyle? style, double contentX, double contentY, double contentWidth, double fontSize)
        {
            var widthContext = new CssLengthContext(fontSize, 16, contentWidth, contentWidth, 0);
            var (rowGap, columnGap) = Gaps(style, widthContext);
            IReadOnlyList<GridTrack> tracks;
            var template = style?.Get("grid-template-columns");
            if (template is null) { note("Grid container without grid-template-columns gets a single column in this slice."); tracks = [new(GridTrackKind.Fixed, contentWidth)]; }
            else
            {
                try { tracks = GridFormatting.ParseTemplate(template); }
                catch (FormatException) { note($"grid-template-columns '{template}' is not supported in this slice; a single column is used."); tracks = [new(GridTrackKind.Fixed, contentWidth)]; }
            }
            int columns = tracks.Count;
            // Items: element children and inline runs (anonymous grid items).
            var entries = new List<(TreeDocument<BoxData>.Node? Node, List<TreeDocument<BoxData>.Node>? Run, double MaxContent)>();
            var children = box.Children;
            for (int i = 0; i < children.Count;)
            {
                if (children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock)
                {
                    var run = new List<TreeDocument<BoxData>.Node>();
                    while (i < children.Count && children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock) { run.Add(children[i]); i++; }
                    entries.Add((null, run, run.Sum(r => InlineMaxWidth(r, fontSize))));
                }
                else { entries.Add((children[i], null, MaxContentOuter(children[i], fontSize))); i++; }
            }
            var trackWidths = GridFormatting.ResolveTracks(tracks, contentWidth, columnGap, col =>
                entries.Where((_, index) => index % columns == col).Select(e => e.MaxContent).DefaultIfEmpty(0).Max());
            var trackX = new double[columns];
            for (int c = 1; c < columns; c++) trackX[c] = trackX[c - 1] + trackWidths[c - 1] + columnGap;
            int rows = (entries.Count + columns - 1) / columns;
            var rowHeights = new double[rows];
            var laid = new List<(int Index, Rect Border, List<Fragment> Fragments, double MarginTop, double MarginLeft)>();
            for (int index = 0; index < entries.Count; index++)
            {
                int col = index % columns, row = index / columns;
                var entry = entries[index];
                if (entry.Run is not null)
                {
                    var (runFragments, runHeight) = LayoutRun(entry.Run, trackWidths[col], fontSize);
                    laid.Add((index, new Rect(0, 0, trackWidths[col], runHeight), runFragments, 0, 0));
                    rowHeights[row] = Math.Max(rowHeights[row], runHeight);
                }
                else
                {
                    var (itemBorder, itemFragments) = LayoutBox(entry.Node!, 0, 0, trackWidths[col], fontSize);
                    var itemStyle = StyleOf(entry.Node!);
                    var m = Edges(itemStyle, "margin", new CssLengthContext(FontSize(itemStyle, fontSize), 16, trackWidths[col], trackWidths[col], 0));
                    laid.Add((index, itemBorder, itemFragments, m.Top, m.Left));
                    rowHeights[row] = Math.Max(rowHeights[row], itemBorder.Height + m.Top + m.Bottom);
                }
            }
            var rowY = new double[rows];
            for (int r = 1; r < rows; r++) rowY[r] = rowY[r - 1] + rowHeights[r - 1] + rowGap;
            var fragments = new List<Fragment>();
            foreach (var (index, border, itemFragments, marginTop, marginLeft) in laid)
            {
                int col = index % columns, row = index / columns;
                fragments.AddRange(Translate(itemFragments, contentX + trackX[col] + marginLeft - border.X, contentY + rowY[row] + marginTop - border.Y));
            }
            double height = rows == 0 ? 0 : rowY[rows - 1] + rowHeights[rows - 1];
            return (height, fragments);
        }

        // ----- inline runs -----

        private (List<Fragment> Fragments, double Height) LayoutRun(List<TreeDocument<BoxData>.Node> run, double width, double fontSize)
        {
            var inlineFragments = new List<InlineFragment>();
            var words = new Dictionary<string, (TreeDocument<BoxData>.Node Box, string Text)>(StringComparer.Ordinal);
            var inlineBlocks = new Dictionary<string, (List<Fragment> Fragments, Rect BorderBox)>(StringComparer.Ordinal);
            void Collect(TreeDocument<BoxData>.Node node, double inheritedFontSize)
            {
                var nodeFontSize = FontSize(StyleOf(node), inheritedFontSize);
                if (node.Value.Text is { } text)
                {
                    var parts = text.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var measured = measurer.Measure(i + 1 < parts.Length ? parts[i] + " " : parts[i], nodeFontSize);
                        var id = $"{node.Id}#{i}";
                        inlineFragments.Add(new(id, measured.Size, measured.Baseline));
                        words[id] = (node, parts[i]);
                    }
                    return;
                }
                if (node.Value.Kind == BoxKind.InlineBlock)
                {
                    var (ibBorder, ibFragments) = LayoutBox(node, 0, 0, width, inheritedFontSize);
                    inlineFragments.Add(new(node.Id, new Size(ibBorder.Width, ibBorder.Height), ibBorder.Height));
                    inlineBlocks[node.Id] = (ibFragments, ibBorder);
                    return;
                }
                foreach (var child in node.Children) Collect(child, nodeFontSize);
            }
            foreach (var node in run) Collect(node, fontSize);
            if (inlineFragments.Count == 0) return ([], 0);
            var layout = InlineFormatting.Layout(new Rect(0, 0, width, 0), inlineFragments);
            var fragments = new List<Fragment>();
            foreach (var fragment in inlineFragments)
            {
                var rect = layout.Fragments[fragment.Id];
                if (inlineBlocks.TryGetValue(fragment.Id, out var ib))
                {
                    double dx = rect.X - ib.BorderBox.X, dy = rect.Y - ib.BorderBox.Y;
                    fragments.AddRange(Translate(ib.Fragments, dx, dy));
                }
                else
                {
                    var (source, word) = words[fragment.Id];
                    fragments.Add(new(fragment.Id, source.Value.SourceNodeId, rect, rect, word));
                }
            }
            return (fragments, layout.ContentHeight);
        }
    }
}
