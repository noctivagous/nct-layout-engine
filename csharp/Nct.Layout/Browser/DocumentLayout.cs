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
/// InlineFormatting, and every box produces fragments in paint order.
/// v1 limits, each reported as a diagnostic when met: flex/grid/table containers are
/// laid out as block containers; floated and positioned boxes stay in flow; nested
/// inline elements are flattened into their parent's run; percentage heights are
/// treated as auto. Text is split into word fragments (whitespace collapsed), so
/// every word boundary is a legal line break.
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

        public (Rect BorderBox, List<Fragment> Fragments) LayoutBox(TreeDocument<BoxData>.Node box, double cbX, double cbY, double cbWidth, double parentFontSize)
        {
            var style = StyleOf(box);
            var fontSize = FontSize(style, parentFontSize);
            var widthContext = new CssLengthContext(fontSize, 16, cbWidth, cbWidth, 0);
            var margin = Edges(style, "margin", widthContext);
            var padding = Edges(style, "padding", widthContext);
            var border = Edges(style, "border-width", widthContext);
            bool borderBoxSizing = style?.Get("box-sizing") == "border-box";
            if (box.Value.Kind is BoxKind.Flex or BoxKind.Grid or BoxKind.Table)
                note($"{box.Value.Kind} containers are laid out as block containers in this slice; their formatting algorithms are separate work.");
            if (style?.Get("float") is not null and not "none") note("Floated boxes are laid out in flow in this slice.");
            if (style?.Get("position") is not null and not "static") note("Positioned boxes are laid out in flow in this slice.");

            double borderWidth, contentWidth;
            var specifiedWidth = Length(style, "width", widthContext);
            if (specifiedWidth is { } w)
            {
                if (borderBoxSizing) { borderWidth = Math.Max(0, w); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }
                else { contentWidth = Math.Max(0, w); borderWidth = contentWidth + padding.Left + padding.Right + border.Left + border.Right; }
            }
            else { borderWidth = Math.Max(0, cbWidth - margin.Left - margin.Right); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }

            double borderX = cbX + margin.Left, borderY = cbY + margin.Top;
            double contentX = borderX + border.Left + padding.Left, contentY = borderY + border.Top + padding.Top;

            // Partition children into block-level items and inline runs; lay each out
            // provisionally at the origin, then stack through BlockFormatting and
            // translate the fragments to their final positions.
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
            var specifiedHeight = Length(style, "height", new CssLengthContext(fontSize, 16, null, cbWidth, 0));
            double contentHeight = specifiedHeight is { } h
                ? borderBoxSizing ? Math.Max(0, h - padding.Top - padding.Bottom - border.Top - border.Bottom) : Math.Max(0, h)
                : stack.ContentHeight;
            double borderHeight = specifiedHeight is { } sh && borderBoxSizing ? Math.Max(0, sh) : contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom;
            var borderBox = new Rect(borderX, borderY, borderWidth, borderHeight);
            var contentBox = new Rect(contentX, contentY, contentWidth, contentHeight);
            fragments.Add(new(box.Id, box.Value.SourceNodeId, borderBox, contentBox, null));
            foreach (var (childFragments, provisional, itemId) in pending)
            {
                var placed = stack.Boxes[itemId];
                double dx = placed.X - provisional.X, dy = placed.Y - provisional.Y;
                foreach (var fragment in childFragments)
                    fragments.Add(fragment with
                    {
                        BorderBox = new Rect(fragment.BorderBox.X + dx, fragment.BorderBox.Y + dy, fragment.BorderBox.Width, fragment.BorderBox.Height),
                        ContentBox = new Rect(fragment.ContentBox.X + dx, fragment.ContentBox.Y + dy, fragment.ContentBox.Width, fragment.ContentBox.Height)
                    });
            }
            return (borderBox, fragments);
        }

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
                    foreach (var sub in ib.Fragments)
                        fragments.Add(sub with
                        {
                            BorderBox = new Rect(sub.BorderBox.X + dx, sub.BorderBox.Y + dy, sub.BorderBox.Width, sub.BorderBox.Height),
                            ContentBox = new Rect(sub.ContentBox.X + dx, sub.ContentBox.Y + dy, sub.ContentBox.Width, sub.ContentBox.Height)
                        });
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
