using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

/// <summary>One painted unit in paint order: a block box's rects, or one inline fragment (a word or an inline-block).
/// Text fragments also carry their resolved font size and color, since text nodes have no computed style of their own.</summary>
public sealed record Fragment(string BoxId, string? SourceNodeId, Rect BorderBox, Rect ContentBox, string? Text, double FontSize = 0, string? Color = null, string? FontFamily = null, int FontWeight = 400, bool FontItalic = false, int SourceOffset = -1, double GlyphOffsetX = 0, bool HitTestTransparent = false, Rect? PaddingBox = null, string? MarkerText = null, ListMarkerGlyph MarkerGlyph = ListMarkerGlyph.None, IReadOnlyList<string>? SplitUnionFor = null, double LetterSpacing = 0, double WordSpacing = 0);

/// <summary>One word fragment of a laid-out line, with its final placed rect and the face it was measured with.
/// Line fragments are listed in VISUAL order (left to right as displayed); SourceOffset is the fragment's
/// character offset within its source text node and BidiLevel its resolved embedding level, so the mapping
/// back to the logical-order document is preserved for debugging, selection and hit testing. GlyphOffsetX
/// is where the glyphs start inside Rect (an RTL word's trailing space sits at its left edge).</summary>
public sealed record LayoutLineFragment(string? SourceNodeId, string Text, Rect Rect, double FontSize, string? FontFamily, int FontWeight, bool FontItalic, int SourceOffset = -1, int BidiLevel = 0, double GlyphOffsetX = 0, double TrailingHang = 0);

/// <summary>One line of a text run: final content bounds (the union of its word
/// fragments), the baseline, the available interval the line was broken
/// against, and its word fragments in order. Recorded for block-flow runs,
/// including runs inside positioned subtrees; text inside flex/grid/table
/// items and inline-blocks is not recorded in v1. The block that owns the
/// run is identified by BlockSourceNodeId when the run sits directly in
/// block flow.</summary>
public sealed record LayoutLine(string? BlockSourceNodeId, int Index, Rect Bounds, double Baseline, double AvailableLeft, double AvailableRight, IReadOnlyList<LayoutLineFragment> Fragments)
{
    /// <summary>The line's words joined by single spaces (an approximation for scripts whose words are not space-separated).</summary>
    public string Text => string.Join(" ", Fragments.Select(f => f.Text));
    /// <summary>Width available to this line when the break decision was made.</summary>
    public double AvailableWidth => AvailableRight - AvailableLeft;
}

/// <summary>The laid-out document: fragments in paint order (parents before descendants, later paints on top).</summary>
public sealed record LayoutResult(IReadOnlyList<Fragment> Fragments, double ContentHeight, IReadOnlyList<string> Diagnostics)
{
    /// <summary>Line-level detail for text runs (see LayoutLine), in layout order.</summary>
    public IReadOnlyList<LayoutLine> Lines { get; init; } = [];

    /// <summary>The SCROLLABLE overflow rect (scrolling programme
    /// Report 5, WS3 — the advisor's three-bounds separation): the
    /// union of the fragments' border boxes and the root box, in
    /// document coordinates. This is the bound that sizes scroll
    /// ranges. It is computed from LAYOUT boxes only — ink overflow
    /// (box shadows, outlines, glyph overhang) is a paint-time
    /// phenomenon, lives in no fragment, and must NOT enlarge the
    /// scroll range; the painter's culling bounds are the separate
    /// visual/ink bound. Layout bounds (the third bound) stay the
    /// per-fragment BorderBox/ContentBox geometry itself. A default
    /// (empty) rect means the producer did not compute overflow;
    /// consumers then fall back to ContentHeight and the viewport
    /// width, as before this field existed.</summary>
    public Rect ScrollableOverflow { get; init; }

    /// <summary>The scrollable overflow WITHOUT the root-overflow
    /// clamp (scrolling programme, Report 7, WS3): the full extent
    /// content reaches - transformed bounds counted, clipped
    /// descendants trapped - including what a root
    /// overflow-x/y:hidden removes from the USER scroll range.
    /// Programmatic scrolling addresses this extent; the user range
    /// (ScrollableOverflow) respects the root clamp. Equals
    /// ScrollableOverflow when the root does not clamp. A default
    /// (empty) rect means the producer did not compute it.</summary>
    public Rect UnrestrictedScrollableOverflow { get; init; }
    /// <summary>Deepest fragment under the point, scanning paint order from the top.
    /// Hit-transparent fragments (table structure boxes) are skipped: a point over a
    /// row lands on the cell under it, or on the table where no cell covers it.</summary>
    public Fragment? HitTest(double x, double y)
    {
        for (int i = Fragments.Count - 1; i >= 0; i--)
        {
            if (Fragments[i].HitTestTransparent) continue;
            var r = Fragments[i].BorderBox;
            if (x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height) return Fragments[i];
        }
        return null;
    }
}

/// <summary>
/// Orchestrates the formatting primitives over a generated box tree: block containers
/// stack in-flow children with margin collapse while floats are placed through
/// FloatFormatting and shorten subsequent line boxes; inline runs go through
/// InlineFormatting; flex containers resolve their main axis through FlexFormatting;
/// grid containers size explicit tracks through GridFormatting; absolutely
/// positioned boxes are resolved through PositionedFormatting against the padding
/// box of their nearest positioned ancestor (or the initial containing block), and
/// every box produces fragments in paint order.
/// Limits, each reported as a diagnostic when met: percentage heights are treated
/// as auto except for positioned offsets; reverse flex directions lay out in source order; border-collapse is
/// treated as the separated model; floats do not contribute to their container's height and
/// line boxes inside a later block sibling do not shorten around an ancestor's
/// floats. Text is split into word fragments (whitespace collapsed), so every word
/// boundary is a legal line break.
/// </summary>
public static class DocumentLayout
{
    public sealed record PrefixResult(IReadOnlyList<Fragment> Fragments, double StopY, string LastCompletedBlockId);
    public sealed class PrefixBailException(string boxId, double y, string reason) : Exception(reason)
    {
        public string BoxId { get; } = boxId;
        public double Y { get; } = y;
    }

    // The caller must prove that the box tree has no backwards or
    // cross-boundary dependencies before invoking this operation.
    public static PrefixResult? LayoutPrefix(GeneratedBoxes boxes, IReadOnlyDictionary<string, ComputedStyle> styles,
        double viewportWidth, double viewportHeight, double stopAfterY, ITextMeasurer measurer,
        IBidiResolver? bidi = null, bool quirksMode = false, string? bodySourceNodeId = null,
        IReadOnlyDictionary<string, string>? unsafeBoxes = null)
    {
        ArgumentNullException.ThrowIfNull(boxes); ArgumentNullException.ThrowIfNull(styles); ArgumentNullException.ThrowIfNull(measurer);
        if (!double.IsFinite(viewportWidth) || viewportWidth < 0 || !double.IsFinite(viewportHeight) || viewportHeight < 0
            || !double.IsFinite(stopAfterY) || stopAfterY < viewportHeight) throw new ArgumentException("Invalid prefix viewport or stop position.");
        if (boxes.RootId is null || !boxes.Document.TryGet(boxes.RootId, out var root) || root is null) return null;
        var engine = new Engine(styles, measurer, _ => { }, viewportWidth, viewportHeight, bidi)
        {
            RootBoxId = root.Id, RootFontSize = RootFontSizeOf(styles, root, viewportWidth, viewportHeight),
            QuirksMode = quirksMode, BodySourceNodeId = bodySourceNodeId, PrefixStopAfterY = stopAfterY,
            PrefixUnsafeBoxes = unsafeBoxes
        };
        double rootX = 0, rootWidth = viewportWidth;
        if (root.Value.SourceNodeId is { } id && styles.TryGetValue(id, out var rootStyle)
            && rootStyle.Get("scrollbar-gutter") is { } raw && raw.Contains("stable", StringComparison.OrdinalIgnoreCase))
        {
            rootWidth = Math.Max(0, viewportWidth - 15);
            if (raw.Contains("both-edges", StringComparison.OrdinalIgnoreCase)) { rootX = 15; rootWidth = Math.Max(0, viewportWidth - 30); }
        }
        var laid = engine.LayoutBox(root, rootX, 0, rootWidth, 16, new Engine.PositionedScope(), null, cbHeight: viewportHeight);
        if (engine.PrefixLastBlockId is not { } last) return null;
        IReadOnlyList<Fragment> fragments = laid.OffsetX != 0 || laid.OffsetY != 0
            ? Engine.Translate(laid.Fragments, laid.OffsetX, laid.OffsetY) : laid.Fragments;
        return new(fragments, engine.PrefixStopY, last);
    }

    public static LayoutResult Layout(GeneratedBoxes boxes, IReadOnlyDictionary<string, ComputedStyle> styles, double viewportWidth, ITextMeasurer measurer) =>
        Layout(boxes, styles, viewportWidth, 768, measurer);

    public static LayoutResult Layout(GeneratedBoxes boxes, IReadOnlyDictionary<string, ComputedStyle> styles, double viewportWidth, double viewportHeight, ITextMeasurer measurer, IBidiResolver? bidi = null, bool quirksMode = false, string? bodySourceNodeId = null)
    {
        ArgumentNullException.ThrowIfNull(boxes); ArgumentNullException.ThrowIfNull(styles); ArgumentNullException.ThrowIfNull(measurer);
        if (!double.IsFinite(viewportWidth) || viewportWidth < 0) throw new ArgumentException("Invalid viewport width.");
        if (!double.IsFinite(viewportHeight) || viewportHeight < 0) throw new ArgumentException("Invalid viewport height.");
        var diagnostics = new List<string>(boxes.Diagnostics);
        var noted = new HashSet<string>(StringComparer.Ordinal);
        void Note(string message) { if (noted.Add(message)) diagnostics.Add(message); }
        if (boxes.RootId is null || !boxes.Document.TryGet(boxes.RootId, out var root) || root is null)
            return new([], 0, diagnostics);
        var profile = LayoutProfile.Enabled ? new ProfileRun() : null;
        var engine = new Engine(styles, profile is null ? measurer : new ProfilingMeasurer(measurer, profile), Note, viewportWidth, viewportHeight, bidi) { RootBoxId = root.Id, RootFontSize = RootFontSizeOf(styles, root, viewportWidth, viewportHeight), Profile = profile, QuirksMode = quirksMode, BodySourceNodeId = bodySourceNodeId };
        var scope = new Engine.PositionedScope();
        // Scrollbar gutter (CSS Overflow 3): scrollbar-gutter:
        // stable on the root element reserves the classic
        // scrollbar's width inside the initial containing block,
        // so the root's in-flow layout runs at viewport - 15
        // while vw units and media queries keep the full viewport
        // width. Chrome 158 measured at a 1280 viewport: a
        // width:100% block reads 1265 under stable, 100vw still
        // reads 1280, a (min-width:1270px) query still matches,
        // and plain overflow without the property reserves
        // nothing. both-edges reserves the gutter on both sides.
        // The engine keeps the full viewport for unit resolution;
        // only the root's layout call narrows (section 254).
        double rootX = 0, rootWidth = viewportWidth;
        if (root.Value.SourceNodeId is { } gutterId && styles.TryGetValue(gutterId, out var rootStyle)
            && rootStyle.Get("scrollbar-gutter") is { } gutterRaw)
        {
            var gutter = gutterRaw.Trim().ToLowerInvariant();
            if (gutter.Contains("stable"))
            {
                rootWidth = Math.Max(0, viewportWidth - 15);
                if (gutter.Contains("both-edges")) { rootX = 15; rootWidth = Math.Max(0, viewportWidth - 30); }
            }
        }
        var laid = engine.LayoutBox(root, rootX, 0, rootWidth, 16, scope, null, cbHeight: viewportHeight);
        var fragments = laid.Fragments;
        var lines = laid.Lines;
        if (laid.OffsetX != 0 || laid.OffsetY != 0)
        {
            fragments = Engine.Translate(fragments, laid.OffsetX, laid.OffsetY);
            lines = [.. lines.Select(l => Engine.TranslateLine(l, laid.OffsetX, laid.OffsetY))];
        }
        // The initial containing block is the VIEWPORT (CSS 2.1
        // 10.1): fixed and root-anchored absolute boxes resolve
        // their insets and percentage heights against it. It was
        // sized by the root's laid-out content height, so every
        // ICB-anchored construct (an app shell's fixed drawer
        // with top/bottom -120px, an absolute inset-0 overlay,
        // min-height:100% on the root app element) resolved
        // against the document's content height -- near zero on
        // an app-shell page whose content is out of flow --
        // instead of the viewport.
        var initial = new Rect(0, 0, viewportWidth, viewportHeight);
        var (positionedFragments, positionedLines) = engine.ResolvePositioned(scope, initial, initial: true);
        fragments = [.. fragments, .. positionedFragments];
        lines = [.. lines, .. positionedLines];
        // Scrollable overflow (Report 5, WS3; corrected in Report
        // 7, WS3): the union of the fragments' ADJUSTED border boxes
        // with the root box - adjusted per fragment for the
        // transformed bounds it paints at and for the clipping
        // ancestors that trap its overflow (see
        // Engine.ComputeScrollableOverflow). Border boxes only, as
        // before: ink overflow never reaches a fragment, so shadows
        // and outlines cannot enlarge the scroll range through
        // either rect.
        var overflowWatch = profile is null ? null : System.Diagnostics.Stopwatch.StartNew();
        var (scrollableOverflow, unrestrictedOverflow) = engine.ComputeScrollableOverflow(boxes, fragments, laid.BorderBox);
        if (profile is not null)
        {
            profile.OverflowTicks = overflowWatch!.ElapsedTicks;
            LayoutProfile.AddReport(profile.Format(fragments.Count));
        }
        fragments = ApplyStackingOrder(boxes, styles, fragments);
        return new(fragments, laid.BorderBox.Y + laid.BorderBox.Height, diagnostics) { Lines = lines, ScrollableOverflow = scrollableOverflow, UnrestrictedScrollableOverflow = unrestrictedOverflow };
    }

    /// <summary>Stacking order for the finished fragment list
    /// (CSS 2.1 Appendix E, positioned layers): layout emits in-flow
    /// fragments in tree order and appends out-of-flow positioned
    /// fragments after them, so without this pass a positioned
    /// element's z-index never affects paint -- an in-flow
    /// position:relative z-index:2 control painted UNDER a later
    /// position:absolute z-index:auto label that CSS orders beneath
    /// it (archives.gov's search label overstruck its input;
    /// render-fixes tranche 2026-12-13, cluster B). Each fragment's
    /// key is the sequence of layer steps along its box's ancestor
    /// chain, root first: negative z-index (0,z), in-flow (1,0),
    /// positioned z-index auto/0 (2,0), positive z-index (3,z).
    /// Comparing keys lexicographically reproduces the recursive
    /// stacking-context walk for elements that create contexts by
    /// position + z-index; the sort is stable, so equal keys keep
    /// emission (tree) order. A static flex or grid item with an
    /// integer z-index steps by that z-index (z-index applies to
    /// flex/grid items regardless of position). Named remainder:
    /// contexts created by opacity, transforms or filters do not
    /// trap in this key (the paint layer's effect groups still
    /// apply per fragment). A document with no positioned z-index
    /// anywhere keeps its exact emission order.</summary>
    private static List<Fragment> ApplyStackingOrder(GeneratedBoxes boxes, IReadOnlyDictionary<string, ComputedStyle> styles, List<Fragment> fragments)
    {
        var keys = new Dictionary<string, (int Layer, int Z)[]>(StringComparer.Ordinal);
        Dictionary<string, TreeDocument<BoxData>.Node>? bySource = null;
        bool anyStacked = false;
        TreeDocument<BoxData>.Node? ResolveBox(Fragment fragment)
        {
            if (boxes.Document.TryGet(fragment.BoxId, out var node) && node is not null) return node;
            // Inline-run fragments carry a synthetic BoxId of the form
            // "<box id>#<run>" (word fragments are "box14#0"); the run
            // belongs to the named box, so strip the suffix. A key
            // built from an unresolved id would be EMPTY and sort the
            // fragment before the root element itself -- the root
            // background then paints over the run (the section 236
            // v8 regression: a plain visible text vanished under the
            // page background whenever any positioned element
            // activated this pass).
            int hash = fragment.BoxId.IndexOf('#');
            if (hash > 0 && boxes.Document.TryGet(fragment.BoxId[..hash], out node) && node is not null) return node;
            if (fragment.SourceNodeId is { } sourceId)
            {
                bySource ??= BuildSourceMap(boxes);
                if (bySource.TryGetValue(sourceId, out node)) return node;
            }
            return null;
        }
        (int Layer, int Z)[] KeyOf(Fragment fragment)
        {
            if (keys.TryGetValue(fragment.BoxId, out var hit)) return hit;
            var steps = new List<(int Layer, int Z)>();
            var kinds = new List<StepKind>();
            if (ResolveBox(fragment) is { } node)
            {
                var chain = new List<TreeDocument<BoxData>.Node>();
                for (var n = node; n is not null; n = n.Parent) chain.Add(n);
                ComputedStyle? parentElementStyle = null;
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    var step = StackStep(styles, chain[i], parentElementStyle);
                    if (step.Layer != 1) anyStacked = true;
                    steps.Add(step);
                    kinds.Add(StepKindOf(styles, chain[i], parentElementStyle));
                    // The next (deeper) box's parent element is the
                    // nearest ancestor box that carries a source id;
                    // anonymous boxes pass their element through.
                    if (chain[i].Value.SourceNodeId is { } ancestorId
                        && styles.TryGetValue(ancestorId, out var ancestorStyle))
                        parentElementStyle = ancestorStyle;
                }
                HoistParticipants(steps, kinds);
            }
            // An unresolved fragment keeps a root-level in-flow key:
            // it must never sort before the root element's own box.
            var key = steps.Count > 0 ? steps.ToArray() : [(1, 0)];
            keys[fragment.BoxId] = key;
            return key;
        }
        var decorated = new (Fragment Fragment, (int Layer, int Z)[] Key, int Index)[fragments.Count];
        for (int i = 0; i < fragments.Count; i++) decorated[i] = (fragments[i], KeyOf(fragments[i]), i);
        if (!anyStacked) return fragments;
        Array.Sort(decorated, (a, b) =>
        {
            var c = CompareStackKeys(a.Key, b.Key);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        });
        return [.. decorated.Select(d => d.Fragment)];
    }

    private static Dictionary<string, TreeDocument<BoxData>.Node> BuildSourceMap(GeneratedBoxes boxes)
    {
        var map = new Dictionary<string, TreeDocument<BoxData>.Node>(StringComparer.Ordinal);
        foreach (var node in boxes.All)
            if (node.Value.SourceNodeId is { } id && !map.ContainsKey(id)) map[id] = node;
        return map;
    }

    private static (int Layer, int Z) StackStep(IReadOnlyDictionary<string, ComputedStyle> styles, TreeDocument<BoxData>.Node box, ComputedStyle? parentStyle)
    {
        if (box.Value.SourceNodeId is not { } id || !styles.TryGetValue(id, out var style)) return (1, 0);
        var position = style.Get("position") ?? "static";
        var raw = style.Get("z-index");
        int? z = raw is not null && int.TryParse(raw.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        if (position is "static")
        {
            // z-index also applies to flex and grid items whose
            // position is static (Flexbox section 9.7, Grid section
            // 10.2): such an item paints in the z-index layers as if
            // positioned. NASA's hero overlay is exactly this: an
            // unpositioned z-index:400 flex item inside an absolute
            // z-auto foreground wrapper must paint above the
            // slide's absolute background image (render-fixes
            // batch 2, cluster K2).
            var parentDisplay = parentStyle?.Get("display");
            if (z is { } itemZ && parentDisplay is "flex" or "inline-flex" or "grid" or "inline-grid")
                return itemZ < 0 ? (0, itemZ) : itemZ > 0 ? (3, itemZ) : (2, 0);
            return (1, 0);
        }
        if (z is { } zz)
            return zz < 0 ? (0, zz) : zz > 0 ? (3, zz) : (2, 0);
        return (2, 0);
    }

    /// <summary>How one box on a fragment's ancestor chain takes part
    /// in stacking: a Participant carries an integer z-index into its
    /// nearest ancestor stacking context (positioned with z-index, or
    /// a flex/grid item with z-index); a Transparent box is positioned
    /// with z-index:auto and forms no context; anything else is
    /// in-flow.</summary>
    private enum StepKind { InFlow, Transparent, Participant }

    private static StepKind StepKindOf(IReadOnlyDictionary<string, ComputedStyle> styles, TreeDocument<BoxData>.Node box, ComputedStyle? parentStyle)
    {
        if (box.Value.SourceNodeId is not { } id || !styles.TryGetValue(id, out var style)) return StepKind.InFlow;
        var raw = style.Get("z-index");
        bool hasZ = raw is not null && int.TryParse(raw.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _);
        if (!hasZ) return (style.Get("position") ?? "static") is "static" ? StepKind.InFlow : StepKind.Transparent;
        if ((style.Get("position") ?? "static") is not "static") return StepKind.Participant;
        var parentDisplay = parentStyle?.Get("display");
        return parentDisplay is "flex" or "inline-flex" or "grid" or "inline-grid" ? StepKind.Participant : StepKind.InFlow;
    }

    /// <summary>A positioned z-index:auto ancestor forms no stacking
    /// context, and neither does a static one, so a participating
    /// descendant (integer z-index) is ordered directly in the
    /// ancestor context -- the transparent AND in-flow steps between
    /// the context root and the participant must not bury the
    /// participant's z under their (2,0) or (1,0). NASA's hero is
    /// the positioned case: the z-400 flex item sits inside an
    /// absolute z-auto wrapper, and the slide's z-200 scrim must
    /// sort under the headline. OSM's zoom stack is the static
    /// case: the z-1000 corners sit inside a static control
    /// container, and the z-200 tile pane (a direct child of the
    /// same context) must sort under them, not over. Within one
    /// context segment (the steps after a participant, or after the
    /// root), non-participant steps preceding a participant are
    /// dropped for this fragment's key; a segment with no
    /// participant keeps its steps unchanged, so in-flow content
    /// of a z-auto wrapper still paints with the wrapper and tree
    /// order still decides among plain in-flow fragments.</summary>
    private static void HoistParticipants(List<(int Layer, int Z)> steps, List<StepKind> kinds)
    {
        if (steps.Count != kinds.Count || steps.Count < 3) return;
        var kept = new List<(int Layer, int Z)>(steps.Count) { steps[0] };
        var buffered = new List<(int Layer, int Z)>();
        for (int i = 1; i < steps.Count; i++)
        {
            if (kinds[i] != StepKind.Participant) { buffered.Add(steps[i]); continue; }
            buffered.Clear();
            kept.Add(steps[i]);
        }
        kept.AddRange(buffered);
        steps.Clear();
        steps.AddRange(kept);
    }

    /// <summary>Stack-key comparison with participant tail-break:
    /// when one chain is a strict prefix of the other (every
    /// compared step ties), depth alone never decides. If the
    /// longer side's first extra step is a signed participant
    /// (negative/positive z-index), that participant's layer
    /// decides against the shorter side's in-flow continuation:
    /// a negative-z tail sorts first, a positive-z tail last.
    /// Otherwise the boxes share a phase and document order
    /// decides (the sort is stable, so return 0). NASA's hero
    /// controls were buried by the slide's absolute image
    /// because the old depth-longer rule sorted the longer
    /// image chain above the later wrapper; both are plain
    /// z-auto, so tree order must win.</summary>
    private static int CompareStackKeys((int Layer, int Z)[] a, (int Layer, int Z)[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            if (a[i].Layer != b[i].Layer) return a[i].Layer.CompareTo(b[i].Layer);
            if (a[i].Z != b[i].Z) return a[i].Z.CompareTo(b[i].Z);
        }
        if (a.Length == b.Length) return 0;
        bool longerIsA = a.Length > b.Length;
        var extra = longerIsA ? a[n] : b[n];
        int tailOrder = extra.Layer == 0 ? -1 : extra.Layer == 3 ? 1 : 0;
        if (tailOrder == 0) return 0;
        return longerIsA ? tailOrder : -tailOrder;
    }

    /// <summary>The profiling measurer (Report 7, WS4): counts and
    /// times every measurement the layout asks the host for, and
    /// how many DISTINCT (text, size, face) triples those calls
    /// reduce to - the repeated-measurement evidence. Delegates
    /// every call unchanged.</summary>
    /// <summary>The rem base for a layout: the root element's
    /// computed font size. The cascade has already baked the
    /// root's font-size to an absolute length (resolving the
    /// root's own rem against the initial value); resolving the
    /// stored string here against the initial 16 reproduces it
    /// for cascade-produced styles and gives raw-string producers
    /// the same root rule (CSS Values 4).</summary>
    private static double RootFontSizeOf(IReadOnlyDictionary<string, ComputedStyle> styles, TreeDocument<BoxData>.Node root, double viewportWidth, double viewportHeight)
    {
        if (root.Value.SourceNodeId is { } id && styles.TryGetValue(id, out var style) && style.Get("font-size") is { } raw)
            return CssFontSize.Resolve(raw, 16, 16, viewportWidth, viewportHeight) ?? 16;
        return 16;
    }

    private sealed class ProfilingMeasurer(ITextMeasurer inner, ProfileRun profile) : ITextMeasurer
    {
        public TextMeasure Measure(string text, double fontSize)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var result = inner.Measure(text, fontSize);
            profile.NoteMeasure($"{text}|{fontSize}|default-face", System.Diagnostics.Stopwatch.GetTimestamp() - start);
            return result;
        }

        public TextMeasure Measure(string text, double fontSize, FontFace face)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var result = inner.Measure(text, fontSize, face);
            profile.NoteMeasure($"{text}|{fontSize}|{face.Family}|{face.Weight}|{face.Italic}", System.Diagnostics.Stopwatch.GetTimestamp() - start);
            return result;
        }

        public IReadOnlyList<double>? ClusterAdvances(string text, double fontSize, FontFace face) =>
            inner.ClusterAdvances(text, fontSize, face);
    }

    internal sealed class Engine(IReadOnlyDictionary<string, ComputedStyle> styles, ITextMeasurer measurer, Action<string> note, double viewportWidth, double viewportHeight, IBidiResolver? bidi = null)
    {
        internal double? PrefixStopAfterY;
        internal string? PrefixLastBlockId;
        internal double PrefixStopY;
        internal IReadOnlyDictionary<string, string>? PrefixUnsafeBoxes;
        /// <summary>The document root's box id: the root never collapses
        /// margins through itself (there is no parent to receive them).</summary>
        internal string? RootBoxId;

        /// <summary>The document root's computed font size: the rem
        /// base for every length resolved in this layout. Set by
        /// Layout from the root's computed style; the initial value
        /// 16 when the root declares no font size.</summary>
        internal double RootFontSize = 16;

        /// <summary>The active layout-profile run, or null when
        /// profiling is off (Report 7, WS4).</summary>
        internal ProfileRun? Profile;

        /// <summary>Whether the document is in quirks mode, and the
        /// source node id of its body element: together they arm the
        /// quirks-mode root-chain margin rule (section 258). In a
        /// quirks document, a user-agent-origin margin in the body
        /// element's first-child top collapse chain contributes
        /// zero -- Chrome 158's measured behaviour: the chain is
        /// discarded, the body sits at the collapsed author part of
        /// the chain alone, and the UA margins do not reappear as
        /// inside gaps either. The bottom chain differs: a UA
        /// margin there counts normally when it collapses through
        /// the body, and is zeroed only when the body's own bottom
        /// border or padding keeps it inside (also measured). Both
        /// signals come from the host (DocumentLayout.Layout's
        /// parameters); with either absent the rule is inert.</summary>
        internal bool QuirksMode;
        internal string? BodySourceNodeId;

        private bool IsBodyBox(TreeDocument<BoxData>.Node node) =>
            BodySourceNodeId is not null && node.Value.SourceNodeId == BodySourceNodeId;
        /// <summary>UAX #9 rule L2: from the highest level in the line down to
        /// the lowest odd level, reverse every contiguous run of items at
        /// that level or higher. Returns item indices in visual (display,
        /// left-to-right) order. Cross-checked against ICU's own visual
        /// runs in the host's checks.</summary>
        internal static int[] VisualOrder(IReadOnlyList<byte> levels, byte paragraphLevel)
        {
            var order = new int[levels.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            if (levels.Count == 0) return order;
            int max = 0; int lowestOdd = int.MaxValue;
            foreach (var level in levels) { if (level > max) max = level; if (level % 2 == 1 && level < lowestOdd) lowestOdd = level; }
            if (lowestOdd == int.MaxValue) lowestOdd = paragraphLevel % 2 == 1 ? paragraphLevel : paragraphLevel + 1;
            for (int level = max; level >= lowestOdd; level--)
            {
                int i = 0;
                while (i < order.Length)
                {
                    if (levels[order[i]] < level) { i++; continue; }
                    int j = i; while (j < order.Length && levels[order[j]] >= level) j++;
                    Array.Reverse(order, i, j - i);
                    i = j;
                }
            }
            return order;
        }

        internal sealed class PositionedScope
        {
            public List<PendingPositioned> Items { get; } = [];
        }

        internal sealed record PendingPositioned(TreeDocument<BoxData>.Node Node, double StaticX, double StaticY, double ParentFontSize, bool Fixed);

        // Section 196 (speculative-layout state isolation): a
        // layout whose result is discarded -- a probe, a pure
        // measure, a superseded first attempt -- must not leave
        // its positioned registrations in the shared scope, or
        // ResolvePositioned lays each registered element out once
        // per attempt. RollbackScope drops everything a discarded
        // attempt appended (used where the attempt is the scope's
        // tail: the next attempt, or the kept one, registers
        // afresh). ReplaceScopeRange does the same for a discarded
        // layout whose registrations sit mid-list (a stretch
        // re-layout after later items already registered): the
        // range is removed, the replacement layout registers in
        // its place, and the tail that followed is restored after
        // it, so registration order is unchanged; it returns the
        // shift every later range's start moves by.
        private static void RollbackScope(PositionedScope scope, int mark)
        {
            if (scope.Items.Count > mark)
                scope.Items.RemoveRange(mark, scope.Items.Count - mark);
        }

        private static int ReplaceScopeRange(PositionedScope scope, int start, int count, Action relayout)
        {
            var tail = scope.Items.GetRange(start + count, scope.Items.Count - (start + count));
            scope.Items.RemoveRange(start, scope.Items.Count - start);
            relayout();
            int shift = scope.Items.Count - start - count;
            scope.Items.AddRange(tail);
            return shift;
        }

        /// <summary>Moves a range of positioned registrations by
        /// the same delta a laid-out subtree's fragments are
        /// translated by (section 215): a flex, grid or table item
        /// is laid out at the origin and translated into place,
        /// and its in-flow descendants' positioned registrations
        /// -- made against the shared scope during that origin
        /// layout -- must travel with it, or ResolvePositioned
        /// reads the static position in origin space (the section
        /// 196 finding: a no-inset abspos descendant of a flex
        /// item sat at the item's measure-origin, (0,50) against
        /// Chrome's (8,58)).</summary>
        private static void TranslateScopeRange(PositionedScope scope, int start, int count, double dx, double dy)
        {
            if (dx == 0 && dy == 0) return;
            for (int s = start; s < start + count && s < scope.Items.Count; s++)
                scope.Items[s] = scope.Items[s] with { StaticX = scope.Items[s].StaticX + dx, StaticY = scope.Items[s].StaticY + dy };
        }

        internal sealed record BoxLayout(Rect BorderBox, List<Fragment> Fragments, double OffsetX, double OffsetY)
        {
            public IReadOnlyList<LayoutLine> Lines { get; init; } = [];

            /// <summary>The box's baseline as an offset from its border
            /// box's top — the baseline of its last in-flow line box, for
            /// a box that has one and whose overflow is visible; null
            /// when the box has no baseline of its own (an inline-block
            /// then aligns on its bottom margin edge).</summary>
            public double? Baseline { get; init; }

            /// <summary>The box's FIRST in-flow line box's baseline, on
            /// the same terms as <see cref="Baseline"/> — flexbox
            /// baseline alignment uses the first baseline set, where
            /// inline layout uses the last.</summary>
            public double? FirstBaseline { get; init; }
        }

        internal static LayoutLine TranslateLine(LayoutLine line, double dx, double dy) => line with
        {
            Bounds = new Rect(line.Bounds.X + dx, line.Bounds.Y + dy, line.Bounds.Width, line.Bounds.Height),
            Baseline = line.Baseline + dy,
            AvailableLeft = line.AvailableLeft + dx,
            AvailableRight = line.AvailableRight + dx,
            Fragments = [.. line.Fragments.Select(f => f with { Rect = new Rect(f.Rect.X + dx, f.Rect.Y + dy, f.Rect.Width, f.Rect.Height) })],
        };

        public ComputedStyle? StyleOf(TreeDocument<BoxData>.Node box) =>
            box.Value.SourceNodeId is { } id && styles.TryGetValue(id, out var style) ? style : null;

        // ---- Scrollable overflow corrections (scrolling programme,
        // Report 7, WS3) ----
        // The Report 5 union took every fragment's border box at
        // face value, which the Report 6 section 112 measurements
        // showed diverging from the platform in three ways, each
        // corrected here - and only these three (this is not a
        // general overflow implementation):
        //   D1 transformed content: layout is transform-blind, so a
        //      translateX(2000px) box contributed its UNtransformed
        //      box and its painted extent (2,400) was unreachable by
        //      scrolling. Each fragment now contributes the AABB of
        //      its border box under its box's composed transform -
        //      the transform parser below mirrors the browser's
        //      paint-time composition semantics (same function set,
        //      same origin rules, same whole-value invalidation),
        //      composed over the box tree instead of the DOM and in
        //      double precision instead of Skia floats.
        //   D2 clipped descendants: overflow trapped by an
        //      applicable clipping ancestor (overflow hidden / clip
        //      / scroll / auto on either axis) now clamps at that
        //      ancestor's padding box instead of inflating the root
        //      range - the 2,000 px child of a 300 px
        //      overflow:hidden parent no longer produces a 2,008
        //      range. A clipping ancestor's padding box is taken
        //      under the ancestor's own composed transform (its
        //      AABB): exact for the common untransformed case, a
        //      recorded approximation when a clipping ancestor is
        //      itself transformed.
        //   D3 root overflow: the root element's effective
        //      overflow (its own, or the body's propagated to the
        //      viewport when the root's is visible) being hidden
        //      clamps the USER range (ScrollableOverflow) to the
        //      viewport strip per axis, while the UNRESTRICTED rect
        //      keeps the full extent for programmatic scrolling.
        //      The root (and a body whose overflow propagated) is
        //      therefore skipped by the D2 ancestor walk: its clip
        //      is the viewport, and its effect is exactly this
        //      clamp, not a padding-box trap.
        // The root box itself contributes untransformed, as before.

        internal (Rect User, Rect Unrestricted) ComputeScrollableOverflow(
            GeneratedBoxes boxes, IReadOnlyList<Fragment> fragments, Rect rootBox)
        {
            // Element border boxes: the first non-text fragment per
            // source node (paint order is parents-first, so the
            // first is the element's own box) - the same map the
            // browser's paint-time transform composition builds.
            var elementBox = new Dictionary<string, Rect>(StringComparer.Ordinal);
            foreach (var fragment in fragments)
                if (fragment.Text is null && fragment.SourceNodeId is { } id && !elementBox.ContainsKey(id))
                    elementBox[id] = fragment.BorderBox;
            var boxById = new Dictionary<string, TreeDocument<BoxData>.Node>(StringComparer.Ordinal);
            foreach (var node in boxes.All) boxById[node.Id] = node;
            boxes.Document.TryGet(boxes.RootId ?? "", out var rootNode);

            // Composed transforms over the box tree: composed =
            // ancestors' composed * own, own about the element's
            // transform-origin. Anonymous boxes carry no style and
            // pass the composition through.
            var composedMemo = new Dictionary<string, AffineTransform?>(StringComparer.Ordinal);
            AffineTransform? ComposedOf(TreeDocument<BoxData>.Node node)
            {
                if (composedMemo.TryGetValue(node.Id, out var cached)) return cached;
                AffineTransform? matrix = node.Parent is { } parent ? ComposedOf(parent) : null;
                var style = StyleOf(node);
                if (style is not null && HasTransformValue(style)
                    && node.Value.SourceNodeId is { } id && elementBox.TryGetValue(id, out var box)
                    && ParseTransformLocal(style.Get("transform"), box, TransformFontSize(style, RootFontSize), RootFontSize) is { } local)
                {
                    var origin = TransformOriginOf(style.Get("transform-origin"), box, TransformFontSize(style, RootFontSize), RootFontSize);
                    var own = new AffineTransform(1, 0, 0, 1, origin.X, origin.Y) * local
                        * new AffineTransform(1, 0, 0, 1, -origin.X, -origin.Y);
                    matrix = matrix is { } outer ? outer * own : own;
                }
                composedMemo[node.Id] = matrix;
                return matrix;
            }

            // The body box for the root-propagation rule: the first
            // styled, non-anonymous box under the root, in tree
            // order (the head's boxes are display:none-pruned by box
            // generation, so this is the body in practice).
            TreeDocument<BoxData>.Node? BodyBox()
            {
                if (rootNode is null) return null;
                TreeDocument<BoxData>.Node? found = null;
                void Visit(TreeDocument<BoxData>.Node node)
                {
                    foreach (var child in node.Children)
                    {
                        if (found is not null) return;
                        if (!child.Value.Anonymous && child.Value.SourceNodeId is not null && StyleOf(child) is not null) { found = child; return; }
                        Visit(child);
                    }
                }
                Visit(rootNode);
                return found;
            }
            var bodyBox = BodyBox();
            // When the root's own overflow on an axis is visible, the
            // body's propagates to the viewport: the body is then
            // not a D2 clipping ancestor on that axis either.
            bool RootAxisHidden(string property)
            {
                var rootStyle = rootNode is null ? null : StyleOf(rootNode);
                var own = rootStyle?.Get(property) ?? rootStyle?.Get("overflow");
                if (own is not null && !IsOverflowValue(own, "visible"))
                    return IsOverflowValue(own, "hidden");
                var propagated = bodyBox is null ? null : StyleOf(bodyBox)?.Get(property) ?? (bodyBox is null ? null : StyleOf(bodyBox)?.Get("overflow"));
                return propagated is not null && IsOverflowValue(propagated, "hidden");
            }
            bool BodyPropagates(string property)
            {
                var rootStyle = rootNode is null ? null : StyleOf(rootNode);
                var own = rootStyle?.Get(property) ?? rootStyle?.Get("overflow");
                return own is null || IsOverflowValue(own, "visible");
            }
            static bool IsOverflowValue(string raw, string value) =>
                raw.Trim().Equals(value, StringComparison.OrdinalIgnoreCase);

            Rect Adjusted(Fragment fragment)
            {
                var rect = fragment.BorderBox;
                if (!boxById.TryGetValue(fragment.BoxId, out var box)) return rect;
                if (ComposedOf(box) is { } composed) rect = VisualTransform.Bounds(rect, composed);
                for (var ancestor = box.Parent; ancestor is not null; ancestor = ancestor.Parent)
                {
                    if (ReferenceEquals(ancestor, rootNode)) continue; // D3 handles the root
                    var aStyle = StyleOf(ancestor);
                    if (aStyle is null || ancestor.Value.SourceNodeId is not { } aId
                        || !elementBox.TryGetValue(aId, out var aBorder)) continue;
                    var clipX = ClipsAxis(aStyle, "overflow-x") && !(ReferenceEquals(ancestor, bodyBox) && BodyPropagates("overflow-x"));
                    var clipY = ClipsAxis(aStyle, "overflow-y") && !(ReferenceEquals(ancestor, bodyBox) && BodyPropagates("overflow-y"));
                    if (!clipX && !clipY) continue;
                    var borders = Edges(aStyle, "border-width",
                        new CssLengthContext(TransformFontSize(aStyle, RootFontSize), RootFontSize, null, viewportWidth, viewportHeight));
                    var padding = new Rect(aBorder.X + borders.Left, aBorder.Y + borders.Top,
                        Math.Max(0, aBorder.Width - borders.Left - borders.Right),
                        Math.Max(0, aBorder.Height - borders.Top - borders.Bottom));
                    if (ComposedOf(ancestor) is { } aComposed) padding = VisualTransform.Bounds(padding, aComposed);
                    if (clipX) rect = ClampToRange(rect, padding, xAxis: true);
                    if (clipY) rect = ClampToRange(rect, padding, xAxis: false);
                }
                return rect;
            }
            static bool ClipsAxis(ComputedStyle style, string property)
            {
                var raw = (style.Get(property) ?? style.Get("overflow"))?.Trim().ToLowerInvariant();
                return raw is "hidden" or "clip" or "scroll" or "auto";
            }
            static Rect ClampToRange(Rect rect, Rect clip, bool xAxis)
            {
                if (xAxis)
                {
                    var left = Math.Max(rect.X, clip.X);
                    var right = Math.Min(rect.X + rect.Width, clip.X + clip.Width);
                    return new Rect(left, rect.Y, Math.Max(0, right - left), rect.Height);
                }
                var top = Math.Max(rect.Y, clip.Y);
                var bottom = Math.Min(rect.Y + rect.Height, clip.Y + clip.Height);
                return new Rect(rect.X, top, rect.Width, Math.Max(0, bottom - top));
            }

            double left = Math.Min(0, rootBox.X), top = Math.Min(0, rootBox.Y);
            double right = Math.Max(viewportWidth, rootBox.X + rootBox.Width);
            double bottom = rootBox.Y + rootBox.Height;
            foreach (var fragment in fragments)
            {
                var adjusted = Adjusted(fragment);
                if (adjusted.X < left) left = adjusted.X;
                if (adjusted.Y < top) top = adjusted.Y;
                if (adjusted.X + adjusted.Width > right) right = adjusted.X + adjusted.Width;
                if (adjusted.Y + adjusted.Height > bottom) bottom = adjusted.Y + adjusted.Height;
            }
            var unrestricted = new Rect(left, top, right - left, bottom - top);
            var user = unrestricted;
            if (RootAxisHidden("overflow-x"))
                user = new Rect(user.X, user.Y, Math.Min(user.Width, viewportWidth), user.Height);
            if (RootAxisHidden("overflow-y"))
                user = new Rect(user.X, user.Y, user.Width, Math.Min(user.Height, viewportHeight));
            return (user, unrestricted);
        }

        // The transform parser: a port of the browser's paint-time
        // CssTransform semantics (supported function set, origin
        // rules, whole-value invalidation on any 3D or unknown
        // function) onto the engine's double-precision
        // AffineTransform. Kept deliberately parallel to the
        // original; the two implementations are the same contract
        // read at layout time (here) and at paint time (there).

        private static bool HasTransformValue(ComputedStyle style)
        {
            var raw = style.Get("transform");
            return raw is not null && !raw.Trim().Equals("none", StringComparison.OrdinalIgnoreCase);
        }

        private static double TransformFontSize(ComputedStyle style, double rootFontSize)
        {
            if (style.Get("font-size") is { } fs && CssCalc.TryParse(fs, out var calc))
                return calc.ResolveLength(new CssLengthContext(16, rootFontSize, null, 0, 0, OnGrid: false)) ?? 16;
            return 16;
        }

        private static (double X, double Y) TransformOriginOf(string? raw, Rect box, double fontSize, double rootFontSize)
        {
            (double Fraction, double? Length)? x = null, y = null;
            if (raw is not null)
            {
                foreach (var token in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    switch (token.ToLowerInvariant())
                    {
                        case "left": x ??= (0, null); break;
                        case "right": x ??= (1, null); break;
                        case "top": y ??= (0, null); break;
                        case "bottom": y ??= (1, null); break;
                        case "center":
                            if (x is null) x = (0.5, null); else y ??= (0.5, null);
                            break;
                        default:
                            (double, double?)? value = null;
                            if (token.EndsWith('%') && double.TryParse(token[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                                value = (pct / 100, null);
                            else if (CssCalc.TryParse(token, out var calc) && calc.ResolveLength(new CssLengthContext(fontSize, rootFontSize, null, 0, 0)) is { } len)
                                value = (0, len);
                            if (value is { } v)
                            {
                                if (x is null) x = v; else y ??= v;
                            }
                            break;
                    }
                }
            }
            var (fx, lx) = x ?? (0.5, null);
            var (fy, ly) = y ?? (0.5, null);
            return (box.X + (lx ?? fx * box.Width), box.Y + (ly ?? fy * box.Height));
        }

        private static AffineTransform? ParseTransformLocal(string? raw, Rect box, double fontSize, double rootFontSize)
        {
            if (raw is null) return null;
            var matrix = AffineTransform.Identity;
            int i = 0;
            bool any = false;
            while (i < raw.Length)
            {
                while (i < raw.Length && char.IsWhiteSpace(raw[i])) i++;
                if (i >= raw.Length) break;
                int nameStart = i;
                while (i < raw.Length && (char.IsLetter(raw[i]) || char.IsDigit(raw[i]) || raw[i] == '-')) i++;
                var name = raw[nameStart..i].ToLowerInvariant();
                if (name.Length == 0 || i >= raw.Length || raw[i] != '(') return null;
                int depth = 0, argStart = i + 1, j = i;
                for (; j < raw.Length; j++)
                {
                    if (raw[j] == '(') depth++;
                    else if (raw[j] == ')' && --depth == 0) break;
                }
                if (j >= raw.Length) return null;
                var args = raw[argStart..j].Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                i = j + 1;
                if (TransformStep(name, args, box, fontSize, rootFontSize) is not { } step) return null;
                matrix = matrix * step;
                any = true;
            }
            return any ? matrix : null;
        }

        private static AffineTransform? TransformStep(string name, string[] args, Rect box, double fontSize, double rootFontSize)
        {
            double LengthOf(string token, double percentBase)
            {
                if (token.EndsWith('%') && double.TryParse(token[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                    return pct / 100 * percentBase;
                if (CssCalc.TryParse(token, out var calc) && calc.ResolveLength(new CssLengthContext(fontSize, rootFontSize, null, 0, 0)) is { } value)
                    return value;
                return double.NaN;
            }
            double NumberOf(string token) => double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
            double AngleOf(string token)
            {
                token = token.Trim().ToLowerInvariant();
                (string Suffix, double Factor)[] units = [("deg", 1), ("grad", 0.9), ("rad", 180 / Math.PI), ("turn", 360)];
                foreach (var (suffix, factor) in units)
                    if (token.EndsWith(suffix, StringComparison.Ordinal)
                        && double.TryParse(token[..^suffix.Length], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
                        return value * factor;
                return double.NaN;
            }
            static AffineTransform? Valid(params double[] values) =>
                values.Any(double.IsNaN) ? null : new AffineTransform(values[0], values[1], values[2], values[3], values[4], values[5]);
            AffineTransform? Translate()
            {
                double tx = LengthOf(args[0], box.Width), ty = args.Length == 2 ? LengthOf(args[1], box.Height) : 0;
                return double.IsNaN(tx) || double.IsNaN(ty) ? null : new AffineTransform(1, 0, 0, 1, tx, ty);
            }
            AffineTransform? Rotate()
            {
                var degrees = AngleOf(args[0]);
                if (double.IsNaN(degrees)) return null;
                var radians = degrees * Math.PI / 180;
                var cos = Math.Cos(radians);
                var sin = Math.Sin(radians);
                return new AffineTransform(cos, sin, -sin, cos, 0, 0);
            }
            AffineTransform? SkewBoth()
            {
                double ax = AngleOf(args[0]), ay = args.Length == 2 ? AngleOf(args[1]) : 0;
                return double.IsNaN(ax) || double.IsNaN(ay) ? null
                    : new AffineTransform(1, Math.Tan(ay * Math.PI / 180), Math.Tan(ax * Math.PI / 180), 1, 0, 0);
            }
            return name switch
            {
                "matrix" when args.Length == 6 => Valid(NumberOf(args[0]), NumberOf(args[1]), NumberOf(args[2]), NumberOf(args[3]), NumberOf(args[4]), NumberOf(args[5])),
                "translate" when args.Length is 1 or 2 => Translate(),
                "translatex" when args.Length == 1 => Valid(1, 0, 0, 1, LengthOf(args[0], box.Width), 0),
                "translatey" when args.Length == 1 => Valid(1, 0, 0, 1, 0, LengthOf(args[0], box.Height)),
                "scale" when args.Length is 1 or 2 => Valid(NumberOf(args[0]), 0, 0, NumberOf(args.Length == 2 ? args[1] : args[0]), 0, 0),
                "scalex" when args.Length == 1 => Valid(NumberOf(args[0]), 0, 0, 1, 0, 0),
                "scaley" when args.Length == 1 => Valid(1, 0, 0, NumberOf(args[0]), 0, 0),
                "rotate" when args.Length == 1 => Rotate(),
                "skewx" when args.Length == 1 => double.IsNaN(AngleOf(args[0])) ? null : new AffineTransform(1, 0, Math.Tan(AngleOf(args[0]) * Math.PI / 180), 1, 0, 0),
                "skewy" when args.Length == 1 => double.IsNaN(AngleOf(args[0])) ? null : new AffineTransform(1, Math.Tan(AngleOf(args[0]) * Math.PI / 180), 0, 1, 0, 0),
                "skew" when args.Length is 1 or 2 => SkewBoth(),
                _ => null,
            };
        }

        /// <summary>The effective direction for a box's text: the CSS
        /// direction property (already inheritance-resolved by the cascade)
        /// wins, then the dir attribute BoxGeneration resolved through the
        /// DOM ancestors. Null means automatic (first strong character).</summary>
        private static string? DirectionOf(TreeDocument<BoxData>.Node box, ComputedStyle? style) =>
            style?.Get("direction") ?? box.Value.Direction;

        private static double? Length(ComputedStyle? style, string property, CssLengthContext context)
        {
            var raw = style?.Get(property);
            if (raw is null || raw == "auto") return null;
            try { return CssCalc.Parse(raw).ResolveLength(context); } catch (FormatException) { return null; }
        }

        /// <summary>The aspect ratio a box sizes by, and whether the
        /// style imposed it. The style's aspect-ratio wins when it
        /// states a ratio, except that 'auto && <ratio>' defers to
        /// the box's natural (intrinsic) ratio when it has one --
        /// the specified ratio is then only the fallback for a box
        /// with no natural ratio. A bare 'auto' states no ratio, so
        /// the natural ratio (if any) stands. The ratio is width
        /// over height. (CSS Sizing 4's preferred aspect ratio;
        /// cluster K1, section 176.)</summary>
        private static (double Ratio, bool FromStyle)? EffectiveAspectRatio(ComputedStyle? style, double? naturalRatio)
        {
            var raw = style?.Get("aspect-ratio");
            if (raw is not null)
            {
                bool hasAuto = false;
                var numbers = new List<double>();
                foreach (var token in raw.Replace('/', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (token.Equals("auto", StringComparison.OrdinalIgnoreCase)) { hasAuto = true; continue; }
                    if (double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)) numbers.Add(number);
                }
                double? specified = numbers.Count switch
                {
                    2 when numbers[0] > 0 && numbers[1] > 0 => numbers[0] / numbers[1],
                    1 when numbers[0] > 0 => numbers[0],
                    _ => null,
                };
                if (specified is { } sr)
                {
                    if (hasAuto && naturalRatio is { } autoNatural) return (autoNatural, false);
                    return (sr, true);
                }
            }
            return naturalRatio is { } nr ? (nr, false) : null;
        }

        private readonly Dictionary<(double FontSize, FontFace Face), double> chCache = new();
        private readonly Dictionary<(double FontSize, FontFace Face), double> exCache = new();

        /// <summary>A length context whose ch and ex units are
        /// measured: the advance of "0" and the x-height at the
        /// given font size and face, through the same measurer that
        /// lays the text out. Cached per font -- a layout resolves
        /// many lengths against few fonts. Contexts built without
        /// this helper carry no ch or ex size, and a ch or ex
        /// length there resolves to null (unset) rather than a
        /// wrong size.</summary>
        private CssLengthContext Ctx(double fontSize, FontFace face, double? percentBase, double vw, double vh)
        {
            if (!chCache.TryGetValue((fontSize, face), out var ch))
            {
                ch = measurer.Measure("0", fontSize, face).Size.Width;
                chCache[(fontSize, face)] = ch;
            }
            if (!exCache.TryGetValue((fontSize, face), out var ex))
            {
                ex = measurer.XHeight(fontSize, face) ?? 0;
                exCache[(fontSize, face)] = ex;
            }
            return new(fontSize, RootFontSize, percentBase, vw, vh, ch, ex);
        }

        private CssEdges<double> Edges(ComputedStyle? style, string name, CssLengthContext context)
        {
            CssEdges<double> result = new(0, 0, 0, 0);
            var shorthand = style?.Get(name);
            if (shorthand is not null)
            {
                try
                {
                    // Tolerant per-token parse: a token that is not a length
                    // (auto) contributes zero but must not poison the other
                    // sides — the classic case is "margin: -2.75em auto 0"
                    // on a centred replaced element.
                    var parsed = CssShorthand.ExpandEdges(CssShorthand.Tokenize(shorthand)
                        .Select(t => CssCalc.TryParse(t, out var len) ? len.ResolveLength(context) ?? 0 : 0).ToArray());
                    result = new(parsed.Top, parsed.Right, parsed.Bottom, parsed.Left);
                }
                catch (FormatException) { }
            }
            // The border group's per-side longhands sit the other way
            // round (border-top-width, not border-width-top).
            string Longhand(string side) => name switch
            {
                "border-width" => $"border-{side}-width",
                "border-style" => $"border-{side}-style",
                "border-color" => $"border-{side}-color",
                _ => $"{name}-{side}",
            };
            double Side(string side, double fallback) => Length(style, Longhand(side), context) ?? fallback;
            return new(Side("top", result.Top), Side("right", result.Right), Side("bottom", result.Bottom), Side("left", result.Left));
        }

        private double FontSize(ComputedStyle? style, double parentFontSize)
        {
            var raw = style?.Get("font-size");
            if (raw is null) return parentFontSize;
            return CssFontSize.Resolve(raw, parentFontSize, RootFontSize, viewportWidth, viewportHeight) ?? parentFontSize;
        }

        /// <summary>The face a style specifies, over the inherited face. Font
        /// properties are in the cascade's inherited set, so an element's own
        /// computed style usually carries the final values already; the
        /// inherited face covers text in boxes whose source has no style.</summary>
        private FontFace FaceOf(ComputedStyle? style, FontFace inherited)
        {
            if (style is null) return inherited;
            var weight = inherited.Weight;
            switch (style.Get("font-weight"))
            {
                case "normal": weight = 400; break;
                case "bold": weight = 700; break;
                case "bolder": weight = Math.Min(900, inherited.Weight + 300); break;
                case "lighter": weight = Math.Max(100, inherited.Weight - 300); break;
                case { } numeric when int.TryParse(numeric, out var parsed): weight = Math.Clamp(parsed, 1, 1000); break;
            }
            var italic = style.Get("font-style") switch
            {
                "italic" or "oblique" => true,
                "normal" => false,
                _ => inherited.Italic,
            };
            var letter = FontFace.ParseSpacing(style.Get("letter-spacing"), RootFontSize)
                ?? (inherited.LetterSpacingPx, inherited.LetterSpacingEm);
            var word = FontFace.ParseSpacing(style.Get("word-spacing"), RootFontSize)
                ?? (inherited.WordSpacingPx, inherited.WordSpacingEm);
            return new FontFace(style.Get("font-family") ?? inherited.Family, weight, italic,
                letter.Item1, letter.Item2, word.Item1, word.Item2);
        }

        private (double Row, double Column) Gaps(ComputedStyle? style, CssLengthContext context)
        {
            double row = 0, column = 0;
            var gap = style?.Get("gap");
            if (gap is not null)
            {
                var parts = CssShorthand.Tokenize(gap);
                try
                {
                    if (parts.Count >= 1) row = CssCalc.Parse(parts[0]).ResolveLength(context) ?? 0;
                    column = parts.Count >= 2 ? CssCalc.Parse(parts[1]).ResolveLength(context) ?? 0 : row;
                }
                catch (FormatException) { }
            }
            row = Length(style, "row-gap", context) ?? row;
            column = Length(style, "column-gap", context) ?? column;
            return (row, column);
        }

        internal static List<Fragment> Translate(List<Fragment> fragments, double dx, double dy) =>
            fragments.Select(f => f with
            {
                BorderBox = new Rect(f.BorderBox.X + dx, f.BorderBox.Y + dy, f.BorderBox.Width, f.BorderBox.Height),
                ContentBox = new Rect(f.ContentBox.X + dx, f.ContentBox.Y + dy, f.ContentBox.Width, f.ContentBox.Height),
                PaddingBox = f.PaddingBox is { } padBy ? new Rect(padBy.X + dx, padBy.Y + dy, padBy.Width, padBy.Height) : null
            }).ToList();

        /// <summary>UAX #14 characters before which no line break is
        /// allowed (a working subset: closing punctuation and
        /// brackets, sentence punctuation, percent, the no-break
        /// space, the zero width joiner, and combining marks). The
        /// shaped segment stream would otherwise offer a break at a
        /// text-node or element boundary that the standard forbids
        /// -- a link followed by a full stop is the recorded case
        /// (section 257).</summary>
        private static bool StartsWithNoBreakBefore(string s)
        {
            if (s.Length == 0) return false;
            char c = s[0];
            if (c is '.' or ',' or ';' or ':' or '!' or '?' or '%' or ')' or ']' or '}' or '\u00A0' or '\u200D'
                or '\u3001' or '\u3002' or '\uFF0C' or '\uFF0E' or '\uFF01' or '\uFF1F' or '\uFF1B' or '\uFF1A'
                or '\uFF09' or '\uFF3D' or '\uFF5D' or '\u3009' or '\u300B' or '\u300D' or '\u300F' or '\u3011' or '\u3015')
                return true;
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            return cat is System.Globalization.UnicodeCategory.NonSpacingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark
                or System.Globalization.UnicodeCategory.EnclosingMark;
        }

        /// <summary>UAX #14 characters after which no line break is
        /// allowed: opening brackets and quotes (the OP class).</summary>
        private static bool IsNoBreakAfterChar(char c) =>
            c is '(' or '[' or '{' or '\u00AB' or '\u201C' or '\u2018'
                or '\uFF08' or '\uFF3B' or '\uFF5B' or '\u3008' or '\u300A' or '\u300C' or '\u300E' or '\u3010' or '\u3014';

        /// <summary>Splits a word into line-breakable segments: each CJK
        /// character (Han, kana, Hangul, compatibility ideographs, and
        /// astral-plane characters as surrogate pairs) is its own segment;
        /// other runs stay whole. A v1 subset of UAX #14 — enough for CJK
        /// text to wrap the way it does in a full browser.</summary>
        private static IEnumerable<string> BreakableSegments(string part)
        {
            static bool IsCjk(char c) => c is >= '\u2E80' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' or >= '\uAC00' and <= '\uD7AF';
            int start = 0;
            for (int i = 0; i < part.Length; i++)
            {
                if (IsCjk(part[i]) || char.IsHighSurrogate(part[i]))
                {
                    if (i > start) yield return part[start..i];
                    int length = char.IsHighSurrogate(part[i]) && i + 1 < part.Length ? 2 : 1;
                    yield return part.Substring(i, length);
                    i += length - 1;
                    start = i + 1;
                }
            }
            if (start < part.Length) yield return part[start..];
        }

        /// <summary>Whether a side margin computes to auto: the longhand wins;
        /// otherwise the margin shorthand's token for that side.</summary>
        private static bool MarginAuto(ComputedStyle? style, string side)
        {
            if (style?.Get($"margin-{side}") is { } direct) return direct == "auto";
            var shorthand = style?.Get("margin");
            if (shorthand is null) return false;
            var parts = shorthand.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            // Shorthand token order is top, right, bottom, left;
            // the two-token form is [vertical, horizontal] and
            // the three-token form [top, horizontal, bottom]. (The
            // earlier switch answered for left/right only; flex
            // auto margins ask for every side, section 208.)
            return (parts.Length, side) switch
            {
                (1, _) => parts[0] == "auto",
                (2, "top" or "bottom") => parts[0] == "auto",
                (2, _) => parts[1] == "auto",
                (3, "top") => parts[0] == "auto",
                (3, "bottom") => parts[2] == "auto",
                (3, _) => parts[1] == "auto",
                (4, "top") => parts[0] == "auto",
                (4, "right") => parts[1] == "auto",
                (4, "bottom") => parts[2] == "auto",
                (4, "left") => parts[3] == "auto",
                _ => false
            };
        }

        /// <summary>Whether a run of inline-level children is only
        /// whitespace text: such a run between flex/grid items is
        /// not an item at all (item construction in both formatting
        /// contexts -- an anonymous item containing only whitespace
        /// is not rendered), so it must not attract gaps or take a
        /// track. Chrome drops it under white-space: pre and
        /// pre-wrap too (measured, section 209), so the drop is
        /// unconditional.</summary>
        private static bool IsWhitespaceOnlyRun(List<TreeDocument<BoxData>.Node> run) =>
            run.Count > 0 && run.All(n => n.Value.Text is { } t && string.IsNullOrWhiteSpace(t));

        /// <summary>Collect the ids of the forced-break elements
        /// anywhere inside a run's nodes (a break may be nested in
        /// an inline element), for the block loop's trailing-break
        /// continuation test.</summary>
        private static void CollectBreakIds(TreeDocument<BoxData>.Node node, HashSet<string> into)
        {
            if (node.Value.ForcedBreak) into.Add(node.Id);
            foreach (var child in node.Children) CollectBreakIds(child, into);
        }

        /// <summary>Whether a laid-out run's last line ends at a
        /// forced break: the break item is the last real fragment
        /// of the last raw line. Zero-width scaffolding fragments
        /// (gaps, position markers, inline edges) may trail it;
        /// any real content after it means the break was not
        /// line-final.</summary>
        private static bool RunEndsWithBreak(List<TreeDocument<BoxData>.Node> run, IReadOnlyList<InlineLine> rawLines)
        {
            if (rawLines.Count == 0) return false;
            var breakIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in run) CollectBreakIds(n, breakIds);
            if (breakIds.Count == 0) return false;
            var lastFrags = rawLines[^1].Fragments;
            for (int fi = lastFrags.Count - 1; fi >= 0; fi--)
            {
                var fid = lastFrags[fi];
                if (breakIds.Contains(fid)) return true;
                if (fid.StartsWith("gap#", StringComparison.Ordinal) || fid.EndsWith("#pos", StringComparison.Ordinal) || fid.EndsWith("#edgeL", StringComparison.Ordinal) || fid.EndsWith("#edgeR", StringComparison.Ordinal)) continue;
                return false;
            }
            return false;
        }

        private static ClearSide ClearOf(ComputedStyle? style) => style?.Get("clear") switch
        {
            "left" => ClearSide.Left,
            "right" => ClearSide.Right,
            "both" => ClearSide.Both,
            _ => ClearSide.None
        };

        /// <summary>The legacy -webkit-line-clamp combination on one
        /// element (section 203): display -webkit-box (or
        /// -webkit-inline-box) with -webkit-box-orient: vertical and a
        /// positive-integer -webkit-line-clamp. Anything less -- no box
        /// display, a horizontal or absent orient, clamp none / zero /
        /// unparseable -- is inert, as Chrome's fixtures pin: the
        /// clamp exists only as the whole combination. (overflow is
        /// NOT part of it: Chrome clamps with overflow visible too.)
        /// Returns the line count, or null when the combination is
        /// absent.</summary>
        private static int? OwnLineClamp(ComputedStyle? style)
        {
            if (style is null) return null;
            if (style.Get("display") is not ("-webkit-box" or "-webkit-inline-box")) return null;
            if (style.Get("-webkit-box-orient") != "vertical") return null;
            var raw = style.Get("-webkit-line-clamp");
            if (raw is null) return null;
            return int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 1 ? n : null;
        }

        private static bool IsPositionedOutOfFlow(ComputedStyle? style) => style?.Get("position") is "absolute" or "fixed";

        // ----- max-content -----

        private double InlineMaxWidth(TreeDocument<BoxData>.Node node, double parentFontSize, FontFace? parentFace = null)
            => InlineInfo(node, parentFontSize, parentFace).Width;

        /// <summary>An inline node's max-content width plus the boundary
        /// spaces at its edges: Lead/Trail are the advances of a collapsed
        /// space the node starts/ends with (0 when it does not), and
        /// Content says whether it contributes any non-space advance.
        /// A sequence of siblings joins with ONE space wherever a
        /// trailing space of the left node or a leading space of the
        /// right node exists — the same rule layout applies across
        /// text-node boundaries (see the pending-space flush in
        /// LayoutRun); measuring each node in isolation drops those
        /// spaces and under-measures the run.</summary>
        private (double Width, double Lead, double Trail, bool Content) InlineInfo(TreeDocument<BoxData>.Node node, double parentFontSize, FontFace? parentFace = null)
        {
            var style = StyleOf(node);
            var fontSize = FontSize(style, parentFontSize);
            var face = FaceOf(style, parentFace ?? FontFace.Default);
            if (node.Value.Text is { } text)
            {
                var parts = text.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries);
                double total = 0;
                for (int i = 0; i < parts.Length; i++) total += measurer.Measure(i + 1 < parts.Length ? parts[i] + " " : parts[i], fontSize, face).Size.Width;
                double space = parts.Length > 0 || text.Length > 0 ? measurer.Measure(" ", fontSize, face).Size.Width : 0;
                bool lead = text.Length > 0 && text[0] is ' ' or '\t' or '\r' or '\n' or '\f';
                bool trail = text.Length > 0 && text[^1] is ' ' or '\t' or '\r' or '\n' or '\f';
                return (total, lead ? space : 0, trail ? space : 0, parts.Length > 0);
            }
            if (node.Value.Kind == BoxKind.InlineBlock) return (MaxContentOuter(node, parentFontSize, parentFace), 0, 0, true);
            // A forced break (<br>) splits the run into segments; the
            // max-content contribution is the widest segment, not the sum.
            double segment = 0, widest = 0, pend = 0, segLead = 0, segTrail = 0;
            bool have = false, leadSet = false;
            foreach (var c in node.Children)
            {
                if (c.Value.ForcedBreak) { widest = Math.Max(widest, segment); segment = 0; have = false; pend = 0; continue; }
                if (c.Value.Text is null && IsPositionedOutOfFlow(StyleOf(c))) continue;
                // A hidden control is not content (see the matching
                // skip in MaxContentOuterCore): it must not act as a
                // boundary that un-trims the spaces around it.
                if (c.Value.Control == ControlKind.Hidden) continue;
                var info = InlineInfo(c, fontSize, face);
                if (!leadSet) { segLead = info.Lead; if (info.Content || info.Lead > 0) leadSet = true; }
                // A content-less child still contributes its own width
                // when it has one: an empty inline's padding and border
                // render, so they belong in the max-content size exactly
                // as InlineMinWidth counts them in the min-content size
                // (a padded-but-empty inline measured its extras in min
                // and dropped them here, so min exceeded max and the
                // IntrinsicWidths guard threw). Width-less content-less
                // nodes keep the old path: only their boundary spacing
                // joins the run.
                if (info.Content || info.Width > 0)
                {
                    if (have) segment += pend > 0 ? pend : info.Lead;
                    segment += info.Width; have = true; pend = info.Trail;
                }
                else if (pend == 0) pend = Math.Max(info.Lead, info.Trail);
            }
            segTrail = have ? pend : 0;
            if (!have) { segLead = pend; segTrail = pend; }
            // The inline box's OWN horizontal padding and border are
            // part of its intrinsic width: the child walk above sums
            // only the content, so a padded inline child (Wikipedia's
            // user-menu anchors, padding 0 4px) measured 8px narrower
            // than it laid out, and every flex ancestor's base size
            // and auto minimum inherited the deficit (render-fixes
            // tranche 2026-12-13, cluster D). MaxContentOuterCore
            // adds the same extras for block-level boxes; the inline
            // walk never did.
            return (Math.Max(widest, segment) + InlineOwnExtras(style, fontSize, face), segLead, segTrail, have);
        }

        /// <summary>An inline element's own horizontal padding plus
        /// border widths, resolved in an intrinsic-sizing context
        /// (percentages against the viewport, as MaxContentOuterCore
        /// resolves its extras).</summary>
        private double InlineOwnExtras(ComputedStyle? style, double fontSize, FontFace face)
        {
            if (style is null) return 0;
            var context = Ctx(fontSize, face, null, viewportWidth, viewportHeight);
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            return padding.Left + padding.Right + border.Left + border.Right;
        }

        /// <summary>Outer (margin-inclusive) max-content width of a box, approximating CSS max-content sizing.</summary>
        private double MaxContentOuter(TreeDocument<BoxData>.Node box, double parentFontSize, FontFace? parentFace = null)
        {
            if (Profile is null) return MaxContentOuterCore(box, parentFontSize, parentFace);
            Profile.EnterIntrinsic(maxContent: true);
            try { return MaxContentOuterCore(box, parentFontSize, parentFace); }
            finally { Profile.ExitIntrinsic(); }
        }

        /// <summary>The intrinsic width of a replaced element whose
        /// height is definite: the height transferred through the
        /// aspect ratio (the style's, else the intrinsic ratio of
        /// the replaced size), mirroring the used-layout transfer
        /// of section 176, expressed with Length() semantics (a
        /// content width under content-box sizing, a border width
        /// under border-box). Null when the element is not a
        /// replaced element with a usable ratio, or its height is
        /// not definite in this context (a percentage height
        /// against an indefinite base is not). Without it, the
        /// intrinsic measure took the raw replaced width: for a
        /// viewBox-only SVG the host's intrinsic size is the
        /// default object size fitted to the ratio (300 wide for
        /// the arXiv logo at height 39), which is not a content
        /// width, and the logo's flex link measured 300 where
        /// Chrome measures the transferred 86.7.</summary>
        private double? ReplacedTransferredWidth(TreeDocument<BoxData>.Node box, ComputedStyle? style, CssLengthContext context)
        {
            if (box.Value.ReplacedWidth is not { } rw || box.Value.ReplacedHeight is not { } rh || rw <= 0 || rh <= 0) return null;
            if (box.Value.Control is not null && box.Value.Control != ControlKind.ImageButton) return null;
            if (Length(style, "height", context) is not { } h) return null;
            if (EffectiveAspectRatio(style, rw / rh) is not { } eff) return null;
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            bool borderBox = style?.Get("box-sizing") == "border-box";
            double definiteH = borderBox ? Math.Max(0, h - padding.Top - padding.Bottom - border.Top - border.Bottom) : Math.Max(0, h);
            return borderBox
                ? (eff.FromStyle
                    ? (definiteH + padding.Top + padding.Bottom + border.Top + border.Bottom) * eff.Ratio
                    : definiteH * eff.Ratio + padding.Left + padding.Right + border.Left + border.Right)
                : definiteH * eff.Ratio;
        }

        private double MaxContentOuterCore(TreeDocument<BoxData>.Node box, double parentFontSize, FontFace? parentFace)
        {
            var style = StyleOf(box);
            var fontSize = FontSize(style, parentFontSize);
            // Anonymous boxes have no computed style: carry their inherited
            // face through intrinsic sizing just as the layout walk does.
            var face = FaceOf(style, parentFace ?? FontFace.Default);
            var context = Ctx(fontSize, face, null, viewportWidth, viewportHeight);
            var margin = Edges(style, "margin", context);
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            double extras = padding.Left + padding.Right + border.Left + border.Right;
            double borderWidth;
            // A button with child boxes measures by its content, not
            // by the host's label-derived metrics: the metrics are
            // the childless button's size, and a browser sizes a
            // button around what is actually inside it (an icon and
            // a label, not the label alone).
            // A table cell's width property is not the cell's
            // intrinsic width: the table algorithm consumes the
            // property itself (as the column's specified width, in
            // TableFormatting), and the cell measures by its
            // content -- the same exclusion LayoutBoxCore applies
            // when it lays a cell out. Reading it here made a
            // specified-width cell measure ITSELF at the specified
            // width (plus padding) whatever its content held, and
            // the distribution then grew that phantom (the HN
            // logo cell: 47.63 for a 24px column).
            double? specified = box.Value.Kind == BoxKind.TableCell ? null : Length(style, "width", context);
            bool fromMetrics = false;
            if (specified is null) specified = ReplacedTransferredWidth(box, style, context);
            if (specified is null && !(box.Value.Control == ControlKind.Button && box.Children.Count > 0))
            { specified = box.Value.ReplacedWidth; fromMetrics = box.Value.Control is not null; }
            // Under border-box sizing a specified width is the
            // border-box width, but the content box floors at zero:
            // when padding and border alone exceed the specified
            // width the border box grows to hold them, exactly as
            // the used-layout resolution in LayoutBoxCore computes
            // (there since section 222 for the layout path). The
            // intrinsic walks took the specified width at face
            // value, so a border-box inline-block whose padding
            // exceeded its width (width:12px, padding:0 8px)
            // measured 4 narrower than it laid out, and the
            // shrink-to-fit ancestors inherited the deficit: the
            // Slashdot nav item wrapped its own content inside its
            // measurement (section 270). The min/max-width clamps
            // below floor the same way.
            if (specified is { } w) borderWidth = fromMetrics
                ? (box.Value.ControlMetricsBorderBox ? Math.Max(0, w) : Math.Max(0, w) + extras)
                : style?.Get("box-sizing") == "border-box" ? Math.Max(Math.Max(0, w), extras) : Math.Max(0, w) + extras;
            else if (box.Value.Kind == BoxKind.Table && TableIntrinsicWidths(box, fontSize) is { } tableWidths)
            {
                // A table's max-content is its columns' measure,
                // not the generic child walk (section 212). Under
                // the collapsing model the table's own padding is
                // not part of the box (section 267): only the
                // border edges add to the grid's measure.
                borderWidth = tableWidths.MaxContent + (style?.Get("border-collapse") == "collapse" ? border.Left + border.Right : extras);
            }
            else
            {
                // A row flex container's max-content is the SUM of its
                // items along the main axis (plus gaps); other containers
                // take their widest block child or their inline sum.
                bool flexRow = box.Value.Kind == BoxKind.Flex && !(style?.Get("flex-direction")?.StartsWith("column", StringComparison.Ordinal) ?? false);
                double content = 0, inlineSum = 0, inlinePend = 0, floatRun = 0, inlineBeside = 0;
                bool inlineHave = false;
                int intrinsicChildren = 0;
                foreach (var child in box.Children)
                {
                    // A whitespace-only text child of a flex/grid
                    // container is not an item (section 209): it
                    // contributes nothing to the intrinsic size and
                    // does not count for the gap term below.
                    if (box.Value.Kind is BoxKind.Flex or BoxKind.Grid && child.Value.Text is { } wst && string.IsNullOrWhiteSpace(wst)) continue;
                    intrinsicChildren++;
                    if (child.Value.ForcedBreak) { content = Math.Max(content, Math.Max(inlineSum, floatRun + inlineBeside)); inlineSum = 0; floatRun = 0; inlineBeside = 0; inlineHave = false; inlinePend = 0; continue; }
                    // Out-of-flow children contribute nothing to
                    // intrinsic sizing: an absolutely positioned
                    // child is sized by its containing block, not
                    // by its parent, and must not widen the parent
                    // (the Vector dropdown: the header flex item
                    // measured its positioned panel's width
                    // instead of the in-flow button's).
                    if (child.Value.Text is null && IsPositionedOutOfFlow(StyleOf(child))) continue;
                    // Hidden controls (input type=hidden) keep a
                    // zero-sized box for the host's form enumeration,
                    // but they are display:none content: they
                    // contribute nothing to intrinsic sizing and,
                    // crucially, are not a content boundary -- the
                    // whitespace text around them collapses away
                    // exactly as layout's run collection already
                    // treats it (the Gutenberg donate form measured
                    // two phantom spaces wide, section 267).
                    if (child.Value.Control == ControlKind.Hidden) continue;
                    // Floated children line up side by side at the
                    // max-content width: a run of consecutive
                    // floats contributes its SUM, not its widest
                    // member (the Vector footer icons, section
                    // 227: a floated list of floated items
                    // measured 114 against Chrome's 224, and the
                    // items then wrapped inside the narrow list).
                    // Any in-flow non-float content ends the run.
                    // Flex and grid items do not float, so their
                    // containers skip the rule.
                    if (box.Value.Kind is not (BoxKind.Flex or BoxKind.Grid)
                        && child.Value.Text is null
                        && StyleOf(child)?.Get("float") is "left" or "right")
                    {
                        floatRun += MaxContentOuter(child, fontSize, face);
                        continue;
                    }
                    if (child.Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table)
                    {
                        content = Math.Max(content, floatRun + inlineBeside); floatRun = 0; inlineBeside = 0;
                        if (flexRow) inlineSum += MaxContentOuter(child, fontSize, face);
                        else content = Math.Max(content, MaxContentOuter(child, fontSize, face));
                    }
                    else if (flexRow) inlineSum += InlineMaxWidth(child, fontSize, face);
                    else
                    {
                        var info = InlineInfo(child, fontSize, face);
                        // Mirror of the InlineInfo child loop above: a
                        // content-less inline with its own width (empty
                        // padded/bordered box) contributes that width
                        // here too, so max stays above the min walk's
                        // own-extras floor instead of throwing.
                        if (info.Content || info.Width > 0)
                        {
                            // Inline content that follows a run of
                            // floats sits BESIDE the floats at the
                            // max-content width, so its contribution
                            // adds to the float run instead of
                            // competing with it; the run (with this
                            // beside-sum) is flushed by max at the
                            // next block-level child, forced break,
                            // or the end of the walk (section 257).
                            bool firstContent = !inlineHave;
                            double before = inlineSum;
                            if (inlineHave) inlineSum += inlinePend > 0 ? inlinePend : info.Lead;
                            inlineSum += info.Width; inlineHave = true; inlinePend = info.Trail;
                            // The first inline chunk after the floats
                            // also brings its leading space: trimmed at
                            // a block's own start line, but real width
                            // between the float and the text.
                            if (floatRun > 0) inlineBeside += inlineSum - before + (firstContent ? info.Lead : 0);
                        }
                        else if (inlinePend == 0) inlinePend = Math.Max(info.Lead, info.Trail);
                    }
                }
                if (flexRow && intrinsicChildren > 1) inlineSum += Gaps(style, context).Column * (intrinsicChildren - 1);
                content = Math.Max(content, floatRun + inlineBeside);
                borderWidth = Math.Max(content, inlineSum) + extras;
            }
            // min/max-width clamp the intrinsic result too: a box whose
            // content measures below its min-width sizes at the minimum.
            bool borderBox = style?.Get("box-sizing") == "border-box";
            if (Length(style, "max-width", context) is { } maxW) borderWidth = Math.Min(borderWidth, borderBox ? Math.Max(Math.Max(0, maxW), extras) : Math.Max(0, maxW) + extras);
            if (Length(style, "min-width", context) is { } minW) borderWidth = Math.Max(borderWidth, borderBox ? Math.Max(Math.Max(0, minW), extras) : Math.Max(0, minW) + extras);
            return borderWidth + margin.Left + margin.Right;
        }

        private double InlineMinWidth(TreeDocument<BoxData>.Node node, double parentFontSize, FontFace? parentFace = null, string? inheritedWhiteSpace = null)
        {
            var style = StyleOf(node);
            var fontSize = FontSize(style, parentFontSize);
            var face = FaceOf(style, parentFace ?? FontFace.Default);
            // The white-space in force decides whether soft wrap
            // opportunities exist at all: under nowrap (and pre,
            // whose source lines are unbreakable by construction)
            // the min-content contribution of text is its
            // max-content contribution -- there is nowhere to
            // break. Reading the longest word instead let a flex
            // item shrink below its unwrapped text and then wrap
            // it (the Wikipedia language panel's count, section
            // 230).
            var whiteSpace = style?.Get("white-space") ?? inheritedWhiteSpace;
            if (node.Value.Text is { } text)
            {
                if (whiteSpace is "nowrap" or "pre") return InlineInfo(node, parentFontSize, parentFace).Width;
                var parts = text.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries);
                return parts.Length == 0 ? 0 : parts.Max(p => measurer.Measure(p, fontSize, face).Size.Width);
            }
            if (node.Value.Kind == BoxKind.InlineBlock) return MinContentOuter(node, parentFontSize, whiteSpace, parentFace);
            // Under nowrap the children form one unbreakable run, so
            // their contributions sum (the element-level twin of the
            // text rule above, section 271: the Commons actions
            // cell's nowrap row of inline-blocks measured at its
            // widest item, 98, instead of its full 426, and the
            // table distribution starved the column below its
            // min-content). A forced break still ends the run
            // (nowrap only removes soft wrap opportunities), so
            // the sum restarts there and the longest segment
            // governs. Otherwise a break opportunity stands
            // between every pair and the widest unit governs.
            var eligible = node.Children.Where(c => c.Value.Control != ControlKind.Hidden && (c.Value.Text is not null || !IsPositionedOutOfFlow(StyleOf(c)))).ToList();
            // The element's own padding/border floor its min-content
            // exactly as in InlineInfo (cluster D): an unbreakable
            // padded inline box cannot shrink below content + extras.
            double own = InlineOwnExtras(style, fontSize, face);
            if (whiteSpace != "nowrap") return eligible.Select(c => InlineMinWidth(c, fontSize, face, whiteSpace)).DefaultIfEmpty(0).Max() + own;
            double longest = 0, segment = 0;
            bool any = false;
            foreach (var c in eligible)
            {
                if (c.Value.ForcedBreak) { longest = Math.Max(longest, segment); segment = 0; any = true; continue; }
                segment += InlineMinWidth(c, fontSize, face, whiteSpace);
                any = true;
            }
            return (any ? Math.Max(longest, segment) : 0) + own;
        }

        /// <summary>Outer (margin-inclusive) min-content width: the widest unbreakable unit, recursively.</summary>
        private double MinContentOuter(TreeDocument<BoxData>.Node box, double parentFontSize, string? inheritedWhiteSpace = null, FontFace? parentFace = null)
        {
            if (Profile is null) return MinContentOuterCore(box, parentFontSize, inheritedWhiteSpace, parentFace);
            Profile.EnterIntrinsic(maxContent: false);
            try { return MinContentOuterCore(box, parentFontSize, inheritedWhiteSpace, parentFace); }
            finally { Profile.ExitIntrinsic(); }
        }

        private double MinContentOuterCore(TreeDocument<BoxData>.Node box, double parentFontSize, string? inheritedWhiteSpace, FontFace? parentFace)
        {
            var style = StyleOf(box);
            // The white-space this box's content measures under:
            // its own when set, else the value threaded from the
            // intrinsic walk's entry (section 230).
            var effectiveWhiteSpace = style?.Get("white-space") ?? inheritedWhiteSpace;
            var fontSize = FontSize(style, parentFontSize);
            var face = FaceOf(style, parentFace ?? FontFace.Default);
            var context = Ctx(fontSize, face, null, viewportWidth, viewportHeight);
            var margin = Edges(style, "margin", context);
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            double extras = padding.Left + padding.Right + border.Left + border.Right;
            double borderWidth;
            // The max-content rule for buttons with child boxes
            // applies here too (see MaxContentOuterCore).
            // A table cell's width property is not the cell's
            // intrinsic width: the table algorithm consumes the
            // property itself (as the column's specified width, in
            // TableFormatting), and the cell measures by its
            // content -- the same exclusion LayoutBoxCore applies
            // when it lays a cell out. Reading it here made a
            // specified-width cell measure ITSELF at the specified
            // width (plus padding) whatever its content held, and
            // the distribution then grew that phantom (the HN
            // logo cell: 47.63 for a 24px column).
            double? specifiedMin = box.Value.Kind == BoxKind.TableCell ? null : Length(style, "width", context);
            bool fromMetricsMin = false;
            if (specifiedMin is null) specifiedMin = ReplacedTransferredWidth(box, style, context);
            if (specifiedMin is null && !(box.Value.Control == ControlKind.Button && box.Children.Count > 0))
            { specifiedMin = box.Value.ReplacedWidth; fromMetricsMin = box.Value.Control is not null; }
            if (specifiedMin is { } w) borderWidth = fromMetricsMin
                ? (box.Value.ControlMetricsBorderBox ? Math.Max(0, w) : Math.Max(0, w) + extras)
                : style?.Get("box-sizing") == "border-box" ? Math.Max(Math.Max(0, w), extras) : Math.Max(0, w) + extras;
            else if (box.Value.Kind == BoxKind.Table && TableIntrinsicWidths(box, fontSize) is { } tableWidthsMin)
            {
                // The min-content side of section 212's rule, with
                // section 267's collapsing-model padding exclusion.
                borderWidth = tableWidthsMin.MinContent + (style?.Get("border-collapse") == "collapse" ? border.Left + border.Right : extras);
            }
            else
            {
                bool flexRow = box.Value.Kind == BoxKind.Flex && !(style?.Get("flex-direction")?.StartsWith("column", StringComparison.Ordinal) ?? false);
                double content = 0;
                // Consecutive inline-level children form one inline
                // run: its min-content is the widest unbreakable
                // unit when soft breaks stand between the items,
                // and the whole run's width under nowrap, where no
                // break opportunity exists at all (section 271, as
                // in InlineMinWidth above).
                double inlineRun = 0;
                int intrinsicChildren = 0;
                foreach (var child in box.Children)
                {
                    // Section 209's whitespace rule, as in
                    // MaxContentOuterCore above.
                    if (box.Value.Kind is BoxKind.Flex or BoxKind.Grid && child.Value.Text is { } wst2 && string.IsNullOrWhiteSpace(wst2)) continue;
                    intrinsicChildren++;
                    // A forced break ends the current min-content
                    // run even under nowrap (nowrap only removes
                    // soft wrap opportunities): the min-content
                    // size is the longest forced-break segment.
                    // The max-content walk already flushes here;
                    // without the mirror the min side concatenated
                    // across the break and could exceed the max
                    // side (scanline census: a Wikipedia
                    // sister-projects item measured 217.7
                    // against a 148.4 max and threw).
                    if (child.Value.ForcedBreak) { content = Math.Max(content, inlineRun); inlineRun = 0; continue; }
                    if (child.Value.Text is null && IsPositionedOutOfFlow(StyleOf(child))) continue;
                    if (flexRow) content += child.Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table ? MinContentOuter(child, fontSize, effectiveWhiteSpace, face) : InlineMinWidth(child, fontSize, face, effectiveWhiteSpace);
                    else if (child.Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table)
                    {
                        content = Math.Max(content, Math.Max(inlineRun, MinContentOuter(child, fontSize, effectiveWhiteSpace, face)));
                        inlineRun = 0;
                    }
                    else
                    {
                        var itemMin = InlineMinWidth(child, fontSize, face, effectiveWhiteSpace);
                        inlineRun = effectiveWhiteSpace == "nowrap" ? inlineRun + itemMin : Math.Max(inlineRun, itemMin);
                    }
                }
                if (!flexRow) content = Math.Max(content, inlineRun);
                if (flexRow && intrinsicChildren > 1) content += Gaps(style, context).Column * (intrinsicChildren - 1);
                borderWidth = content + extras;
            }
            bool borderBox = style?.Get("box-sizing") == "border-box";
            if (Length(style, "max-width", context) is { } maxW) borderWidth = Math.Min(borderWidth, borderBox ? Math.Max(Math.Max(0, maxW), extras) : Math.Max(0, maxW) + extras);
            if (Length(style, "min-width", context) is { } minW) borderWidth = Math.Max(borderWidth, borderBox ? Math.Max(Math.Max(0, minW), extras) : Math.Max(0, minW) + extras);
            return borderWidth + margin.Left + margin.Right;
        }

        // ----- table -----

        /// <summary>A table's intrinsic content widths from the
        /// table algorithm itself (section 212): the grid is
        /// collected exactly as LayoutTableChildren collects it,
        /// each cell contributes the same intrinsic widths it
        /// contributes there, and TableFormatting distributes them
        /// across spans. The result is in track space; the edge
        /// border-spacing LayoutTableChildren adds to its used
        /// width is added here too. Null when the table has no
        /// grid, where the generic child walk stands. Before this,
        /// a table's shrink-to-fit width came from that walk --
        /// which reads rows and cells as inline content, summing
        /// rows that should stack, dropping cell padding and the
        /// spacing: the floated kernel #latest table measured
        /// 305.9 against the algorithm's own 205.</summary>
        // ----- collapsing borders (section 277) -----
        // Chrome's measured geometry is exactly the CSS 2.1
        // section 17.6.2 model reduced to what moves boxes: a
        // grid line's resolved width is 0 when any adjoining
        // border is hidden, else the widest adjoining non-none
        // border (style and source precedence choose which
        // border PAINTS, never how wide the line is); each cell's
        // border box carries half of each adjoining line, and
        // the table's border box ends at the outer lines' halves.

        private static string? ExpandEdgeToken(string shorthand, string side)
        {
            var parts = CssShorthand.Tokenize(shorthand);
            if (parts.Count == 0) return null;
            return side switch
            {
                "top" => parts[0],
                "right" => parts.Count > 1 ? parts[1] : parts[0],
                "bottom" => parts.Count > 2 ? parts[2] : parts[0],
                _ => parts.Count > 3 ? parts[3] : parts.Count > 1 ? parts[1] : parts[0],
            };
        }

        private static string? BorderStyleToken(ComputedStyle style, string side)
        {
            if (style.Get($"border-{side}-style") is { } longhand) return longhand;
            if (style.Get("border-style") is { } shorthand) return ExpandEdgeToken(shorthand, side);
            return null;
        }

        private static string? BorderWidthToken(ComputedStyle style, string side)
        {
            if (style.Get($"border-{side}-width") is { } longhand) return longhand;
            if (style.Get("border-width") is { } shorthand) return ExpandEdgeToken(shorthand, side);
            return null;
        }

        /// <summary>One side of a box's border for the collapsing
        /// resolution: the width that competes for its grid line
        /// (0 for a none style) and whether the style is hidden
        /// (a hidden border suppresses the whole line). The
        /// keyword widths resolve at their CSS values (thin 1,
        /// medium 3, thick 5).</summary>
        private (double Width, bool Hidden) BorderSideOf(TreeDocument<BoxData>.Node node, string side, CssLengthContext context)
        {
            var style = StyleOf(node);
            if (style is null) return (0, false);
            var styleValue = (BorderStyleToken(style, side) ?? "none").Trim().ToLowerInvariant();
            if (styleValue == "hidden") return (0, true);
            if (styleValue == "none") return (0, false);
            var edges = Edges(style, "border-width", context);
            double width = side switch
            {
                "top" => edges.Top,
                "right" => edges.Right,
                "bottom" => edges.Bottom,
                _ => edges.Left,
            };
            if (BorderWidthToken(style, side) is { } raw)
                width = raw.Trim().ToLowerInvariant() switch
                {
                    "thin" => 1,
                    "medium" => 3,
                    "thick" => 5,
                    _ => width,
                };
            return (Math.Max(0, width), false);
        }

        /// <summary>The resolved collapsing-border grid for one
        /// table: each cell's four half-line insets, and the
        /// table's four edge allowances (the outer lines' halves,
        /// which TableFormatting places around the tracks).</summary>
        private sealed record CollapseGrid(IReadOnlyDictionary<string, (double Left, double Top, double Right, double Bottom)> Halves, double EdgeLeft, double EdgeTop, double EdgeRight, double EdgeBottom);

        private CollapseGrid ComputeCollapseGrid(
            TreeDocument<BoxData>.Node tableBox,
            IReadOnlyList<(TreeDocument<BoxData>.Node Row, TreeDocument<BoxData>.Node? Group)> rowEntries,
            IReadOnlyList<(TreeDocument<BoxData>.Node Col, TreeDocument<BoxData>.Node? Group)> columnBoxes,
            IReadOnlyList<(TreeDocument<BoxData>.Node Cell, int Row, int Col)> cells,
            int rows, int columns, CssLengthContext context)
        {
            var occupant = new Dictionary<(int, int), (TreeDocument<BoxData>.Node Cell, int Row, int Col, int RowSpan, int ColSpan)>();
            foreach (var (cell, r, c) in cells)
            {
                int rs = Math.Min(cell.Value.RowSpan, rows - r), cs = cell.Value.ColumnSpan;
                for (int dr = 0; dr < rs; dr++) for (int dc = 0; dc < cs; dc++) occupant[(r + dr, c + dc)] = (cell, r, c, rs, cs);
            }
            // Column element index ranges, by cumulative span.
            var columnRanges = new List<(TreeDocument<BoxData>.Node Col, TreeDocument<BoxData>.Node? Group, int Start, int Span)>();
            {
                int ci = 0;
                foreach (var (col, group) in columnBoxes)
                {
                    int span = Math.Max(1, col.Value.ColumnSpan);
                    columnRanges.Add((col, group, ci, span));
                    ci += span;
                }
            }
            (TreeDocument<BoxData>.Node Col, TreeDocument<BoxData>.Node? Group)? ColumnAt(int index)
            {
                foreach (var range in columnRanges)
                    if (index >= range.Start && index < range.Start + range.Span) return (range.Col, range.Group);
                return null;
            }
            static double ResolveLine(List<(double Width, bool Hidden)> candidates)
            {
                double w = 0;
                foreach (var (width, hidden) in candidates)
                {
                    if (hidden) return 0;
                    if (width > w) w = width;
                }
                return w;
            }
            // The vertical grid line at column boundary b, in row
            // r's segment.
            double VerticalLine(int r, int b)
            {
                var candidates = new List<(double, bool)>();
                if (b > 0 && occupant.TryGetValue((r, b - 1), out var leftCell) && leftCell.Col + leftCell.ColSpan == b)
                    candidates.Add(BorderSideOf(leftCell.Cell, "right", context));
                if (b < columns && occupant.TryGetValue((r, b), out var rightCell) && rightCell.Col == b)
                    candidates.Add(BorderSideOf(rightCell.Cell, "left", context));
                if (b > 0 && ColumnAt(b - 1) is { } colL) { candidates.Add(BorderSideOf(colL.Col, "right", context)); if (colL.Group is { } gL) candidates.Add(BorderSideOf(gL, "right", context)); }
                if (b < columns && ColumnAt(b) is { } colR) { candidates.Add(BorderSideOf(colR.Col, "left", context)); if (colR.Group is { } gR) candidates.Add(BorderSideOf(gR, "left", context)); }
                if (b == 0 || b == columns)
                {
                    var side = b == 0 ? "left" : "right";
                    candidates.Add(BorderSideOf(tableBox, side, context));
                    if (r >= 0 && r < rowEntries.Count)
                    {
                        candidates.Add(BorderSideOf(rowEntries[r].Row, side, context));
                        if (rowEntries[r].Group is { } rowGroup) candidates.Add(BorderSideOf(rowGroup, side, context));
                    }
                }
                return ResolveLine(candidates);
            }
            // The horizontal grid line at row boundary b, in
            // column c's segment.
            double HorizontalLine(int b, int c)
            {
                var candidates = new List<(double, bool)>();
                if (b > 0 && occupant.TryGetValue((b - 1, c), out var topCell) && topCell.Row + topCell.RowSpan == b)
                    candidates.Add(BorderSideOf(topCell.Cell, "bottom", context));
                if (b < rows && occupant.TryGetValue((b, c), out var bottomCell) && bottomCell.Row == b)
                    candidates.Add(BorderSideOf(bottomCell.Cell, "top", context));
                if (b > 0) { candidates.Add(BorderSideOf(rowEntries[b - 1].Row, "bottom", context)); if (rowEntries[b - 1].Group is { } gT) candidates.Add(BorderSideOf(gT, "bottom", context)); }
                if (b < rows) { candidates.Add(BorderSideOf(rowEntries[b].Row, "top", context)); if (rowEntries[b].Group is { } gB) candidates.Add(BorderSideOf(gB, "top", context)); }
                if (b == 0 || b == rows)
                {
                    var side = b == 0 ? "top" : "bottom";
                    candidates.Add(BorderSideOf(tableBox, side, context));
                    if (ColumnAt(c) is { } col) { candidates.Add(BorderSideOf(col.Col, side, context)); if (col.Group is { } colGroup) candidates.Add(BorderSideOf(colGroup, side, context)); }
                }
                return ResolveLine(candidates);
            }
            var halves = new Dictionary<string, (double, double, double, double)>(StringComparer.Ordinal);
            foreach (var (cell, r, c) in cells)
            {
                int rs = Math.Min(cell.Value.RowSpan, rows - r), cs = cell.Value.ColumnSpan;
                double hl = 0, hr = 0, ht = 0, hb = 0;
                for (int rr = r; rr < r + rs; rr++)
                {
                    hl = Math.Max(hl, VerticalLine(rr, c) / 2);
                    hr = Math.Max(hr, VerticalLine(rr, c + cs) / 2);
                }
                for (int cc = c; cc < c + cs; cc++)
                {
                    ht = Math.Max(ht, HorizontalLine(r, cc) / 2);
                    hb = Math.Max(hb, HorizontalLine(r + rs, cc) / 2);
                }
                halves[cell.Id] = (hl, ht, hr, hb);
            }
            double edgeLeft = 0, edgeRight = 0, edgeTop = 0, edgeBottom = 0;
            for (int r = 0; r < rows; r++)
            {
                edgeLeft = Math.Max(edgeLeft, VerticalLine(r, 0) / 2);
                edgeRight = Math.Max(edgeRight, VerticalLine(r, columns) / 2);
            }
            for (int c = 0; c < columns; c++)
            {
                edgeTop = Math.Max(edgeTop, HorizontalLine(0, c) / 2);
                edgeBottom = Math.Max(edgeBottom, HorizontalLine(rows, c) / 2);
            }
            return new(halves, edgeLeft, edgeTop, edgeRight, edgeBottom);
        }

        /// <summary>A table cell's specified width in track
        /// (border-box) space: the resolved width plus the cell's
        /// padding and border under content-box sizing (as-is
        /// under border-box) -- the space TableFormatting's cell
        /// Widths and desired widths are stated in, so the two
        /// compare like with like. Null for auto and percentage
        /// widths (a percentage travels symbolically, resolved by
        /// the table algorithm against the table's own width).</summary>
        private double? CellSpecifiedOuterWidth(TreeDocument<BoxData>.Node cell, double fontSize, double? containingWidth)
        {
            var style = StyleOf(cell);
            var w = style?.Get("width");
            if (w is null || w == "auto") return null;
            w = w.Trim();
            if (w.EndsWith('%')) return null;
            var context = Ctx(fontSize, FaceOf(style, FontFace.Default), containingWidth, viewportWidth, viewportHeight);
            double? px;
            try { px = CssCalc.Parse(w).ResolveLength(context); } catch (FormatException) { return null; }
            if (px is not { } v) return null;
            if (style?.Get("box-sizing") == "border-box") return v;
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            return v + padding.Left + padding.Right + border.Left + border.Right;
        }

        private IntrinsicWidths? TableIntrinsicWidths(TreeDocument<BoxData>.Node box, double fontSize)
        {
            var style = StyleOf(box);
            var widthContext = Ctx(fontSize, FaceOf(style, FontFace.Default), null, viewportWidth, viewportHeight);
            double columnGap = 0, rowGap = 0;
            var spacing = style?.Get("border-spacing");
            if (spacing is not null)
            {
                var parts = CssShorthand.Tokenize(spacing);
                try
                {
                    if (parts.Count >= 1) columnGap = CssCalc.Parse(parts[0]).ResolveLength(widthContext) ?? 0;
                    rowGap = parts.Count >= 2 ? CssCalc.Parse(parts[1]).ResolveLength(widthContext) ?? 0 : columnGap;
                }
                catch (FormatException) { }
            }
            // The collapsing model has no border-spacing (section
            // 267): the intrinsic measure states none either.
            bool collapse = style?.Get("border-collapse") == "collapse";
            if (collapse) { columnGap = 0; rowGap = 0; }
            var rowEntries = new List<TreeDocument<BoxData>.Node>();
            var rowPairs = new List<(TreeDocument<BoxData>.Node Row, TreeDocument<BoxData>.Node? Group)>();
            foreach (var child in box.Children)
            {
                if (child.Value.Kind == BoxKind.TableRow) { rowEntries.Add(child); rowPairs.Add((child, null)); }
                else if (child.Value.Kind == BoxKind.TableRowGroup)
                    foreach (var row in child.Children.Where(c => c.Value.Kind == BoxKind.TableRow)) { rowEntries.Add(row); rowPairs.Add((row, child)); }
            }
            int rows = rowEntries.Count;
            var occupied = new HashSet<(int, int)>();
            var cells = new List<TableCell>();
            var cellNodes = new List<(TreeDocument<BoxData>.Node Cell, int Row, int Col)>();
            int columns = 0;
            for (int r = 0; r < rows; r++)
            {
                int c = 0;
                foreach (var cell in rowEntries[r].Children.Where(ch => ch.Value.Kind == BoxKind.TableCell))
                {
                    while (occupied.Contains((r, c))) c++;
                    int cs = cell.Value.ColumnSpan, rs = Math.Min(cell.Value.RowSpan, rows - r);
                    for (int dr = 0; dr < rs; dr++) for (int dc = 0; dc < cs; dc++) occupied.Add((r + dr, c + dc));
                    cellNodes.Add((cell, r, c));
                    columns = Math.Max(columns, c + cs);
                    c += cs;
                }
            }
            if (rows == 0 || columns == 0 || cellNodes.Count == 0) return null;
            // The collapsing grid (section 277): a cell's
            // contribution is its outer measure with its own full
            // borders swapped for its resolved half-lines, and the
            // grid's edge allowances ride on the result. Column
            // elements do not take part here (the layout path
            // resolves them); the intrinsic consumer is an
            // approximation by design.
            CollapseGrid? grid = collapse
                ? ComputeCollapseGrid(box, rowPairs, [], cellNodes, rows, columns, widthContext)
                : null;
            foreach (var (cell, r, c) in cellNodes)
            {
                int cs = cell.Value.ColumnSpan, rs = Math.Min(cell.Value.RowSpan, rows - r);
                double max = MaxContentOuter(cell, fontSize);
                double min = MinContentOuter(cell, fontSize);
                double? specified = CellSpecifiedOuterWidth(cell, fontSize, null);
                if (grid is not null)
                {
                    var full = Edges(StyleOf(cell), "border-width", widthContext);
                    var hb = grid.Halves[cell.Id];
                    double swap = -full.Left - full.Right + hb.Left + hb.Right;
                    max = Math.Max(0, max + swap);
                    min = Math.Max(0, min + swap);
                    if (specified is { } sv) specified = Math.Max(0, sv + swap);
                }
                // A specified width raises the cell's
                // max-content contribution to at least itself
                // (in track space): the table's preferred width
                // accounts for what the author asked the column
                // to be, as the layout path's desired width does.
                if (specified is { } specifiedMax) max = Math.Max(max, specifiedMax);
                cells.Add(new(cell.Id, r, c, new IntrinsicWidths(Math.Min(min, max), max), 0, rs, cs));
            }
            var intrinsic = TableFormatting.Layout(new Point(0, 0), rows, columns, cells, 0, columnGap, rowGap, 0, false, null, null,
                grid?.EdgeLeft ?? 0, grid?.EdgeTop ?? 0, grid?.EdgeRight ?? 0, grid?.EdgeBottom ?? 0).IntrinsicWidth;
            return new IntrinsicWidths(intrinsic.MinContent + 2 * columnGap, intrinsic.MaxContent + 2 * columnGap);
        }

        private (double Height, double UsedContentWidth, List<Fragment> Fragments) LayoutTableChildren(TreeDocument<BoxData>.Node box, ComputedStyle? style, double contentX, double contentY, double contentWidth, double fontSize, PositionedScope scope)
        {
            bool collapse = style?.Get("border-collapse") == "collapse";
            var widthContext = Ctx(fontSize, FaceOf(style, FontFace.Default), contentWidth, viewportWidth, viewportHeight);
            double columnGap = 0, rowGap = 0;
            var spacing = style?.Get("border-spacing");
            if (spacing is not null)
            {
                var parts = CssShorthand.Tokenize(spacing);
                try
                {
                    if (parts.Count >= 1) columnGap = CssCalc.Parse(parts[0]).ResolveLength(widthContext) ?? 0;
                    rowGap = parts.Count >= 2 ? CssCalc.Parse(parts[1]).ResolveLength(widthContext) ?? 0 : columnGap;
                }
                catch (FormatException) { }
            }
            // The collapsing model has no border-spacing: no edge
            // spacing around the grid and none between tracks
            // (section 267).
            if (style?.Get("border-collapse") == "collapse") { columnGap = 0; rowGap = 0; }
            var rowEntries = new List<(TreeDocument<BoxData>.Node Row, TreeDocument<BoxData>.Node? Group)>();
            var columnBoxes = new List<(TreeDocument<BoxData>.Node Col, TreeDocument<BoxData>.Node? Group)>();
            var topCaptions = new List<TreeDocument<BoxData>.Node>();
            var bottomCaptions = new List<TreeDocument<BoxData>.Node>();
            foreach (var child in box.Children)
            {
                if (child.Value.Kind == BoxKind.TableRow) rowEntries.Add((child, null));
                else if (child.Value.Kind == BoxKind.TableRowGroup)
                    foreach (var row in child.Children.Where(c => c.Value.Kind == BoxKind.TableRow)) rowEntries.Add((row, child));
                else if (child.Value.Kind == BoxKind.TableColumn) columnBoxes.Add((child, null));
                else if (child.Value.Kind == BoxKind.TableColumnGroup)
                    foreach (var col in child.Children.Where(c => c.Value.Kind == BoxKind.TableColumn)) columnBoxes.Add((col, child));
                else if (child.Value.Kind == BoxKind.TableCaption)
                    (StyleOf(child)?.Get("caption-side") == "bottom" ? bottomCaptions : topCaptions).Add(child);
                else note("A non-row child of a table is skipped in this slice.");
            }
            // Captions lay out as blocks at the table's content width,
            // above the rows (caption-side: top, the default) or below
            // them; their height is part of the table's height.
            var captionFragments = new List<Fragment>();
            double captionTopHeight = 0;
            foreach (var caption in topCaptions)
            {
                var laid = LayoutBox(caption, contentX, contentY + captionTopHeight, contentWidth, fontSize, scope, null);
                captionFragments.AddRange(laid.Fragments);
                captionTopHeight += laid.BorderBox.Height;
            }
            int rows = rowEntries.Count;
            var occupied = new HashSet<(int, int)>();
            var cells = new List<(TreeDocument<BoxData>.Node Cell, int Row, int Col)>();
            int columns = 0;
            for (int r = 0; r < rows; r++)
            {
                int c = 0;
                foreach (var cell in rowEntries[r].Row.Children.Where(ch => ch.Value.Kind == BoxKind.TableCell))
                {
                    while (occupied.Contains((r, c))) c++;
                    int cs = cell.Value.ColumnSpan, rs = Math.Min(cell.Value.RowSpan, rows - r);
                    for (int dr = 0; dr < rs; dr++) for (int dc = 0; dc < cs; dc++) occupied.Add((r + dr, c + dc));
                    cells.Add((cell, r, c));
                    columns = Math.Max(columns, c + cs);
                    c += cs;
                }
            }
            if (rows == 0 || columns == 0 || cells.Count == 0)
            {
                // No grid: any bottom captions still render, stacked
                // under the top ones.
                double restHeight = captionTopHeight;
                foreach (var caption in bottomCaptions)
                {
                    var laid = LayoutBox(caption, contentX, contentY + restHeight, contentWidth, fontSize, scope, null);
                    captionFragments.AddRange(laid.Fragments);
                    restHeight += laid.BorderBox.Height;
                }
                return captionFragments.Count > 0 ? (restHeight, contentWidth, captionFragments) : (0, 0, []);
            }
            // The collapsing grid (section 277): resolved lines,
            // per-cell half-line insets and the table's edge
            // allowances. A cell's contributions to the track
            // sizing swap its own full borders for its half-lines;
            // SpecOuter states a specified width in the same
            // swapped terms.
            CollapseGrid? grid = collapse ? ComputeCollapseGrid(box, rowEntries, columnBoxes, cells, rows, columns, widthContext) : null;
            double SwapBorders(TreeDocument<BoxData>.Node cell, double outer)
            {
                if (grid is null) return outer;
                var full = Edges(StyleOf(cell), "border-width", widthContext);
                var hb = grid.Halves[cell.Id];
                return Math.Max(0, outer - full.Left - full.Right + hb.Left + hb.Right);
            }
            double? SpecOuter(TreeDocument<BoxData>.Node cell) =>
                CellSpecifiedOuterWidth(cell, fontSize, contentWidth) is { } sv ? SwapBorders(cell, sv) : null;
            var intrinsics = cells.ToDictionary(x => x.Cell.Id, x =>
            {
                double max = SwapBorders(x.Cell, MaxContentOuter(x.Cell, fontSize));
                double min = SwapBorders(x.Cell, MinContentOuter(x.Cell, fontSize));
                // The specified-width fold, as in
                // TableIntrinsicWidths: the cell's max-content
                // contribution is at least its specified width,
                // so a shrink-to-fit table's own target width
                // accounts for the columns the author sized (a
                // 30px first column in an auto-width table --
                // without the fold the table wrapped at the
                // content's 9px and the distribution's shrink
                // branch discarded the specified width entirely).
                if (SpecOuter(x.Cell) is { } specifiedMax) max = Math.Max(max, specifiedMax);
                return new IntrinsicWidths(Math.Min(min, max), max);
            }, StringComparer.Ordinal);
            int RowSpanOf(TreeDocument<BoxData>.Node cell, int row) => Math.Min(cell.Value.RowSpan, rows - row);
            // A cell's specified width (CSS width, including the width
            // attribute hint): lengths resolve against the table's
            // content width; percentages stay symbolic — the table
            // layout resolves them against the table's own final width.
            (double? Px, double? Pct) SpecifiedOf(TreeDocument<BoxData>.Node cell)
            {
                var w = StyleOf(cell)?.Get("width");
                if (w is null || w == "auto") return (null, null);
                w = w.Trim();
                if (w.EndsWith('%') && double.TryParse(w[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                    return (null, pct / 100);
                try { return (CssCalc.Parse(w).ResolveLength(widthContext), null); } catch (FormatException) { return (null, null); }
            }
            // A row's own specified height is a minimum height for
            // the row (CSS 2.1 17.5.3): a cell-less spacer row --
            // Hacker News runs thirty at 5px plus two at 10px --
            // still takes its height in the table, and a row whose
            // cells are all empty keeps the height the row element
            // carries. Percentage row heights resolve against the
            // table's height, which is indefinite at this point, so
            // they behave as auto, as in a browser. (Simple-first
            // geometry stage, cluster K4.)
            var rowMinHeights = new double?[rows];
            for (int r = 0; r < rows; r++)
            {
                var rowHeight = StyleOf(rowEntries[r].Row)?.Get("height");
                if (rowHeight is null || rowHeight == "auto" || rowHeight.EndsWith('%')) continue;
                try { rowMinHeights[r] = CssCalc.Parse(rowHeight).ResolveLength(widthContext); } catch (FormatException) { }
            }
            var proto = cells.Select(x => { var s = SpecifiedOf(x.Cell); return new TableCell(x.Cell.Id, x.Row, x.Col, intrinsics[x.Cell.Id], 0, RowSpanOf(x.Cell, x.Row), x.Cell.Value.ColumnSpan, SpecOuter(x.Cell), s.Pct); }).ToList();
            // The table's own specified width (style or width-attribute
            // hint) makes its columns fill the resolved content width.
            double? exactWidth = style?.Get("width") is { } tableWidth && tableWidth != "auto" ? contentWidth : null;
            // Fixed layout: column widths come from the <col> elements
            // (a column group's width covers its columns when a column
            // has none), then from the first row's cells; percentages
            // resolve against the table's used content width.
            bool fixedLayout = style?.Get("table-layout") == "fixed";
            double?[]? fixedColumns = null;
            if (fixedLayout)
            {
                double basis = exactWidth ?? contentWidth;
                double? ResolveSpec(TreeDocument<BoxData>.Node node)
                {
                    var sp = SpecifiedOf(node);
                    return sp.Px ?? (sp.Pct is { } pc ? pc * basis : null);
                }
                var specs = new List<double?>();
                foreach (var (col, group) in columnBoxes)
                {
                    var w = ResolveSpec(col) ?? (group is not null ? ResolveSpec(group) : null);
                    for (int k = 0; k < Math.Max(1, col.Value.ColumnSpan); k++) specs.Add(w);
                }
                fixedColumns = new double?[columns];
                for (int i = 0; i < Math.Min(columns, specs.Count); i++) fixedColumns[i] = specs[i];
                foreach (var x in cells)
                {
                    if (x.Row != 0 || x.Cell.Value.ColumnSpan != 1 || fixedColumns[x.Col] is not null) continue;
                    fixedColumns[x.Col] = ResolveSpec(x.Cell);
                }
            }
            // TableFormatting works in track space (spacing between
            // tracks only); the separated model also puts spacing at
            // the table's edges, so the origin shifts by one gap and
            // the track space is the content box minus both edges.
            var trackOrigin = new Point(contentX + columnGap, contentY + captionTopHeight + rowGap);
            double trackAvailable = Math.Max(0, contentWidth - 2 * columnGap);
            double? trackExact = exactWidth is { } ew ? Math.Max(0, ew - 2 * columnGap) : null;
            var widths = TableFormatting.Layout(trackOrigin, rows, columns, proto, trackAvailable, columnGap, rowGap, trackExact, fixedLayout, fixedColumns, rowMinHeights,
                grid?.EdgeLeft ?? 0, grid?.EdgeTop ?? 0, grid?.EdgeRight ?? 0, grid?.EdgeBottom ?? 0).ColumnWidths;
            var laidCells = new List<((TreeDocument<BoxData>.Node Cell, int Row, int Col) X, BoxLayout Laid, int ScopeStart, int ScopeCount)>();
            var finalCells = new List<TableCell>();
            foreach (var x in cells)
            {
                double spanWidth = widths.Skip(x.Col).Take(x.Cell.Value.ColumnSpan).Sum() + columnGap * (x.Cell.Value.ColumnSpan - 1);
                // In the collapsing model the cell is laid out at
                // its full-border width (its own layout knows
                // nothing of sharing) and the fragment patch below
                // re-insets it by its half-lines; the height it
                // contributes to its row swaps the same way
                // (section 277).
                double cbWidth = spanWidth, cellHeight = 0;
                if (grid is not null)
                {
                    var full = Edges(StyleOf(x.Cell), "border-width", widthContext);
                    var hb = grid.Halves[x.Cell.Id];
                    cbWidth = spanWidth + full.Left + full.Right - hb.Left - hb.Right;
                }
                int cellScopeStart = scope.Items.Count;
                var laid = LayoutBox(x.Cell, 0, 0, cbWidth, fontSize, scope, null);
                cellHeight = laid.BorderBox.Height;
                if (grid is not null)
                {
                    var full = Edges(StyleOf(x.Cell), "border-width", widthContext);
                    var hb = grid.Halves[x.Cell.Id];
                    cellHeight = laid.BorderBox.Height - full.Top - full.Bottom + hb.Top + hb.Bottom;
                }
                var fs = SpecifiedOf(x.Cell);
                finalCells.Add(new(x.Cell.Id, x.Row, x.Col, intrinsics[x.Cell.Id], cellHeight, RowSpanOf(x.Cell, x.Row), x.Cell.Value.ColumnSpan, SpecOuter(x.Cell), fs.Pct));
                laidCells.Add((x, laid, cellScopeStart, scope.Items.Count - cellScopeStart));
            }
            var table = TableFormatting.Layout(trackOrigin, rows, columns, finalCells, trackAvailable, columnGap, rowGap, trackExact, fixedLayout, fixedColumns, rowMinHeights,
                grid?.EdgeLeft ?? 0, grid?.EdgeTop ?? 0, grid?.EdgeRight ?? 0, grid?.EdgeBottom ?? 0);
            var cellsByRow = new Dictionary<int, List<Fragment>>();
            foreach (var (x, laid, cellScopeStart, cellScopeCount) in laidCells)
            {
                var rect = table.Cells[x.Cell.Id];
                double cellDx = rect.X - laid.BorderBox.X + laid.OffsetX, cellDy = rect.Y - laid.BorderBox.Y + laid.OffsetY;
                var translated = Translate(laid.Fragments, cellDx, cellDy);
                TranslateScopeRange(scope, cellScopeStart, cellScopeCount, cellDx, cellDy);
                int own = translated.FindIndex(f => f.BoxId == x.Cell.Id);
                if (own >= 0 && grid is not null)
                {
                    // The collapsing re-inset (section 277): the
                    // cell was laid out with its full borders; its
                    // content shifts by the difference between its
                    // half-lines and those borders, and its own
                    // boxes are stated with the half-lines in place
                    // of the borders (the border box is the track
                    // rect, which already carries the halves).
                    var cellStyle = StyleOf(x.Cell);
                    var full = Edges(cellStyle, "border-width", widthContext);
                    var cellPadding = Edges(cellStyle, "padding", widthContext);
                    var hb = grid.Halves[x.Cell.Id];
                    double shiftX = hb.Left - full.Left, shiftY = hb.Top - full.Top;
                    translated = Translate(translated, shiftX, shiftY);
                    TranslateScopeRange(scope, cellScopeStart, cellScopeCount, shiftX, shiftY);
                    var f = translated[own];
                    translated[own] = f with
                    {
                        BorderBox = rect,
                        ContentBox = new Rect(rect.X + hb.Left + cellPadding.Left, rect.Y + hb.Top + cellPadding.Top,
                            Math.Max(0, rect.Width - hb.Left - hb.Right - cellPadding.Left - cellPadding.Right),
                            Math.Max(0, rect.Height - hb.Top - hb.Bottom - cellPadding.Top - cellPadding.Bottom)),
                        PaddingBox = new Rect(rect.X + hb.Left, rect.Y + hb.Top,
                            Math.Max(0, rect.Width - hb.Left - hb.Right),
                            Math.Max(0, rect.Height - hb.Top - hb.Bottom)),
                    };
                }
                else if (own >= 0)
                {
                    var f = translated[own];
                    translated[own] = f with
                    {
                        BorderBox = new Rect(f.BorderBox.X, f.BorderBox.Y, rect.Width, rect.Height),
                        ContentBox = new Rect(f.ContentBox.X, f.ContentBox.Y, Math.Max(0, rect.Width - (f.BorderBox.Width - f.ContentBox.Width)), Math.Max(0, rect.Height - (f.BorderBox.Height - f.ContentBox.Height))),
                        PaddingBox = f.PaddingBox is { } padBy ? new Rect(padBy.X, padBy.Y, Math.Max(0, rect.Width - (f.BorderBox.Width - padBy.Width)), Math.Max(0, rect.Height - (f.BorderBox.Height - padBy.Height))) : null
                    };
                }
                if (!cellsByRow.TryGetValue(x.Row, out var bucket)) cellsByRow[x.Row] = bucket = new List<Fragment>();
                bucket.AddRange(translated);
            }
            // Structure geometry (GEOMETRY-CONTRACT class 1): rows, row
            // groups, columns and column groups are real CSS boxes and
            // are emitted as fragments. In the separated model they all
            // live in track space: a row spans the tracks at its row's
            // y/height, a row group is the union of its rows (with the
            // spacing between them), a column is its track's x/width
            // over the tracks' full height, a column group the union of
            // its columns — the boxes Chrome reports. They paint in the
            // table's layer order (column groups, columns, row groups,
            // rows, then cells) and are never hit-test targets.
            static Fragment Structure(TreeDocument<BoxData>.Node node, Rect rect) => new(node.Id, node.Value.SourceNodeId, rect, rect, null, HitTestTransparent: true);
            var fragments = new List<Fragment>();
            var rowY = new double[rows];
            {
                double yy = table.Bounds.Y + table.EdgeTop;
                for (int r = 0; r < rows; r++) { rowY[r] = yy; yy += table.RowHeights[r] + rowGap; }
            }
            var colRects = new List<(TreeDocument<BoxData>.Node Col, TreeDocument<BoxData>.Node? Group, Rect Rect)>();
            {
                int ci = 0;
                foreach (var (col, group) in columnBoxes)
                {
                    int span = Math.Max(1, col.Value.ColumnSpan);
                    if (ci + span > columns) span = Math.Max(0, columns - ci);
                    if (span > 0)
                    {
                        double cx = table.Bounds.X + table.EdgeLeft;
                        for (int k = 0; k < ci; k++) cx += table.ColumnWidths[k] + columnGap;
                        double cw = 0;
                        for (int k = 0; k < span; k++) cw += table.ColumnWidths[ci + k] + (k > 0 ? columnGap : 0);
                        colRects.Add((col, group, new Rect(cx, table.Bounds.Y, cw, table.Bounds.Height)));
                    }
                    ci += Math.Max(1, col.Value.ColumnSpan);
                }
            }
            var emittedGroups = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (_, group, _) in colRects)
            {
                if (group is null || group.Value.SourceNodeId is null || !emittedGroups.Add(group.Id)) continue;
                var own = colRects.Where(cr => ReferenceEquals(cr.Group, group)).Select(cr => cr.Rect).ToList();
                var union = new Rect(own[0].X, own[0].Y, own[^1].X + own[^1].Width - own[0].X, own[0].Height);
                fragments.Add(Structure(group, union));
            }
            foreach (var (col, _, rect) in colRects)
                if (col.Value.SourceNodeId is not null) fragments.Add(Structure(col, rect));
            var emittedRowGroups = new HashSet<string>(StringComparer.Ordinal);
            for (int r = 0; r < rows; r++)
            {
                var (rowNode, groupNode) = rowEntries[r];
                if (groupNode is not null && groupNode.Value.SourceNodeId is not null && emittedRowGroups.Add(groupNode.Id))
                {
                    int last = r;
                    while (last + 1 < rows && ReferenceEquals(rowEntries[last + 1].Group, groupNode)) last++;
                    var groupRect = new Rect(table.Bounds.X + table.EdgeLeft, rowY[r], table.Bounds.Width - table.EdgeLeft - table.EdgeRight, rowY[last] + table.RowHeights[last] - rowY[r]);
                    fragments.Add(Structure(groupNode, groupRect));
                }
                if (rowNode.Value.SourceNodeId is not null)
                    fragments.Add(Structure(rowNode, new Rect(table.Bounds.X + table.EdgeLeft, rowY[r], table.Bounds.Width - table.EdgeLeft - table.EdgeRight, table.RowHeights[r])));
                if (cellsByRow.TryGetValue(r, out var rowFragments)) fragments.AddRange(rowFragments);
            }
            double captionBottomHeight = 0;
            var bottomFragments = new List<Fragment>();
            foreach (var caption in bottomCaptions)
            {
                var laid = LayoutBox(caption, contentX, contentY + captionTopHeight + table.Bounds.Height + 2 * rowGap + captionBottomHeight, contentWidth, fontSize, scope, null);
                bottomFragments.AddRange(laid.Fragments);
                captionBottomHeight += laid.BorderBox.Height;
            }
            fragments.InsertRange(0, captionFragments);
            fragments.AddRange(bottomFragments);
            return (table.Bounds.Height + 2 * rowGap + captionTopHeight + captionBottomHeight, table.Bounds.Width + 2 * columnGap, fragments);
        }

        // ----- positioned resolution -----

        internal (List<Fragment> Fragments, List<LayoutLine> Lines) ResolvePositioned(PositionedScope scope, Rect containingBlock, bool initial)
        {
            if (Profile is null) return ResolvePositionedCore(scope, containingBlock, initial);
            Profile.EnterPositioned();
            try { return ResolvePositionedCore(scope, containingBlock, initial); }
            finally { Profile.ExitPositioned(); }
        }

        private (List<Fragment> Fragments, List<LayoutLine> Lines) ResolvePositionedCore(PositionedScope scope, Rect containingBlock, bool initial)
        {
            var fragments = new List<Fragment>();
            var lines = new List<LayoutLine>();
            // Snapshot each pass: laying out a positioned box can bubble fixed
            // descendants into this same scope. Non-initial scopes resolve one pass
            // and leave fixed boxes in the scope for the caller to bubble upward;
            // the initial scope loops until nothing remains.
            int passes = initial ? int.MaxValue : 1;
            for (int pass = 0; pass < passes && scope.Items.Count > 0; pass++)
            {
                var snapshot = scope.Items.ToArray();
                scope.Items.Clear();
                foreach (var pending in snapshot)
                {
                if (pending.Fixed && !initial) { scope.Items.Add(pending); continue; }
                var style = StyleOf(pending.Node);
                var fontSize = FontSize(style, pending.ParentFontSize);
                var ctxW = Ctx(fontSize, FaceOf(style, FontFace.Default), containingBlock.Width, viewportWidth, viewportHeight);
                var ctxH = Ctx(fontSize, FaceOf(style, FontFace.Default), containingBlock.Height, viewportWidth, viewportHeight);
                var left = Length(style, "left", ctxW); var right = Length(style, "right", ctxW);
                var top = Length(style, "top", ctxH); var bottom = Length(style, "bottom", ctxH);
                var margin = Edges(style, "margin", ctxW);
                double? forcedWidth = null, forcedHeight = null;
                if (left is { } l && right is { } r && Length(style, "width", ctxW) is null)
                    forcedWidth = Math.Max(0, containingBlock.Width - l - r - margin.Left - margin.Right);
                if (top is { } t && bottom is { } b && Length(style, "height", ctxH) is null)
                    forcedHeight = Math.Max(0, containingBlock.Height - t - b - margin.Top - margin.Bottom);
                var laid = LayoutBox(pending.Node, 0, 0, containingBlock.Width, pending.ParentFontSize, scope, null, forcedWidth, forcedHeight, cbHeight: containingBlock.Height);
                var placed = PositionedFormatting.Layout(containingBlock,
                    [new(pending.Node.Id, laid.BorderBox.Width, laid.BorderBox.Height, left, right, top, bottom)]).Boxes[pending.Node.Id];
                double finalX = left is null && right is null ? pending.StaticX : placed.X + margin.Left;
                double finalY = top is null && bottom is null ? pending.StaticY : placed.Y + margin.Top;
                double dx = finalX - laid.BorderBox.X, dy = finalY - laid.BorderBox.Y;
                fragments.AddRange(Translate(laid.Fragments, dx, dy));
                lines.AddRange(laid.Lines.Select(l => TranslateLine(l, dx, dy)));
                }
            }
            return (fragments, lines);
        }

        // ----- box layout -----

        // ----- SVG subtree layout -----
        // The fragments for an <svg>'s geometry boxes: each
        // element's placed box is its host-evaluated geometry
        // bounds mapped by the composition of the transforms down
        // the tree -- the root's viewBox mapping against its used
        // content box, each element's transform attribute, and a
        // nested svg's x/y + viewBox against its attribute size.
        // Containers carry no bounds of their own; their fragment
        // is the union of their children's placed boxes (and a
        // container whose subtree places nothing emits nothing).
        // Nothing here is clipped to the svg's box: geometry may
        // legitimately overflow it, as a browser reports. The
        // fragments are hit-test transparent -- hit testing keeps
        // landing on the svg root, as it did when the subtree was
        // a leaf.
        private List<Fragment> LayoutSvgSubtree(TreeDocument<BoxData>.Node svgBox, Rect contentBox)
        {
            var spec = svgBox.Value.SvgViewport!;
            var matrix = SvgViewBoxMatrix(spec, contentBox.Width, contentBox.Height);
            var fragments = new List<Fragment>();
            foreach (var child in svgBox.Children)
                EmitSvgElement(child, matrix, contentBox.X, contentBox.Y, fragments);
            return fragments;
        }

        private static AffineTransform SvgViewBoxMatrix(SvgViewportSpec spec, double width, double height)
        {
            if (spec.ViewBoxWidth is not { } vbW || spec.ViewBoxHeight is not { } vbH || vbW <= 0 || vbH <= 0
                || spec.ViewBoxX is not { } vbX || spec.ViewBoxY is not { } vbY)
                return AffineTransform.Identity;
            var align = spec.PreserveAlign ?? "xMidYMid";
            if (align == "none")
                return new AffineTransform(width / vbW, 0, 0, height / vbH, -vbX * width / vbW, -vbY * height / vbH);
            double scale = spec.PreserveMeet ? Math.Min(width / vbW, height / vbH) : Math.Max(width / vbW, height / vbH);
            double alignX = align.Contains("xMax") ? width - vbW * scale : align.Contains("xMid") ? (width - vbW * scale) / 2 : 0;
            double alignY = align.Contains("YMax") ? height - vbH * scale : align.Contains("YMid") ? (height - vbH * scale) / 2 : 0;
            return new AffineTransform(1, 0, 0, 1, alignX, alignY)
                * new AffineTransform(scale, 0, 0, scale, 0, 0)
                * new AffineTransform(1, 0, 0, 1, -vbX, -vbY);
        }

        private void EmitSvgElement(TreeDocument<BoxData>.Node box, AffineTransform parentMatrix, double originX, double originY, List<Fragment> fragments)
        {
            var data = box.Value;
            var matrix = data.SvgTransform is { } own ? parentMatrix * own : parentMatrix;
            AffineTransform childMatrix = matrix;
            if (data.SvgViewport is { } nested)
            {
                // A nested svg establishes its own viewport at its
                // x/y, sized by its width/height attributes; its
                // children map through its viewBox against that
                // size. When an attribute size is absent or a
                // percentage (the spec default is 100%), the size
                // is unresolved here and the children map through
                // the translation alone -- recorded approximation;
                // the nested svg's own box still unions them.
                childMatrix = matrix * new AffineTransform(1, 0, 0, 1, nested.X, nested.Y);
                if (nested.Width is { } nw && nested.Height is { } nh)
                    childMatrix = childMatrix * SvgViewBoxMatrix(nested, nw, nh);
            }
            int insertAt = fragments.Count;
            Rect? union = null;
            foreach (var child in box.Children)
            {
                int before = fragments.Count;
                EmitSvgElement(child, childMatrix, originX, originY, fragments);
                // The child's own fragment is the first it emitted.
                if (fragments.Count > before)
                {
                    var childRect = fragments[before].BorderBox;
                    union = union is { } u ? UnionRect(u, childRect) : childRect;
                }
            }
            Rect? placed = null;
            if (data.SvgBounds is { } bounds)
            {
                var mapped = VisualTransform.Bounds(bounds, matrix);
                placed = new Rect(mapped.X + originX, mapped.Y + originY, mapped.Width, mapped.Height);
            }
            else if (union is { } u2) placed = u2;
            if (placed is { } rect)
                fragments.Insert(insertAt, new Fragment(box.Id, data.SourceNodeId, rect, rect, null, HitTestTransparent: true));
        }

        private static Rect UnionRect(Rect a, Rect b)
        {
            double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
        }

        internal BoxLayout LayoutBox(TreeDocument<BoxData>.Node box, double cbX, double cbY, double cbWidth, double parentFontSize, PositionedScope scope, FloatFormatting? ambientFloats, double? forcedWidth = null, double? forcedHeight = null, string? inheritedLineHeight = null, string? inheritedTextAlign = null, FontFace? inheritedFace = null, string? inheritedWhiteSpace = null, string? inheritedWordBreak = null, string? inheritedLineBreak = null, bool suppressCollapse = false, double? cbHeight = null, int? inheritedLineClamp = null, string? inheritedColor = null)
        {
            if (PrefixUnsafeBoxes is not null && PrefixUnsafeBoxes.TryGetValue(box.Id, out var reason))
                throw new PrefixBailException(box.Id, cbY, reason);
            // Inline blocks are atomic in their containing line. Finish
            // them before considering a stop in the outer block flow.
            var savedPrefixStop = PrefixStopAfterY;
            if (box.Value.Kind == BoxKind.InlineBlock) PrefixStopAfterY = null;
            try
            {
                if (Profile is null) return LayoutBoxCore(box, cbX, cbY, cbWidth, parentFontSize, scope, ambientFloats, forcedWidth, forcedHeight, inheritedLineHeight, inheritedTextAlign, inheritedFace, inheritedWhiteSpace, inheritedWordBreak, inheritedLineBreak, suppressCollapse, cbHeight, inheritedLineClamp, inheritedColor);
                Profile.EnterBox(box);
                try { return LayoutBoxCore(box, cbX, cbY, cbWidth, parentFontSize, scope, ambientFloats, forcedWidth, forcedHeight, inheritedLineHeight, inheritedTextAlign, inheritedFace, inheritedWhiteSpace, inheritedWordBreak, inheritedLineBreak, suppressCollapse, cbHeight, inheritedLineClamp, inheritedColor); }
                finally { Profile.ExitBox(); }
            }
            finally { PrefixStopAfterY = savedPrefixStop; }
        }

        private BoxLayout LayoutBoxCore(TreeDocument<BoxData>.Node box, double cbX, double cbY, double cbWidth, double parentFontSize, PositionedScope scope, FloatFormatting? ambientFloats, double? forcedWidth = null, double? forcedHeight = null, string? inheritedLineHeight = null, string? inheritedTextAlign = null, FontFace? inheritedFace = null, string? inheritedWhiteSpace = null, string? inheritedWordBreak = null, string? inheritedLineBreak = null, bool suppressCollapse = false, double? cbHeight = null, int? inheritedLineClamp = null, string? inheritedColor = null)
        {
            var style = StyleOf(box);
            var fontSize = FontSize(style, parentFontSize);
            var effectiveFace = FaceOf(style, inheritedFace ?? FontFace.Default);
            // line-height and text-align style the lines a box contains.
            // Anonymous boxes have no computed style of their own, so the
            // values thread down through block layout like the font size
            // does; an element's own cascaded (already inherited) values win.
            var effectiveLineHeight = style?.Get("line-height") ?? inheritedLineHeight;
            var effectiveTextAlign = style?.Get("text-align") ?? inheritedTextAlign;
            var effectiveWhiteSpace = style?.Get("white-space") ?? inheritedWhiteSpace;
            var effectiveWordBreak = style?.Get("word-break") ?? inheritedWordBreak;
            var effectiveLineBreak = style?.Get("line-break") ?? inheritedLineBreak;
            // Color threads the same way: the run seed below reads
            // this box's color, and an anonymous box (a button's
            // wrapped content, say) has no style of its own -- with a
            // positioned ::before sibling the wrapped text run's seed
            // came out null and its fragments painted with the
            // fallback black instead of the button's white
            // (render-fixes batch 2, cluster H1).
            var effectiveColor = style?.Get("color") ?? inheritedColor;
            // The legacy line clamp (section 203): this box's own
            // -webkit-box combination wins; an anonymous box (no style
            // of its own) passes the clamp of the element whose content
            // it wraps down to the runs it holds; any other box stops
            // it -- the clamp applies to the -webkit-box element's own
            // line boxes, never through a real child box.
            var effectiveLineClamp = OwnLineClamp(style) ?? (box.Value.Anonymous ? inheritedLineClamp : null);
            var widthContext = Ctx(fontSize, effectiveFace, cbWidth, viewportWidth, viewportHeight);
            var margin = Edges(style, "margin", widthContext);
            var padding = Edges(style, "padding", widthContext);
            var border = Edges(style, "border-width", widthContext);
            bool borderBoxSizing = style?.Get("box-sizing") == "border-box";

            // Computed before the width resolution below: the
            // replaced-element ratio transfer (section 176)
            // reads the definite height there. Percentage heights resolve against the containing
            // block's height: this box's own height / min-height /
            // max-height against cbHeight (threaded from the
            // parent; the viewport height at the root, the
            // containing block's height for positioned boxes), and
            // CHILDREN's percentages against this box's content
            // height when that height is definite. A definite
            // content height is knowable before the children are
            // laid out exactly when it comes from the height
            // property (resolved against cbHeight) or a forced
            // height (positioned / flex / grid resolution); an
            // auto height leaves children's percentages
            // indefinite, so they fall back to auto (CSS 2.1
            // 10.5). Until this threading existed every percentage
            // height in block layout resolved against a null base
            // and was treated as auto.
            var heightContext = Ctx(fontSize, effectiveFace, cbHeight, viewportWidth, viewportHeight);
            var specifiedHeightEarly = forcedHeight ?? Length(style, "height", heightContext);
            double? definiteContentHeight = null;
            if (specifiedHeightEarly is { } earlyH)
            {
                double earlyContent, earlyBorder;
                if (forcedHeight is not null || borderBoxSizing) { earlyBorder = Math.Max(0, earlyH); earlyContent = Math.Max(0, earlyBorder - padding.Top - padding.Bottom - border.Top - border.Bottom); }
                else { earlyContent = Math.Max(0, earlyH); earlyBorder = earlyContent + padding.Top + padding.Bottom + border.Top + border.Bottom; }
                var earlyMin = Length(style, "min-height", heightContext);
                var earlyMax = Length(style, "max-height", heightContext);
                if (borderBoxSizing)
                {
                    if (earlyMax is { } emx) earlyBorder = Math.Min(earlyBorder, emx);
                    if (earlyMin is { } emn) earlyBorder = Math.Max(earlyBorder, emn);
                    earlyBorder = Math.Max(0, earlyBorder);
                    earlyContent = Math.Max(0, earlyBorder - padding.Top - padding.Bottom - border.Top - border.Bottom);
                }
                else
                {
                    if (earlyMax is { } emx) earlyContent = Math.Min(earlyContent, emx);
                    if (earlyMin is { } emn) earlyContent = Math.Max(earlyContent, emn);
                    earlyContent = Math.Max(0, earlyContent);
                }
                definiteContentHeight = earlyContent;
            }


            double borderWidth, contentWidth;
            var specifiedWidth = forcedWidth ?? Length(style, "width", widthContext);
            // A dimensionless SVG with a viewBox has an intrinsic aspect ratio,
            // not an intrinsic size equal to its viewBox coordinates. Its
            // default viewport width fills the available containing block.
            if (specifiedWidth is null && box.Value.SvgViewportWidth) specifiedWidth = cbWidth;
            // A table cell's width property is an input to the table
            // algorithm (which has already resolved the column widths),
            // not a box width: the cell fills its column.
            if (box.Value.Kind == BoxKind.TableCell && forcedWidth is null) specifiedWidth = null;
            // A button with child boxes takes its auto width from its
            // content (the shrink-to-fit formula over the children's
            // contributions, which Max/MinContentOuter now measure
            // for buttons), as a browser's button does -- it does not
            // fill its containing block even at display:block, and
            // the host's label-derived metrics are not its width when
            // the page placed more than the label inside. The
            // childless button keeps the metrics path below.
            // The available width the shrink-to-fit formula clamps
            // against: the containing block's width, reduced for a
            // positioned box by its own horizontal offsets (CSS 2.1
            // section 10.3.7's available width -- the offsets are
            // part of the equation, so a box parked far off-screen
            // with a large negative left has MORE room, not the
            // bare containing-block width; section 267). Auto
            // offsets count as zero here, as they do in a browser's
            // shrink-to-fit computation.
            double stfAvailable = cbWidth;
            if (style?.Get("position") is "absolute" or "fixed")
                stfAvailable -= (Length(style, "left", widthContext) ?? 0) + (Length(style, "right", widthContext) ?? 0);
            if (specifiedWidth is null && box.Value.Control == ControlKind.Button && box.Children.Count > 0)
            {
                double maxBorder = Math.Max(0, MaxContentOuter(box, parentFontSize, inheritedFace) - margin.Left - margin.Right);
                double usedBorder = new IntrinsicWidths(Math.Max(0, MinContentOuter(box, parentFontSize, inheritedWhiteSpace, inheritedFace) - margin.Left - margin.Right), maxBorder)
                    .FitContent(Math.Max(0, stfAvailable - margin.Left - margin.Right));
                specifiedWidth = borderBoxSizing ? usedBorder : Math.Max(0, usedBorder - padding.Left - padding.Right - border.Left - border.Right);
            }
            // Replaced elements size from their intrinsic dimensions when CSS
            // gives no width; with only an intrinsic height, the default object
            // width (300) applies, per CSS sizing rules. A ratio-only
            // replaced element (an intrinsic ratio with no intrinsic size --
            // a viewBox-only SVG image) has no natural width to take: with
            // no definite height to transfer from, its width is the
            // containing block's width and the height below derives
            // through the ratio, the same fill the inline-SVG viewport
            // rule above applies (the K1 remainder: Chrome fills the
            // container width; the fitted raster size is not a width). A definite
            // height transfers through the aspect ratio first (the
            // style's aspect-ratio, else the intrinsic ratio): the
            // used width of a height-constrained replaced element
            // is its height times its ratio, not its natural width
            // (cluster K1, section 176; fixture-pinned against
            // Chrome: a 576x360 image at height:120px is 192 wide;
            // a viewBox-only SVG logo at height:39px is 87 wide).
            if (specifiedWidth is null && (box.Value.ReplacedWidth is not null || box.Value.ReplacedHeight is not null))
            {
                double? naturalRatio = box.Value.ReplacedWidth is { } nrw && box.Value.ReplacedHeight is { } nrh && nrw > 0 && nrh > 0 ? nrw / nrh : null;
                bool ratioEligible = box.Value.Control is null || box.Value.Control == ControlKind.ImageButton;
                if (ratioEligible && definiteContentHeight is { } definiteH && EffectiveAspectRatio(style, naturalRatio) is { } effW)
                    specifiedWidth = borderBoxSizing
                        ? (effW.FromStyle
                            ? (definiteH + padding.Top + padding.Bottom + border.Top + border.Bottom) * effW.Ratio
                            : definiteH * effW.Ratio + padding.Left + padding.Right + border.Left + border.Right)
                        : definiteH * effW.Ratio;
                else if (box.Value.ReplacedRatioOnly) specifiedWidth = cbWidth;
                else if (box.Value.ReplacedWidth is { } intrinsicWidth)
                    // Control metrics are stated in their own terms
                    // (ControlMetricsBorderBox): convert them into
                    // the element's box-sizing terms so the definite
                    // path below adds the edges exactly once. An
                    // author box-sizing: border-box used to collapse
                    // a text field to its content size with its
                    // padding and border never added (the Slashdot
                    // search field under the sheet's universal
                    // border-box reset, section 261). A non-control
                    // replaced element's intrinsic size is a content
                    // size stated in the element's own terms, as
                    // before.
                    specifiedWidth = box.Value.Control is null ? intrinsicWidth
                        : box.Value.ControlMetricsBorderBox
                            ? (borderBoxSizing ? intrinsicWidth : Math.Max(0, intrinsicWidth - (padding.Left + padding.Right + border.Left + border.Right)))
                            : (borderBoxSizing ? intrinsicWidth + padding.Left + padding.Right + border.Left + border.Right : intrinsicWidth);
                else specifiedWidth = 300;
            }
            // Intrinsic sizing: width: min-content / max-content /
            // fit-content resolve from the measured content contributions
            // (the same Max/MinContentOuter the table, flex and grid paths
            // use), in any formatting context; and a positioned (absolute
            // or fixed) box with width:auto shrink-wraps by the
            // fit-content formula instead of filling its containing
            // block. The result feeds the normal definite-width path
            // below, so min/max-width clamps and box-sizing still apply.
            if (specifiedWidth is null && forcedWidth is null)
            {
                var widthValue = style?.Get("width");
                bool keyword = widthValue is "min-content" or "max-content" or "fit-content";
                // An inline-block with width:auto shrink-wraps too (the
                // fit-content formula), it does not fill its containing
                // block like a block box does. An inline-level flex or
                // grid box (inline-flex / inline-grid) shrink-wraps the
                // same way: it is inline-level, so its auto width is
                // its fit-content width, not the containing block's
                // (the Vector icon-only button: an inline-flex label
                // filled its header's whole width).
                if (keyword || box.Value.Kind == BoxKind.InlineBlock || IsInlineLevelAtomic(box) || style?.Get("position") is "absolute" or "fixed" || style?.Get("float") is "left" or "right")
                {
                    double maxBorder = Math.Max(0, MaxContentOuter(box, parentFontSize, inheritedFace) - margin.Left - margin.Right);
                    double usedBorder = widthValue switch
                    {
                        "max-content" => maxBorder,
                        "min-content" => Math.Max(0, MinContentOuter(box, parentFontSize, inheritedWhiteSpace, inheritedFace) - margin.Left - margin.Right),
                        _ => new IntrinsicWidths(Math.Max(0, MinContentOuter(box, parentFontSize, inheritedWhiteSpace, inheritedFace) - margin.Left - margin.Right), maxBorder)
                                .FitContent(Math.Max(0, stfAvailable - margin.Left - margin.Right)),
                    };
                    specifiedWidth = borderBoxSizing ? usedBorder : Math.Max(0, usedBorder - padding.Left - padding.Right - border.Left - border.Right);
                }
            }
            // A plain block box with a preferred aspect ratio, a
            // definite height and an auto width sizes its width
            // from the height through the ratio instead of filling
            // its containing block (fixture-pinned against Chrome:
            // height:90px + aspect-ratio:2/3 in a 1280-wide
            // container is 60 wide, not 1280; section 177).
            if (specifiedWidth is null && forcedWidth is null && box.Value.Kind == BoxKind.Block
                && box.Value.ReplacedWidth is null && box.Value.ReplacedHeight is null && box.Value.Control is null
                && box.Value.SvgViewport is null && definiteContentHeight is { } ratioBaseH
                && EffectiveAspectRatio(style, null) is { } widthRatio)
                specifiedWidth = borderBoxSizing
                    ? (ratioBaseH + padding.Top + padding.Bottom + border.Top + border.Bottom) * widthRatio.Ratio
                    : ratioBaseH * widthRatio.Ratio;
            // min/max-width clamp the used width value (the content width for
            // content-box, the border width for border-box), on both the
            // specified-width and the fill paths.
            var minWidth = Length(style, "min-width", widthContext);
            var maxWidth = Length(style, "max-width", widthContext);
            bool clamped = false;
            double ClampWidth(double cssWidth)
            {
                var value = cssWidth;
                if (maxWidth is { } mx && value > mx) { value = mx; clamped = true; }
                if (minWidth is { } mn && value < mn) { value = mn; clamped = true; }
                return value;
            }
            if (specifiedWidth is { } w)
            {
                var used = ClampWidth(w);
                if (forcedWidth is not null) { borderWidth = Math.Max(0, used); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }
                else if (borderBoxSizing)
                {
                    // Under border-box sizing the specified width is
                    // the border-box width, but the content box floors
                    // at zero: when padding and border alone exceed
                    // the specified width the border box grows to
                    // hold them (the used border-box size is at least
                    // the padding and border sum). The vertical twin
                    // is in the height selection below (section 222).
                    borderWidth = Math.Max(Math.Max(0, used), padding.Left + padding.Right + border.Left + border.Right);
                    contentWidth = borderWidth - padding.Left - padding.Right - border.Left - border.Right;
                }
                else { contentWidth = Math.Max(0, used); borderWidth = contentWidth + padding.Left + padding.Right + border.Left + border.Right; }
            }
            else
            {
                borderWidth = Math.Max(0, cbWidth - margin.Left - margin.Right);
                contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right);
                if (minWidth is not null || maxWidth is not null)
                {
                    var used = ClampWidth(borderBoxSizing ? borderWidth : contentWidth);
                    if (borderBoxSizing) { borderWidth = Math.Max(0, used); contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right); }
                    else { contentWidth = Math.Max(0, used); borderWidth = contentWidth + padding.Left + padding.Right + border.Left + border.Right; }
                }
            }

            // Auto side margins on a block box with a definite used width
            // (specified, or clamped by min/max-width) absorb the leftover
            // containing-block space — both auto centres the box. With an
            // indefinite width they resolve to zero, as Edges already yields.
            if (forcedWidth is null && (specifiedWidth is not null || clamped))
            {
                bool leftAuto = MarginAuto(style, "left"), rightAuto = MarginAuto(style, "right");
                if (leftAuto || rightAuto)
                {
                    double leftover = Math.Max(0, cbWidth - borderWidth - (leftAuto ? 0 : margin.Left) - (rightAuto ? 0 : margin.Right));
                    double newLeft = leftAuto ? (rightAuto ? leftover / 2 : leftover) : margin.Left;
                    double newRight = rightAuto ? (leftAuto ? leftover / 2 : leftover) : margin.Right;
                    margin = new(margin.Top, newRight, margin.Bottom, newLeft);
                }
            }

            double borderX = cbX + margin.Left, borderY = cbY + margin.Top;
            double contentX = borderX + border.Left + padding.Left, contentY = borderY + border.Top + padding.Top;

            // A non-replaced box with a preferred aspect ratio and
            // an auto height takes its height from its used width
            // through the ratio (CSS Sizing 4); taller content
            // still grows the box (the ratio height is a floor the
            // content can exceed, as Chrome measures). The ratio
            // height is definite before the children are laid out,
            // so percentage heights of children resolve against
            // it -- the Gutenberg cover shape: a width:100% frame
            // with aspect-ratio:2/3 whose img child is height:100%
            // (cluster K1, section 177).
            double? ratioContentHeight = null;
            if (specifiedHeightEarly is null && box.Value.ReplacedWidth is null && box.Value.ReplacedHeight is null
                && box.Value.Control is null && box.Value.SvgViewport is null
                && box.Value.Kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.InlineBlock
                && EffectiveAspectRatio(style, null) is { } blockRatio)
            {
                ratioContentHeight = borderBoxSizing
                    ? Math.Max(0, borderWidth / blockRatio.Ratio - (padding.Top + padding.Bottom + border.Top + border.Bottom))
                    : contentWidth / blockRatio.Ratio;
                definiteContentHeight ??= ratioContentHeight;
            }

            string? position = style?.Get("position");
            bool positioned = position is not null and not "static";
            var childScope = positioned ? new PositionedScope() : scope;

            double naturalHeight; List<Fragment> childFragments;
            IReadOnlyList<LayoutLine> childLines = [];
            List<(int Index, Rect Bounds)> childRawBoxes = [];
            double? childBaseline = null;
            double? childFirstBaseline = null;
            bool svgRoot = box.Value.SvgViewport is not null;
            bool blockFlowChildren = false;
            if (svgRoot)
            {
                // An <svg>'s children are geometry boxes, not CSS
                // boxes: no CSS formatting runs inside it (a child
                // is never positioned, floated or wrapped by CSS).
                // Their fragments are emitted by LayoutSvgSubtree
                // once this box's content box is final, below.
                naturalHeight = 0; childFragments = [];
            }
            else if (box.Value.Kind == BoxKind.Flex)
                (naturalHeight, childFragments, childBaseline, childFirstBaseline) = LayoutFlexChildren(box, style, contentX, contentY, contentWidth, fontSize, childScope, cbHeight, definiteContentHeight, effectiveLineHeight);
            else if (box.Value.Kind == BoxKind.Grid)
                (naturalHeight, childFragments, childBaseline, childFirstBaseline) = LayoutGridChildren(box, style, contentX, contentY, contentWidth, fontSize, childScope, definiteContentHeight, effectiveLineHeight);
            else if (box.Value.Kind == BoxKind.Table)
            {
                double tableUsedWidth;
                // The collapsing border model (sections 267 and
                // 277): the table's border box IS the grid box --
                // Chrome measures a collapsed table at exactly its
                // grid size, the grid starting at the border box's
                // own edge, its outer lines resolved with the
                // table's own border as one candidate and halved
                // into the edge allowances. A specified width
                // states the grid width directly (the width
                // property is the border-box width in this model,
                // whatever box-sizing says), so the grid width is
                // the clamped width value itself; the generic
                // height composition's padding and border terms
                // are taken back off the natural height below, and
                // the used grid width becomes the border-box
                // width. (A specified height still composes
                // generically; no fixture evidence covers it.)
                bool collapse = style?.Get("border-collapse") == "collapse";
                double gridX = collapse ? borderX : contentX;
                double gridY = collapse ? borderY : contentY;
                double gridWidth = contentWidth;
                bool gridSpecApplied = false;
                if (collapse)
                {
                    gridWidth = borderWidth;
                    if (forcedWidth is null && Length(style, "width", widthContext) is { } cssWidth)
                    {
                        gridWidth = Math.Max(0, ClampWidth(cssWidth));
                        gridSpecApplied = true;
                    }
                }
                int tableScopeStart = childScope.Items.Count;
                (naturalHeight, tableUsedWidth, childFragments) = LayoutTableChildren(box, style, gridX, gridY, gridWidth, fontSize, childScope);
                if (collapse)
                {
                    naturalHeight = Math.Max(0, naturalHeight - padding.Top - padding.Bottom - border.Top - border.Bottom);
                    // The border box is the grid box: the used
                    // grid width (the specified grid width, or the
                    // shrink-wrapped / overflowed grid) becomes
                    // the border-box width outright.
                    if (forcedWidth is null && tableUsedWidth > 0)
                    {
                        borderWidth = tableUsedWidth;
                        contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right);
                    }
                    else if (forcedWidth is null && gridSpecApplied)
                    {
                        borderWidth = gridWidth;
                        contentWidth = Math.Max(0, borderWidth - padding.Left - padding.Right - border.Left - border.Right);
                    }
                }
                // An auto-width table shrink-wraps to its columns: the
                // box takes the table layout's used width, not the full
                // containing width it was offered.
                else if (specifiedWidth is null && forcedWidth is null && tableUsedWidth >= 0 && tableUsedWidth < gridWidth)
                {
                    contentWidth = tableUsedWidth;
                    borderWidth = contentWidth + padding.Left + padding.Right + border.Left + border.Right;
                }
                // Auto side margins on a shrink-to-fit table resolve
                // once the used width is known: the table sizes by
                // its columns first, and the block margin rules then
                // apply to the result (CSS 2.1 sections 10.3.3 and
                // 17.5). The generic resolution above requires a
                // specified width, so an auto-width table kept the
                // unresolved (zero) margins and sat at the containing
                // block's left edge however its margins were set (the
                // Slashdot bottom ad table: centred in Chrome, dx
                // -442 on the live page; section 270). The laid-out
                // grid and the positioned registrations made during
                // its layout shift by the resolved left margin.
                // Floated and positioned tables are excluded (their
                // auto margins compute to zero / follow the
                // positioned rules), as is a forced width (a flex or
                // grid context owns the item's margins).
                if (specifiedWidth is null && forcedWidth is null
                    && style?.Get("float") is not ("left" or "right")
                    && style?.Get("position") is not ("absolute" or "fixed"))
                {
                    bool leftAuto = MarginAuto(style, "left"), rightAuto = MarginAuto(style, "right");
                    if (leftAuto || rightAuto)
                    {
                        double leftover = Math.Max(0, cbWidth - borderWidth - (leftAuto ? 0 : margin.Left) - (rightAuto ? 0 : margin.Right));
                        double newLeft = leftAuto ? (rightAuto ? leftover / 2 : leftover) : margin.Left;
                        double newRight = rightAuto ? (leftAuto ? leftover / 2 : leftover) : margin.Right;
                        double dx = newLeft - margin.Left;
                        if (dx != 0)
                        {
                            margin = new(margin.Top, newRight, margin.Bottom, newLeft);
                            borderX += dx; contentX += dx;
                            childFragments = Translate(childFragments, dx, 0);
                            childLines = [.. childLines.Select(l => TranslateLine(l, dx, 0))];
                            TranslateScopeRange(childScope, tableScopeStart, childScope.Items.Count - tableScopeStart, dx, 0);
                        }
                    }
                }
            }
            else if (box.Children.FirstOrDefault(c => c.Value.StraddledLegend && c.Value.Kind == BoxKind.Block) is { } legendBox)
            {
                // The fieldset straddle: the first legend child sits ON
                // the top border. Measured against Chrome: the legend's
                // border box tops at the fieldset's border-box top, at
                // the content-left edge, shrink-to-fit wide; the other
                // children stack from the legend's bottom plus the top
                // padding, and the top border's thickness never enters
                // the stack — so the auto height is the legend, the
                // paddings, the content and the bottom border.
                var legendStyle = StyleOf(legendBox);
                var legendFont = FontSize(legendStyle, fontSize);
                var legendCtx = Ctx(legendFont, FaceOf(legendStyle, effectiveFace), contentWidth, viewportWidth, viewportHeight);
                var legendMargin = Edges(legendStyle, "margin", legendCtx);
                double legendBorderWidth = Math.Clamp(MaxContentOuter(legendBox, fontSize) - legendMargin.Left - legendMargin.Right, 0, contentWidth);
                var legendLaid = LayoutBox(legendBox, contentX, borderY - legendMargin.Top, contentWidth, fontSize, childScope, null, forcedWidth: legendBorderWidth, inheritedLineHeight: effectiveLineHeight, inheritedTextAlign: effectiveTextAlign, inheritedFace: effectiveFace, inheritedWhiteSpace: effectiveWhiteSpace, inheritedWordBreak: effectiveWordBreak, inheritedLineBreak: effectiveLineBreak, cbHeight: definiteContentHeight, inheritedColor: effectiveColor);
                double legendHeight = legendLaid.BorderBox.Height;
                var (restHeight, restFragments, restLines, restLast, restFirst, _) = LayoutBlockChildren(box, contentX, borderY + legendHeight + padding.Top, contentWidth, fontSize, childScope, ambientFloats, effectiveLineHeight, effectiveTextAlign, effectiveFace, effectiveWhiteSpace, effectiveWordBreak, effectiveLineBreak,
                    false,
                    !suppressCollapse && box.Id != RootBoxId && CollapsesThrough(box, style, false, fontSize),
                    skipChild: legendBox, childCbHeight: definiteContentHeight, lineClamp: effectiveLineClamp, color: effectiveColor);
                naturalHeight = restHeight + legendHeight - border.Top;
                childFragments = [.. legendLaid.Fragments, .. restFragments];
                childLines = [.. legendLaid.Lines, .. restLines];
                childFirstBaseline = legendLaid.FirstBaseline is { } lfb ? borderY + lfb : restFirst;
                childBaseline = restLast ?? (legendLaid.Baseline is { } lb ? borderY + lb : null);
            }
            else
            {
                // Multicol (CSS Multicol 1; Group 2 tranche, section
                // 265): the children are laid out once in a strip of
                // the used column width, then the strip is sliced
                // into columns -- block boxes fragment at the slice
                // boundaries, line boxes move whole (the walk snaps
                // each break to a line top), margins at a break are
                // truncated. column-fill:auto with an auto height is
                // the one unsliced case: everything stays in the
                // first column and the box grows to the strip.
                var multicol = box.Value.Kind is BoxKind.Block or BoxKind.InlineBlock
                    ? TryMulticol(style, contentWidth, fontSize, effectiveFace)
                    : null;
                (naturalHeight, childFragments, childLines, childBaseline, childFirstBaseline, childRawBoxes) = LayoutBlockChildren(box, contentX, contentY, multicol?.ColumnWidth ?? contentWidth, fontSize, childScope, ambientFloats, effectiveLineHeight, effectiveTextAlign, effectiveFace, effectiveWhiteSpace, effectiveWordBreak, effectiveLineBreak,
                    !suppressCollapse && box.Id != RootBoxId && CollapsesThrough(box, style, true, fontSize),
                    !suppressCollapse && box.Id != RootBoxId && CollapsesThrough(box, style, false, fontSize), childCbHeight: definiteContentHeight, lineClamp: effectiveLineClamp, color: effectiveColor);
                blockFlowChildren = true;
                if (multicol is not null && naturalHeight > 0
                    && !(multicol.Fill == "auto" && definiteContentHeight is null))
                {
                    double stripHeight = naturalHeight;
                    double columnHeight = definiteContentHeight
                        ?? MulticolBalanceHeight(multicol, childFragments, childLines, childRawBoxes, contentY, stripHeight, box);
                    var sliced = SliceMulticol(multicol, childFragments, childLines, childRawBoxes, contentY, stripHeight, columnHeight, box);
                    childFragments = sliced.Fragments;
                    childLines = sliced.Lines;
                    if (childLines.Count > 0)
                    {
                        childFirstBaseline = childLines[0].Baseline;
                        childBaseline = childLines[^1].Baseline;
                    }
                    naturalHeight = sliced.UsedHeight;
                }
            }

            var specifiedHeight = specifiedHeightEarly;
            // A table cell's height property is likewise a floor for the
            // row, not an exact box height.
            double? cellHeightFloor = null;
            if (box.Value.Kind == BoxKind.TableCell && forcedHeight is null && specifiedHeight is { } cellH) { cellHeightFloor = cellH; specifiedHeight = null; }
            // Replaced height: the aspect ratio transfers the used
            // width to a height -- the style's aspect-ratio when it
            // imposes one, else the intrinsic ratio (equivalently
            // the intrinsic height scaled by used width over
            // intrinsic width); default object height 150 when
            // only a width is known. Form controls have an
            // intrinsic size but no intrinsic ratio -- a CSS width
            // leaves a control's height at its intrinsic height.
            // (An image button is the exception: its size comes
            // from a real image.) Section 176.
            double? replacedHeight = null;
            double? naturalRatioH = box.Value.ReplacedWidth is { } nrwH && box.Value.ReplacedHeight is { } nrhH && nrwH > 0 && nrhH > 0 ? nrwH / nrhH : null;
            bool ratioEligibleH = box.Value.Control is null || box.Value.Control == ControlKind.ImageButton;
            // The derivation is a REPLACED-element rule: a box with
            // no intrinsic size and no control or SVG viewport of its
            // own takes its height from its contents (with the
            // section-177 ratio term in the final selection below),
            // never from a ratio transfer. Without this gate a plain
            // block carrying aspect-ratio would have its content
            // height replaced by the transferred height.
            bool heightReplaced = box.Value.ReplacedWidth is not null || box.Value.ReplacedHeight is not null
                || box.Value.Control is not null || box.Value.SvgViewport is not null;
            if (heightReplaced && ratioEligibleH && EffectiveAspectRatio(style, naturalRatioH) is { } effH)
                replacedHeight = effH.FromStyle && borderBoxSizing
                    ? Math.Max(0, borderWidth / effH.Ratio - (padding.Top + padding.Bottom + border.Top + border.Bottom))
                    : contentWidth / effH.Ratio;
            else if (heightReplaced && box.Value.ReplacedHeight is { } rh)
                replacedHeight = box.Value.ReplacedWidth is { } rw && rw > 0 && ratioEligibleH ? rh * (contentWidth / rw) : rh;
            else if (heightReplaced && box.Value.ReplacedWidth is not null) replacedHeight = 150;
            // A button with content sizes from that content (the
            // button-grow below), never from the host metrics: the
            // metrics are the childless button's size, and a button
            // whose author edges are smaller than the UA's would
            // otherwise keep the metrics height as a floor
            // (section 261; the width path excludes it the same way).
            if (box.Value.Control == ControlKind.Button && box.Children.Count > 0)
                replacedHeight = null;
            double contentHeight, borderHeight;
            if (specifiedHeight is { } h)
            {
                if (forcedHeight is not null) { borderHeight = Math.Max(0, h); contentHeight = Math.Max(0, borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom); }
                else if (borderBoxSizing)
                {
                    // The padding floor (section 222): under
                    // border-box sizing the content height floors at
                    // zero and the border box grows to hold padding
                    // and border when they alone exceed the specified
                    // height. Without it the archives.gov logo block
                    // (display:block; height:0; padding-top:13.1124%
                    // -- the aspect-ratio image-replacement shape)
                    // collapsed to zero height and generated no box,
                    // and its header fell 62px short. The min/max
                    // clamp below re-derives the content height from
                    // the border height the same way, so the floor
                    // survives clamping exactly as Chrome measures
                    // (a max-height under the padding sum does not
                    // pull the box below it).
                    borderHeight = Math.Max(Math.Max(0, h), padding.Top + padding.Bottom + border.Top + border.Bottom);
                    contentHeight = borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom;
                }
                else { contentHeight = Math.Max(0, h); borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom; }
            }
            else if (replacedHeight is { } rph && box.Value.Control is not null && box.Value.ControlMetricsBorderBox)
            {
                // The border-box control families (button, select,
                // color, checkbox, radio, range): the host's metrics
                // already include the control's padding and border
                // (a button's preferred size in a browser is its
                // border box), so they are the border height in
                // either sizing mode. The content families (text
                // fields, textareas, file, image buttons) fall to
                // the content path below whatever the element's
                // box-sizing says: an author border-box reset used
                // to collapse a text field to its content height
                // with its padding and border never added (the
                // Slashdot search field, section 261). An image's
                // natural size is always a content size.
                borderHeight = Math.Max(0, rph); contentHeight = Math.Max(0, borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom);
            }
            else { contentHeight = replacedHeight ?? (ratioContentHeight is { } ratioH ? Math.Max(ratioH, naturalHeight) : naturalHeight); borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom; }
            if (box.Value.Control == ControlKind.Button && specifiedHeight is null && forcedHeight is null)
            {
                // A browser grows an auto-height button around its
                // content; the host metrics (one text line) are the
                // childless height, not a cap on taller content.
                double grownBorder = naturalHeight + padding.Top + padding.Bottom + border.Top + border.Bottom;
                if (grownBorder > borderHeight)
                {
                    borderHeight = grownBorder;
                    contentHeight = Math.Max(0, grownBorder - padding.Top - padding.Bottom - border.Top - border.Bottom);
                }
            }
            // min/max-height clamp the used height the way min/max-width
            // clamp the width (min wins over max when they conflict).
            var minHeight = Length(style, "min-height", heightContext);
            var maxHeight = Length(style, "max-height", heightContext);
            if (minHeight is not null || maxHeight is not null)
            {
                if (borderBoxSizing)
                {
                    if (maxHeight is { } mxh) borderHeight = Math.Min(borderHeight, mxh);
                    if (minHeight is { } mnh) borderHeight = Math.Max(borderHeight, mnh);
                    borderHeight = Math.Max(0, borderHeight);
                    contentHeight = Math.Max(0, borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom);
                    // The section-222 padding floor, applied after
                    // clamping: the border box re-grows to the
                    // padding and border sum when the clamped height
                    // falls below it (Chrome: height:0 with
                    // padding-top:40px and max-height:30px stands
                    // 40 tall, not 30).
                    borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom;
                }
                else
                {
                    if (maxHeight is { } mxh) contentHeight = Math.Min(contentHeight, mxh);
                    if (minHeight is { } mnh) contentHeight = Math.Max(contentHeight, mnh);
                    contentHeight = Math.Max(0, contentHeight);
                    borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom;
                }
            }
            if (cellHeightFloor is { } floorH)
            {
                if (borderBoxSizing) { borderHeight = Math.Max(borderHeight, floorH); contentHeight = Math.Max(0, borderHeight - padding.Top - padding.Bottom - border.Top - border.Bottom); }
                else { contentHeight = Math.Max(contentHeight, floorH); borderHeight = contentHeight + padding.Top + padding.Bottom + border.Top + border.Bottom; }
            }
            if (box.Value.Control == ControlKind.Button && blockFlowChildren)
            {
                // A browser centres a button's block-flow content
                // stack vertically in the button's content box when
                // the two differ in height (a definite height, a
                // stretched height, the metrics height): the stack
                // shifts by half the slack -- negative when the
                // stack overflows, so it then spills both ends.
                // Flex and grid buttons centre their items through
                // their own alignment instead.
                double shift = (contentHeight - naturalHeight) / 2;
                if (shift != 0)
                {
                    childFragments = Translate(childFragments, 0, shift);
                    childLines = [.. childLines.Select(l => TranslateLine(l, 0, shift))];
                    if (childBaseline is { } baseTop) childBaseline = baseTop + shift;
                    if (childFirstBaseline is { } baseFirst) childFirstBaseline = baseFirst + shift;
                }
            }
            var borderBox = new Rect(borderX, borderY, borderWidth, borderHeight);
            var contentBox = new Rect(contentX, contentY, contentWidth, contentHeight);
            var fragments = new List<Fragment> { new(box.Id, box.Value.SourceNodeId, borderBox, contentBox, null, PaddingBox: new Rect(borderX + border.Left, borderY + border.Top, contentWidth + padding.Left + padding.Right, contentHeight + padding.Top + padding.Bottom), SplitUnionFor: box.Value.SplitAncestors) };
            fragments.AddRange(childFragments);
            if ((box.Value.MarkerText is not null || box.Value.MarkerGlyph is not ListMarkerGlyph.None) && childLines.Count > 0)
            {
                // The list marker (leads backlog block B item 2),
                // placed against the box's first line. An outside
                // marker hangs off the border box's start edge: a
                // text marker's box (its advance plus one space)
                // ends at that edge, and a bullet's ink square
                // (0.3em) starts 0.6em + 6.5px before it; an inside
                // marker starts at the content edge (after any
                // text indent) and the first line's content shifts
                // by the marker box's width (the extra indent
                // LayoutBlockChildren applied). The glyph centre
                // sits 0.3em above the first line's baseline. All
                // constants measured against Chrome for Testing
                // across font sizes 10-48px, within a pixel. In an
                // RTL box the start edge is the right edge.
                var markerLine = childLines[0];
                double em = fontSize;
                var markerFace = FaceOf(style, FontFace.Default);
                bool rtl = DirectionOf(box, style) == "rtl";
                double indent = TextIndentOf(style, fontSize, contentWidth).IndentFor(0, true);
                if (box.Value.MarkerGlyph is not ListMarkerGlyph.None)
                {
                    double side = 0.3 * em;
                    double inkLeft = box.Value.MarkerInside
                        ? rtl ? contentX + contentWidth - indent - side : contentX + indent
                        : rtl ? borderX + borderWidth + 6.5 + 0.3 * em : borderX - 0.6 * em - 6.5;
                    var ink = new Rect(inkLeft, markerLine.Baseline - 0.45 * em, side, side);
                    fragments.Add(new(box.Id, box.Value.SourceNodeId, ink, ink, null, HitTestTransparent: true, MarkerGlyph: box.Value.MarkerGlyph));
                }
                else if (box.Value.MarkerText is { } markerText)
                {
                    var markerMeasure = measurer.Measure(markerText, fontSize, markerFace);
                    double markerWidth = MarkerBoxWidth(box.Value, fontSize, markerFace);
                    double boxLeft = box.Value.MarkerInside
                        ? rtl ? contentX + contentWidth - indent - markerWidth : contentX + indent
                        : rtl ? borderX + borderWidth : borderX - markerWidth;
                    var markerRect = new Rect(boxLeft, markerLine.Baseline - markerMeasure.Baseline, markerWidth, markerMeasure.FragmentHeight);
                    fragments.Add(new(box.Id, box.Value.SourceNodeId, markerRect, markerRect, markerText,
                        FontSize: fontSize, Color: style?.Get("color"), FontFamily: style?.Get("font-family"),
                        FontWeight: markerFace.Weight, FontItalic: markerFace.Italic,
                        HitTestTransparent: true, MarkerText: markerText,
                        LetterSpacing: markerFace.LetterSpacingAt(fontSize), WordSpacing: markerFace.WordSpacingAt(fontSize)));
                }
            }
            if (svgRoot) fragments.AddRange(LayoutSvgSubtree(box, contentBox));

            double offsetX = 0, offsetY = 0;
            if (position == "relative")
            {
                offsetX = Length(style, "left", widthContext) ?? -(Length(style, "right", widthContext) ?? 0);
                offsetY = Length(style, "top", heightContext) ?? -(Length(style, "bottom", heightContext) ?? 0);
            }
            // The box's own baseline (for inline-block alignment): its
            // last in-flow line box's baseline, taken before positioned
            // descendants' lines join the list. A control with no line
            // boxes uses the host-supplied baseline (its label's),
            // measured from its content-box top.
            double? ownBaseline = childBaseline is { } cb && (style?.Get("overflow") ?? "visible") == "visible"
                ? cb - borderBox.Y
                // The gauge elements' baseline sits 0.2em above
                // their bottom edge (fitted from Chrome at two font
                // sizes and three heights; it scales with the USED
                // height, so it is computed here, not supplied with
                // the intrinsic metrics).
                : box.Value.Control is ControlKind.Progress or ControlKind.Meter
                    ? Math.Max(0, borderBox.Height - 0.2 * fontSize)
                    : box.Value.ControlBaseline is { } ctlBase ? contentY - borderBox.Y + ctlBase : null;
            double? ownFirstBaseline = childFirstBaseline is { } cfb && (style?.Get("overflow") ?? "visible") == "visible"
                ? cfb - borderBox.Y
                : ownBaseline;
            if (positioned)
            {
                var paddingBox = new Rect(borderX + border.Left, borderY + border.Top,
                    contentWidth + padding.Left + padding.Right, contentHeight + padding.Top + padding.Bottom);
                var (scopedFragments, scopedLines) = ResolvePositioned(childScope, paddingBox, initial: false);
                fragments.AddRange(scopedFragments);
                childLines = [.. childLines, .. scopedLines];
                scope.Items.AddRange(childScope.Items); // fixed boxes bubble to the initial containing block
                childScope.Items.Clear();
            }
            return new(borderBox, fragments, offsetX, offsetY) { Lines = childLines, Baseline = ownBaseline, FirstBaseline = ownFirstBaseline };
        }

        // ----- margin collapsing through a block -----
        // A plain block box with no border or padding on a side lets its
        // first (last) in-flow block child's margin collapse through it:
        // the margin then applies where the box itself is placed, not
        // inside it. Formatting-context roots (flex/grid/table kinds,
        // inline-blocks, floats, positioned boxes, overflow other than
        // visible) and the document root never collapse through.

        private bool CollapsesThrough(TreeDocument<BoxData>.Node node, ComputedStyle? style, bool top, double fontSize)
        {
            // A form control's margins never collapse through it:
            // its content's margins apply inside the control (a
            // button's padded, bordered box contains them), as in
            // a browser.
            if (node.Value.Control is not null) return false;
            // A multicol container is a block formatting context: its
            // children's margins never collapse through it (CSS
            // Multicol 1 section 2; section 265).
            if (HasMulticolStyle(style)) return false;
            if (node.Value.Kind != BoxKind.Block) return false;
            if (style?.Get("position") is "absolute" or "fixed") return false;
            if (style?.Get("float") is "left" or "right") return false;
            if (style?.Get("overflow") is { } ov && ov != "visible") return false;
            var context = Ctx(fontSize, FaceOf(style, FontFace.Default), 0, viewportWidth, viewportHeight);
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            if (top ? padding.Top + border.Top > 0 : padding.Bottom + border.Bottom > 0) return false;
            if (!top && style?.Get("height") is { } h && h != "auto") return false;
            return true;
        }

        // CollapsesThrough for the bottom side, except that a
        // specified height of exactly zero does not by itself
        // keep the box's own margins apart: the box is empty of
        // extent, and its margins still adjoin when nothing else
        // separates them (the empty clearfix ::after collapses
        // through in Chrome; the same ::after carrying text does
        // not, which the content test in ContentCollapsesThrough
        // catches through the text). A percentage height is never
        // read as zero here.
        private bool CollapsesThroughZeroHeight(TreeDocument<BoxData>.Node node, ComputedStyle? style, double fontSize)
        {
            if (CollapsesThrough(node, style, false, fontSize)) return true;
            if (style?.Get("height") is not { } h || h == "auto" || h.Contains('%')) return false;
            var context = Ctx(fontSize, FaceOf(style, FontFace.Default), 0, viewportWidth, viewportHeight);
            if (Length(style, "height", context) is not 0) return false;
            var padding = Edges(style, "padding", context);
            var border = Edges(style, "border-width", context);
            if (padding.Bottom + border.Bottom > 0) return false;
            if (style?.Get("overflow") is { } ov && ov != "visible") return false;
            return true;
        }

        // Whether the box's in-flow content lets the box's own top
        // and bottom margins adjoin (the box collapses through
        // itself): every in-flow block child must itself collapse
        // through on both sides with collapsing content, and no
        // in-flow content may generate a line box -- non-whitespace
        // text, a replaced box, a control, a forced break or an
        // atomic inline box all separate the margins. Anonymous
        // wrappers and plain inline wrappers are looked through,
        // as in ChainMargin; floated and out-of-flow children do
        // not participate. The fixture case is the clearfix
        // ::after (section 225): generated content with text in a
        // height:0 block is a real in-flow child, so a footer
        // whose only child it is does NOT collapse through itself
        // in Chrome, though an identical footer with an empty
        // in-flow div still does -- the div collapses through,
        // the ::after (a specified height, and a line box) does
        // not.
        private bool ContentCollapsesThrough(TreeDocument<BoxData>.Node node, double fontSize)
        {
            foreach (var child in node.Children)
            {
                if (child.Value.Text is { } text)
                {
                    if (!string.IsNullOrWhiteSpace(text)) return false;
                    continue;
                }
                var childStyle = StyleOf(child);
                if (IsPositionedOutOfFlow(childStyle)) continue;
                if (childStyle?.Get("float") is "left" or "right") continue;
                if (child.Value.ForcedBreak) return false;
                if (child.Value.Control is not null) return false;
                if (child.Value.ReplacedWidth is not null) return false;
                if (child.Value.Kind == BoxKind.Block)
                {
                    var childFont = FontSize(childStyle, fontSize);
                    if (!CollapsesThrough(child, childStyle, true, childFont)) return false;
                    if (!CollapsesThroughZeroHeight(child, childStyle, childFont)) return false;
                    if (!ContentCollapsesThrough(child, childFont)) return false;
                }
                else if (child.Value.Anonymous || child.Value.Kind == BoxKind.Inline)
                {
                    if (!ContentCollapsesThrough(child, fontSize)) return false;
                }
                else return false;
            }
            return true;
        }

        private double EffectiveTopMargin(TreeDocument<BoxData>.Node node, double basisWidth, double parentFontSize, bool quirksChain = false)
        {
            var style = StyleOf(node);
            var fontSize = FontSize(style, parentFontSize);
            var context = Ctx(fontSize, FaceOf(style, FontFace.Default), basisWidth, viewportWidth, viewportHeight);
            // Quirks root chain (section 258): inside the flagged
            // chain a UA-origin margin-top contributes zero.
            double own = quirksChain && style?.MarginTopFromUserAgent == true
                ? 0 : Edges(style, "margin", context).Top;
            if (!CollapsesThrough(node, style, true, fontSize)) return own;
            var m = Edges(style, "margin", context); var p = Edges(style, "padding", context); var b = Edges(style, "border-width", context);
            double childBasis = Math.Max(0, basisWidth - m.Left - m.Right - p.Left - p.Right - b.Left - b.Right);
            return ChainMargins(node, childBasis, fontSize, top: true, quirksChain || (QuirksMode && IsBodyBox(node))) is { } chain
                ? BlockFormatting.CollapseMargins([own, .. chain.Margins])
                : own;
        }

        private double EffectiveBottomMargin(TreeDocument<BoxData>.Node node, double basisWidth, double parentFontSize, bool quirksChain = false)
        {
            var style = StyleOf(node);
            var fontSize = FontSize(style, parentFontSize);
            var context = Ctx(fontSize, FaceOf(style, FontFace.Default), basisWidth, viewportWidth, viewportHeight);
            // Quirks root chain (section 258): the flag reaches the
            // bottom chain only from the body-blocked consumption in
            // LayoutBlockChildren -- the descent out of the body
            // itself never turns it on, because a UA margin in the
            // last-child chain counts normally when it collapses
            // through the body (Chrome 158, measured).
            double own = quirksChain && style?.MarginBottomFromUserAgent == true
                ? 0 : Edges(style, "margin", context).Bottom;
            if (!CollapsesThrough(node, style, false, fontSize)) return own;
            var m = Edges(style, "margin", context); var p = Edges(style, "padding", context); var b = Edges(style, "border-width", context);
            double childBasis = Math.Max(0, basisWidth - m.Left - m.Right - p.Left - p.Right - b.Left - b.Right);
            return ChainMargins(node, childBasis, fontSize, top: false, quirksChain) is { } chain
                ? BlockFormatting.CollapseMargins([own, .. chain.Margins])
                : own;
        }

        // The margin at the end of the first (top) or last
        // (bottom) in-flow child chain, or null when the chain
        // reaches no block-level box. Out-of-flow and floated
        // children are skipped, and anonymous boxes are looked
        // through: box generation wraps inline-level children in
        // anonymous block boxes, and a wrapper whose only content
        // is out-of-flow must not terminate the chain -- kevlar's
        // position:fixed, display:inline-block mini-guide sits in
        // such a wrapper ahead of the page-manager inside #content,
        // and the chain died at the wrapper, so the page-manager's
        // margin-top (56px, correctly computed by the cascade)
        // applied nowhere and the whole app stack sat 56px high.
        // A wrapper that DOES hold in-flow inline content still
        // ends the chain: a line box separates the margins.
        // The margins gathered along a first/last in-flow child
        // chain. Through is true when every box the chain met
        // collapsed through itself, so the chain continues past
        // this box's children to the next sibling's chain at the
        // level above.
        private sealed record MarginChain(List<double> Margins, bool Through);

        // Whether a block box's own top and bottom margins adjoin
        // each other (the box collapses through itself), judged
        // from style and content alone, without a layout: no
        // clearance, no border or padding on either side, no
        // extent of its own (a specified height of exactly zero
        // still adjoins; see CollapsesThroughZeroHeight), and
        // content that itself collapses through throughout. The
        // layout pass reaches the same judgement for a placed box
        // through its measured zero height; this is the chain
        // walk's form of it (section 279).
        private bool SelfCollapsesThrough(TreeDocument<BoxData>.Node node, ComputedStyle? style, double fontSize)
        {
            if (node.Value.Kind != BoxKind.Block) return false;
            if (style?.Get("clear") is { } clear && clear != "none") return false;
            if (!CollapsesThrough(node, style, true, fontSize)) return false;
            if (!CollapsesThroughZeroHeight(node, style, fontSize)) return false;
            return ContentCollapsesThrough(node, fontSize);
        }

        private MarginChain? ChainMargins(TreeDocument<BoxData>.Node node, double childBasis, double fontSize, bool top, bool quirksChain = false)
        {
            var margins = new List<double>();
            for (int k = 0; k < node.Children.Count; k++)
            {
                var child = node.Children[top ? k : node.Children.Count - 1 - k];
                var childStyle = StyleOf(child);
                if (child.Value.Text is null && IsPositionedOutOfFlow(childStyle)) continue;
                if (child.Value.Text is null && childStyle?.Get("float") is "left" or "right") continue;
                if (child.Value.Text is { } text)
                {
                    // Whitespace-only text generates no line box and
                    // does not separate adjoining margins; real text
                    // ends the chain at a line box.
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    return margins.Count > 0 ? new MarginChain(margins, false) : null;
                }
                if (child.Value.Anonymous)
                {
                    if (ChainMargins(child, childBasis, fontSize, top, quirksChain) is { } inner)
                    {
                        margins.AddRange(inner.Margins);
                        if (!inner.Through) return new MarginChain(margins, false);
                        continue;
                    }
                    if (HasInFlowContent(child))
                        return margins.Count > 0 ? new MarginChain(margins, false) : null;
                    continue;
                }
                if (child.Value.Kind is BoxKind.Inline or BoxKind.InlineBlock)
                    return margins.Count > 0 ? new MarginChain(margins, false) : null;
                double childFont = FontSize(childStyle, fontSize);
                if (SelfCollapsesThrough(child, childStyle, childFont))
                {
                    // An empty first (last) child's own margins
                    // adjoin each other, so its far margin joins
                    // this chain as well, and the chain continues
                    // to the next sibling: CSS 2.1 section 8.3.1's
                    // collapse-through. The cppreference head zone
                    // is the corpus case (section 279): #contentSub
                    // is empty with a 1.4em bottom margin, and that
                    // margin positions #bodyContent itself in
                    // Chrome; a chain that stops at the child's
                    // near margin places the parent a full margin
                    // too high.
                    margins.Add(top
                        ? EffectiveTopMargin(child, childBasis, fontSize, quirksChain)
                        : EffectiveBottomMargin(child, childBasis, fontSize, quirksChain));
                    margins.Add(top
                        ? EffectiveBottomMargin(child, childBasis, fontSize)
                        : EffectiveTopMargin(child, childBasis, fontSize));
                    continue;
                }
                margins.Add(top
                    ? EffectiveTopMargin(child, childBasis, fontSize, quirksChain)
                    : EffectiveBottomMargin(child, childBasis, fontSize, quirksChain));
                return new MarginChain(margins, false);
            }
            return margins.Count > 0 ? new MarginChain(margins, true) : null;
        }

        private bool HasInFlowContent(TreeDocument<BoxData>.Node node)
        {
            foreach (var child in node.Children)
            {
                var childStyle = StyleOf(child);
                if (child.Value.Text is null && IsPositionedOutOfFlow(childStyle)) continue;
                if (child.Value.Text is null && childStyle?.Get("float") is "left" or "right") continue;
                if (child.Value.Anonymous && !HasInFlowContent(child)) continue;
                return true;
            }
            return false;
        }

        // An inline-level atomic box whose kind conflates the
        // outer display types: inline-flex / inline-grid generate
        // Flex / Grid kinds but are inline-level -- they join
        // inline runs and are placed by the run's atomic path,
        // never stacked as block boxes (the BoxGeneration
        // blockification fixup now agrees: see ChildIsBlockLevel).
        private bool IsInlineLevelAtomic(TreeDocument<BoxData>.Node node) =>
            node.Value.Kind is BoxKind.Flex or BoxKind.Grid
            && StyleOf(node)?.Get("display") is "inline-flex" or "inline-grid";

        /// <summary>Whether a box establishes a block formatting
        /// context for float scoping: it is floated or positioned
        /// out of flow itself, is a flow-root, or has a non-visible
        /// overflow. Such a box's floats are scoped to it, and it
        /// contains them.</summary>
        private bool EstablishesBfc(TreeDocument<BoxData>.Node node)
        {
            // Flex and grid items establish an independent formatting
            // context (CSS Flexbox section 9.2; grid items likewise):
            // floats inside an item are contained by the item and do
            // not interact with anything outside it (section 257).
            if (node.Parent is { } parentBox && parentBox.Value.Kind is BoxKind.Flex or BoxKind.Grid) return true;
            var style = StyleOf(node);
            if (style is null) return false;
            if (IsPositionedOutOfFlow(style)) return true;
            if (style.Get("float") is "left" or "right") return true;
            // A multicol container establishes a block formatting
            // context (CSS Multicol 1 section 2; section 265): its
            // floats are scoped to it and contained by it.
            if (HasMulticolStyle(style)) return true;
            if (style.Get("display") == "flow-root") return true;
            return style.Get("overflow") is "hidden" or "auto" or "scroll"
                || style.Get("overflow-x") is "hidden" or "auto" or "scroll"
                || style.Get("overflow-y") is "hidden" or "auto" or "scroll";
        }

        /// <summary>Whether an in-flow child narrows beside floats
        /// instead of sliding under them: block boxes that establish
        /// a formatting context (above), and flex / grid containers,
        /// which always establish one. Tables are excluded: their
        /// float interaction is the table model's own question.</summary>
        private bool NarrowsBesideFloats(TreeDocument<BoxData>.Node node)
        {
            if (node.Value.Kind == BoxKind.Table) return false;
            if (node.Value.Kind is BoxKind.Flex or BoxKind.Grid) return true;
            return EstablishesBfc(node);
        }

        // ---- Multicol (CSS Multicol 1; Group 2 tranche, section 265) ----

        private sealed record MulticolParams(int Count, double ColumnWidth, double Gap, string Fill);

        /// <summary>Whether the style makes the box a multicol
        /// container at all: a column-count or column-width other
        /// than auto. The full resolution (and its validation) is
        /// TryMulticol's; this cheap form serves the formatting-
        /// context questions (EstablishesBfc, CollapsesThrough).</summary>
        private static bool HasMulticolStyle(ComputedStyle? style) =>
            style is not null
            && ((style.Get("column-count") is { } cc && cc != "auto")
                || (style.Get("column-width") is { } cw && cw != "auto"));

        /// <summary>Resolves the used column count and width by the
        /// CSS Multicol 1 section 3 pseudo-algorithm, or null when
        /// the box is not a multicol container. column-gap:normal is
        /// 1em (Chrome's measure); a percentage gap resolves against
        /// the container's content width; a percentage column-width
        /// is invalid (the width takes a length) and reads as auto,
        /// as Chrome drops it.</summary>
        private MulticolParams? TryMulticol(ComputedStyle? style, double contentWidth, double fontSize, FontFace face)
        {
            if (style is null || contentWidth <= 0) return null;
            var context = Ctx(fontSize, face, contentWidth, viewportWidth, viewportHeight);
            double gap = style.Get("column-gap") is { } gapRaw && gapRaw != "normal"
                ? Length(style, "column-gap", context) ?? fontSize
                : fontSize;
            gap = Math.Max(0, gap);
            double? specWidth = null;
            if (style.Get("column-width") is { } cwRaw && cwRaw != "auto" && !cwRaw.Contains('%'))
                specWidth = Length(style, "column-width", context);
            int? specCount = null;
            if (style.Get("column-count") is { } ccRaw && ccRaw != "auto"
                && int.TryParse(ccRaw, out var parsedCount) && parsedCount >= 1)
                specCount = parsedCount;
            if (specWidth is null && specCount is null) return null;
            int count; double usedWidth;
            if (specWidth is { } sw && specCount is null)
            {
                count = Math.Max(1, (int)Math.Floor((contentWidth + gap) / (sw + gap)));
                usedWidth = (contentWidth + gap) / count - gap;
            }
            else if (specWidth is null && specCount is { } sc)
            {
                count = sc;
                usedWidth = (contentWidth - (count - 1) * gap) / count;
                if (usedWidth < 0)
                {
                    count = gap > 0 ? Math.Max(1, (int)Math.Floor((contentWidth + gap) / gap)) : 1;
                    usedWidth = (contentWidth + gap) / count - gap;
                }
            }
            else
            {
                int byWidth = Math.Max(1, (int)Math.Floor((contentWidth + gap) / (specWidth!.Value + gap)));
                count = Math.Min(specCount!.Value, byWidth);
                usedWidth = (contentWidth + gap) / count - gap;
            }
            if (usedWidth < 0) usedWidth = 0;
            return new MulticolParams(count, usedWidth, gap, style.Get("column-fill") ?? "balance");
        }

        /// <summary>The column segments of a strip of the given
        /// height sliced at the given column height, in strip
        /// coordinates. A break never cuts a line box or a
        /// break-inside:avoid box: it snaps back to the unit's top
        /// (a unit that starts the column and still overflows stands
        /// whole). When the break splits no direct child, the next
        /// segment starts at the next child's top -- the margin gap
        /// at the break is truncated (CSS Fragmentation).</summary>
        /// <summary>The line boxes a column break must not cut. A
        /// line record's own Bounds are its fragments' union (the
        /// first fragment sits a half-leading below the line's top
        /// edge), so the raw scaffold boxes LayoutBlockChildren
        /// collected for this block's own runs are the true ranges;
        /// records from nested blocks and any line without a raw
        /// twin fall back to their recorded bounds. Wordless raw
        /// lines (a lone break) have no record and join the snap
        /// set on their own. When perLine is given it receives the
        /// range of each record in lines, in order.</summary>
        private static List<(double Top, double Bottom)> MulticolLineRanges(
            IReadOnlyList<LayoutLine> lines, IReadOnlyList<(int Index, Rect Bounds)> rawBoxes,
            double contentY, TreeDocument<BoxData>.Node box, List<(double Top, double Bottom)>? perLine = null)
        {
            var rawByIndex = new Dictionary<int, Rect>();
            foreach (var (index, bounds) in rawBoxes) rawByIndex[index] = bounds;
            var ranges = new List<(double Top, double Bottom)>();
            var covered = new HashSet<int>();
            foreach (var line in lines)
            {
                (double Top, double Bottom) range;
                if (line.BlockSourceNodeId == box.Value.SourceNodeId && rawByIndex.TryGetValue(line.Index, out var raw))
                {
                    range = (raw.Y - contentY, raw.Y + raw.Height - contentY);
                    covered.Add(line.Index);
                }
                else range = (line.Bounds.Y - contentY, line.Bounds.Y + line.Bounds.Height - contentY);
                ranges.Add(range);
                perLine?.Add(range);
            }
            foreach (var (index, bounds) in rawBoxes)
                if (!covered.Contains(index))
                    ranges.Add((bounds.Y - contentY, bounds.Y + bounds.Height - contentY));
            return ranges;
        }

        private List<(double Start, double End)> MulticolSegments(
            List<Fragment> fragments, IReadOnlyList<LayoutLine> lines,
            IReadOnlyList<(int Index, Rect Bounds)> rawBoxes,
            double contentY, double stripHeight, double columnHeight, TreeDocument<BoxData>.Node box)
        {
            // The fit tests in this walk use a 1e-6 epsilon: the
            // balance search converges to within ~1e-9 of the true
            // boundary, and a smaller epsilon lets that residue
            // flip a line whose bottom sits exactly on the break
            // into the wrong column.
            var lineRanges = MulticolLineRanges(lines, rawBoxes, contentY, box);
            var avoidRanges = new List<(double Top, double Bottom)>();
            foreach (var f in fragments)
            {
                if (f.Text is not null || f.SourceNodeId is not { } id) continue;
                if (!styles.TryGetValue(id, out var st)) continue;
                if (st.Get("break-inside") is "avoid" || st.Get("page-break-inside") is "avoid")
                    avoidRanges.Add((f.BorderBox.Y - contentY, f.BorderBox.Y + f.BorderBox.Height - contentY));
            }
            var childIds = new HashSet<string>();
            foreach (var child in box.Children) childIds.Add(child.Id);
            var childRanges = new List<(double Top, double Bottom)>();
            var childTops = new List<double>();
            foreach (var f in fragments)
            {
                if (!childIds.Contains(f.BoxId)) continue;
                double t = f.BorderBox.Y - contentY;
                childRanges.Add((t, t + f.BorderBox.Height));
                if (!childTops.Contains(t)) childTops.Add(t);
            }
            childTops.Sort();

            var segments = new List<(double Start, double End)>();
            double start = 0;
            int guard = 0;
            while (start < stripHeight - 1e-6 && guard++ < 100000)
            {
                double nominal = Math.Min(start + columnHeight, stripHeight);
                double brk = nominal;
                if (nominal < stripHeight - 1e-6)
                {
                    foreach (var (t, b) in lineRanges)
                        if (t < nominal - 1e-6 && nominal < b - 1e-6) { brk = t > start + 1e-6 ? t : b; break; }
                    if (brk == nominal)
                        foreach (var (t, b) in avoidRanges)
                            if (t < nominal - 1e-6 && nominal < b - 1e-6) { brk = t > start + 1e-6 ? t : b; break; }
                    if (brk <= start + 1e-6) brk = nominal;
                }
                segments.Add((start, brk));
                if (brk >= stripHeight - 1e-6) break;
                double next = brk;
                bool split = false, atTop = false;
                foreach (var (t, b) in childRanges)
                {
                    if (t < brk - 1e-6 && brk < b - 1e-6) split = true;
                    if (Math.Abs(t - brk) < 1e-6) atTop = true;
                }
                if (!split && !atTop)
                    foreach (var t in childTops)
                        if (t > brk + 1e-6) { next = t; break; }
                // The skip truncates a margin gap between block
                // children; it must not jump over a line box -- the
                // gap between one line's fragments and the next
                // line's top edge (the half-leading) is inside the
                // line, so a line top at or after the break caps
                // the skip.
                double lineNext = double.MaxValue;
                foreach (var (lt, _) in lineRanges)
                    if (lt >= brk - 1e-6 && lt < lineNext) lineNext = lt;
                if (lineNext < next) next = lineNext;
                start = next;
            }
            if (segments.Count == 0) segments.Add((0, stripHeight));
            return segments;
        }

        /// <summary>The balanced column height: Chrome's rule is
        /// ceil(strip / count) when the slice at that height fits
        /// the count (the section-265 margin and contract fixtures);
        /// only line snapping can push past it (the text fixture:
        /// 500 over 3 columns stands 180, not 167), so a search runs
        /// only from there upward.</summary>
        private double MulticolBalanceHeight(MulticolParams mc, List<Fragment> fragments,
            IReadOnlyList<LayoutLine> lines, IReadOnlyList<(int Index, Rect Bounds)> rawBoxes,
            double contentY, double stripHeight, TreeDocument<BoxData>.Node box)
        {
            double floor = Math.Ceiling(stripHeight / mc.Count - 1e-9);
            if (MulticolSegments(fragments, lines, rawBoxes, contentY, stripHeight, floor, box).Count <= mc.Count)
                return floor;
            double lo = floor, hi = stripHeight;
            for (int i = 0; i < 60; i++)
            {
                double mid = (lo + hi) / 2;
                if (MulticolSegments(fragments, lines, rawBoxes, contentY, stripHeight, mid, box).Count <= mc.Count) hi = mid;
                else lo = mid;
            }
            // The search converges to a hair below the true
            // boundary; left there, the slice's own fit test treats
            // the boundary line as crossed and shifts it a column
            // over (the text fixture: 179.999999 for a 180 bottom
            // moved line 9). The balanced height Chrome reports is
            // exactly a fragment bottom, so round up to the
            // nearest one within a hair when the walk still fits.
            var bottoms = new List<double>();
            foreach (var (_, b) in MulticolLineRanges(lines, rawBoxes, contentY, box)) bottoms.Add(b);
            foreach (var f in fragments) bottoms.Add(f.BorderBox.Y + f.BorderBox.Height - contentY);
            bottoms.Sort();
            foreach (var b in bottoms)
            {
                if (b < hi - 1e-6) continue;
                if (b > hi + 0.02) break;
                if (MulticolSegments(fragments, lines, rawBoxes, contentY, stripHeight, b, box).Count <= mc.Count)
                    return b;
            }
            return hi;
        }

        /// <summary>Maps the strip's fragments and lines into
        /// columns: each segment shifts right by its column offset
        /// and up by its strip start. Line-bound fragments move
        /// whole with their line; other fragments clip at segment
        /// boundaries, their pieces keeping the box id so the
        /// geometry consumers' per-element union reports the same
        /// rect Chrome reports for a fragmented element.</summary>
        private (List<Fragment> Fragments, List<LayoutLine> Lines, double UsedHeight) SliceMulticol(
            MulticolParams mc, List<Fragment> fragments, IReadOnlyList<LayoutLine> lines,
            IReadOnlyList<(int Index, Rect Bounds)> rawBoxes,
            double contentY, double stripHeight, double columnHeight, TreeDocument<BoxData>.Node box)
        {
            var segments = MulticolSegments(fragments, lines, rawBoxes, contentY, stripHeight, columnHeight, box);
            double usedHeight = 0;
            foreach (var (s, e) in segments) usedHeight = Math.Max(usedHeight, e - s);
            var perLine = new List<(double Top, double Bottom)>();
            MulticolLineRanges(lines, rawBoxes, contentY, box, perLine);
            double Stride(int k) => k * (mc.ColumnWidth + mc.Gap);
            var lineSeg = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                double top = perLine[i].Top;
                int seg = 0;
                for (int k = 0; k < segments.Count; k++)
                    if (segments[k].Start <= top + 1e-9) seg = k;
                lineSeg[i] = seg;
            }
            var result = new List<Fragment>(fragments.Count);
            foreach (var f in fragments)
            {
                double ft = f.BorderBox.Y - contentY, fb = ft + f.BorderBox.Height;
                int whole = -1;
                if (f.Text is not null || f.MarkerText is not null || f.MarkerGlyph is not ListMarkerGlyph.None)
                {
                    double best = 0;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        double lt = perLine[i].Top, lb = perLine[i].Bottom;
                        double overlap = Math.Min(fb, lb) - Math.Max(ft, lt);
                        if (overlap > best) { best = overlap; whole = lineSeg[i]; }
                    }
                }
                if (whole < 0)
                    for (int k = 0; k < segments.Count; k++)
                        if (ft >= segments[k].Start - 1e-9 && fb <= segments[k].End + 1e-9) { whole = k; break; }
                if (whole >= 0)
                {
                    result.Add(ShiftFragment(f, Stride(whole), -segments[whole].Start));
                    continue;
                }
                for (int k = 0; k < segments.Count; k++)
                {
                    var (s, e) = segments[k];
                    double pt = Math.Max(ft, s), pb = Math.Min(fb, e);
                    if (pb - pt <= 1e-9) continue;
                    result.Add(ClipFragment(f, Stride(k), contentY, pt, pb, s));
                }
            }
            var newLines = new List<LayoutLine>(lines.Count);
            for (int i = 0; i < lines.Count; i++)
                newLines.Add(TranslateLine(lines[i], Stride(lineSeg[i]), -segments[lineSeg[i]].Start));
            return (result, newLines, usedHeight);
        }

        private static Fragment ShiftFragment(Fragment f, double dx, double dy) => f with
        {
            BorderBox = new Rect(f.BorderBox.X + dx, f.BorderBox.Y + dy, f.BorderBox.Width, f.BorderBox.Height),
            ContentBox = new Rect(f.ContentBox.X + dx, f.ContentBox.Y + dy, f.ContentBox.Width, f.ContentBox.Height),
            PaddingBox = f.PaddingBox is { } pad ? new Rect(pad.X + dx, pad.Y + dy, pad.Width, pad.Height) : null,
        };

        private static Fragment ClipFragment(Fragment f, double dx, double contentY, double pieceTop, double pieceBottom, double segmentStart)
        {
            double y = contentY + (pieceTop - segmentStart);
            double height = pieceBottom - pieceTop;
            Rect ClipY(Rect r)
            {
                double top = Math.Max(r.Y - segmentStart, y);
                double bottom = Math.Min(r.Y - segmentStart + r.Height, y + height);
                return new Rect(r.X + dx, top, r.Width, Math.Max(0, bottom - top));
            }
            return f with
            {
                BorderBox = new Rect(f.BorderBox.X + dx, y, f.BorderBox.Width, height),
                ContentBox = ClipY(f.ContentBox),
                PaddingBox = f.PaddingBox is { } pad ? ClipY(pad) : null,
            };
        }

        private (double Height, List<Fragment> Fragments, List<LayoutLine> Lines, double? LastBaseline, double? FirstBaseline, List<(int Index, Rect Bounds)> RawLineBoxes) LayoutBlockChildren(TreeDocument<BoxData>.Node box, double contentX, double contentY, double contentWidth, double fontSize, PositionedScope scope, FloatFormatting? ambientFloats, string? lineHeight = null, string? textAlign = null, FontFace? face = null, string? whiteSpace = null, string? wordBreak = null, string? lineBreak = null, bool collapseTop = false, bool collapseBottom = false, TreeDocument<BoxData>.Node? skipChild = null, double? childCbHeight = null, int? lineClamp = null, string? color = null)
        {
            // A box that establishes a block formatting context
            // scopes its floats to itself: they neither narrow nor
            // are cleared by boxes outside it. Other boxes share
            // the ambient context, so their floats interact with
            // their ancestors' and siblings' content as CSS
            // requires (a float escaping a plain block narrows the
            // line boxes of what follows the block).
            bool ownContext = EstablishesBfc(box);
            var floats = ambientFloats is null || ownContext ? new FloatFormatting(new Rect(contentX, contentY, contentWidth, 1_000_000)) : ambientFloats;
            var fragments = new List<Fragment>();
            var lines = new List<LayoutLine>();
            var rawLineBoxes = new List<(int Index, Rect Bounds)>();
            double? lastBaseline = null;
            double? firstBaseline = null;
            var children = box.Children;
            double cursor = contentY;
            // The end point of the last inline run laid out in
            // this box (the static position an inline-level
            // positioned sibling continues from); reset by any
            // intervening block-level or floated child.
            double? lastRunEndX = null;
            double lastRunLineTop = 0;
            // Cross-run text-indent state (section 259): the
            // absolute line index the next run starts at, and
            // whether the previous run ended at a forced break --
            // a run that follows a break opens a new segment, so
            // the block's indent rule (each-line, hanging) still
            // applies to its first line even though the break sits
            // in an earlier run of the same block.
            int blockLineBase = 0;
            bool prevRunBroke = false;
            double? prevBottomMargin = null;
            bool placedAny = false;
            var indentSpec = TextIndentOf(StyleOf(box), fontSize, contentWidth);
            // An inside list marker leads its first line: the
            // line's content shifts by the marker box's width (the
            // marker fragment itself is emitted by LayoutBoxCore
            // at the content edge). Leads backlog block B item 2.
            double markerFirstLineExtra = 0;
            if (box.Value.MarkerInside && (box.Value.MarkerText is not null || box.Value.MarkerGlyph is not ListMarkerGlyph.None))
                markerFirstLineExtra = MarkerBoxWidth(box.Value, fontSize, FaceOf(StyleOf(box), face ?? FontFace.Default));
            bool indentPending = indentSpec.Length != 0 || markerFirstLineExtra != 0;
            // When this box collapses through at the top, the leading
            // margin chain was already applied where this box itself
            // was placed: leading children add nothing inside until
            // the first solid (non-self-collapsing) child closes the
            // chain.
            bool topChainSpent = !collapseTop;
            // Quirks root chain (section 258): when this box is the
            // body of a quirks document, the first in-flow block
            // child's top chain is computed with UA-origin margins
            // zeroed (chainHead holds until the first block child
            // or inline run is placed -- floated and out-of-flow
            // children do not break the chain, exactly as
            // ChainMargin skips them), and a parallel trailing
            // value tracks the last block child's bottom chain
            // under the same zeroing for the case where this box
            // keeps that margin inside (its own bottom border or
            // padding stops the collapse-through): the height
            // computation below reads the parallel value, while
            // sibling gaps keep the ordinary one.
            bool quirksBody = QuirksMode && IsBodyBox(box);
            bool chainHead = true;
            double? prevBottomMarginQuirked = null;
            double Gap(double marginTop) => prevBottomMargin is { } prev ? BlockFormatting.CollapseMargins([prev, marginTop]) : marginTop;

            for (int i = 0; i < children.Count;)
            {
                if (PrefixLastBlockId is not null) break;
                var child = children[i];
                if (skipChild is not null && child == skipChild) { i++; continue; }
                var childStyle = StyleOf(child);
                var childFont = FontSize(childStyle, fontSize);
                var childContext = Ctx(childFont, FaceOf(childStyle, face ?? FontFace.Default), contentWidth, viewportWidth, viewportHeight);
                var childMargin = Edges(childStyle, "margin", childContext);
                bool element = child.Value.Text is null;

                if (element && IsPositionedOutOfFlow(childStyle))
                {
                    double staticX = contentX + childMargin.Left;
                    double staticY = cursor + Gap(childMargin.Top);
                    // An inline-level positioned box after an
                    // inline run takes its static position where
                    // the run's last line left off -- the point
                    // it would have occupied in the line -- not
                    // the next line's start at the block cursor
                    // (the Slashdot byline, section 229: Chrome
                    // continues the line at its end; the box sat
                    // a line lower at the content edge). When
                    // the box would not fit on the line, the
                    // block-cursor position stands.
                    if (lastRunEndX is { } endX
                        && (child.Value.Kind is BoxKind.Inline or BoxKind.InlineBlock || IsInlineLevelAtomic(child)))
                    {
                        double probeWidth = Math.Max(0, MaxContentOuter(child, fontSize) - childMargin.Left - childMargin.Right);
                        if (endX + childMargin.Left + probeWidth + childMargin.Right <= contentX + contentWidth + 0.01)
                        {
                            staticX = endX + childMargin.Left;
                            staticY = lastRunLineTop + childMargin.Top;
                        }
                    }
                    scope.Items.Add(new(child, staticX, staticY, fontSize, childStyle?.Get("position") == "fixed"));
                    i++; continue;
                }
                // A floated BLOCK-level child is placed here, at the
                // block cursor. A floated INLINE-level child (a span,
                // an image) is not: it belongs to the inline run it
                // sits in, which places it at its line's position
                // (section 204) -- routing it here used to put it at
                // the preceding run's bottom, one line too low
                // whenever the run's last line still had room, and it
                // split the run's text into two runs around it.
                if (element && childStyle?.Get("float") is "left" or "right"
                    && child.Value.Kind is not (BoxKind.Inline or BoxKind.InlineBlock))
                {
                    lastRunEndX = null;
                    prevRunBroke = false;
                    var side = childStyle.Get("float") == "left" ? FloatSide.Left : FloatSide.Right;
                    var laid = LayoutBox(child, contentX, cursor, contentWidth, fontSize, scope, null, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color);
                    // A float's margin box can go negative when the
                    // margins outweigh the border box (weather.gov's
                    // .header-noaa: float:left, width 60px,
                    // margin-left -636px gives a -576px margin box).
                    // That is legal CSS and other engines place the
                    // float; FloatFormatting.Place rightly refuses a
                    // negative size, so the margin box is clamped to
                    // zero here -- placement translation below still
                    // applies the real margins, so the border box
                    // lands where the negative margin puts it.
                    var marginSize = new Size(Math.Max(0, laid.BorderBox.Width + childMargin.Left + childMargin.Right), Math.Max(0, laid.BorderBox.Height + childMargin.Top + childMargin.Bottom));
                    // Placement is against the float's containing
                    // block -- this box's content box -- not the
                    // shared context's own bounds: a right float in
                    // a narrower or offset container aligns to the
                    // container's right edge, not the root's.
                    var placed = floats.Place(child.Id, side, marginSize, cursor + (prevBottomMargin ?? 0), new Rect(contentX, contentY, contentWidth, 1_000_000), ClearOf(childStyle));
                    double dx = placed.Bounds.X + childMargin.Left - laid.BorderBox.X + laid.OffsetX;
                    double dy = placed.Bounds.Y + childMargin.Top - laid.BorderBox.Y + laid.OffsetY;
                    fragments.AddRange(Translate(laid.Fragments, dx, dy));
                    lines.AddRange(laid.Lines.Select(l => TranslateLine(l, dx, dy)));
                    i++; continue;
                }
                if (child.Value.Kind is not (BoxKind.Inline or BoxKind.InlineBlock))
                {
                    lastRunEndX = null;
                    prevRunBroke = false;
                    // Any non-inline kind is stacked as a block-level box; this also
                    // covers table-internal kinds appearing outside a table, and
                    // guarantees the loop always consumes the child.
                    var clear = ClearOf(childStyle);
                    // In-flow block children are laid out directly at their final
                    // position: a box's size never depends on where it is placed, and
                    // absolute coordinates keep the shared float context consistent
                    // for descendant line boxes. The gap uses the child's
                    // EFFECTIVE margins (its own, collapsed through any
                    // qualifying descendants); when this box itself
                    // collapses through at the top, the first in-flow
                    // child's margin was already applied where this box
                    // was placed, so it adds nothing inside.
                    double effTop = EffectiveTopMargin(child, contentWidth, fontSize, quirksBody && chainHead);
                    double finalY = cursor + (!topChainSpent ? 0 : Gap(effTop));
                    // Clearance (CSS 2.1 9.5.2): the margin-collapsed
                    // position is computed FIRST, and clearance then
                    // pushes the border top down to the float's
                    // bottom margin edge only if the margin did not
                    // already take it there -- the margin is absorbed
                    // by the clearance, not added on top of it. (The
                    // kernel footer read the float's bottom plus its
                    // 2em margin, +32; section 213.)
                    if (clear != ClearSide.None) finalY = Math.Max(finalY, floats.Clearance(finalY, clear));
                    BoxLayout laid;
                    if (NarrowsBesideFloats(child) && floats.Floats.Count > 0)
                    {
                        // A formatting-context box beside floats
                        // narrows to the float-free interval instead
                        // of sliding under them; a definite-width
                        // box that cannot fit in the interval drops
                        // below the floats instead. The probe layout
                        // at the full containing width settles the
                        // definite size (percentages keep resolving
                        // against the real containing block); the
                        // auto-width case re-lays into the interval
                        // while the height the interval depends on
                        // keeps changing.
                        // Section 196: every layout below but the
                        // last is a probe whose fragments are
                        // discarded, so the positioned scope rolls
                        // back to its entry count before each
                        // attempt; only the kept attempt's
                        // positioned descendants stay registered.
                        // (Before this, an abspos descendant
                        // registered once per attempt, at each
                        // attempt's static position, and was laid
                        // out once per registration -- the gate's
                        // Q4 fixtures read its box as the union of
                        // all the attempts' positions.)
                        int scopeMark = scope.Items.Count;
                        double childTop = finalY;
                        var cbRect = new Rect(contentX, contentY, contentWidth, 1_000_000);
                        var probe = LayoutBox(child, contentX, childTop - childMargin.Top, contentWidth, fontSize, scope, floats, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color);
                        laid = probe;
                        if (Length(childStyle, "width", childContext) is not null || childStyle?.Get("width") is "fit-content" or "min-content" or "max-content")
                        {
                            double marginBoxWidth = probe.BorderBox.Width + childMargin.Left + childMargin.Right;
                            for (int pass = 0; pass < 6; pass++)
                            {
                                var interval = floats.AvailableIn(childTop, Math.Max(probe.BorderBox.Height, 1), cbRect);
                                if (marginBoxWidth <= interval.Width + 0.01) { RollbackScope(scope, scopeMark); laid = LayoutBox(child, interval.Left, childTop - childMargin.Top, contentWidth, fontSize, scope, floats, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color); break; }
                                var bottoms = floats.Floats.Where(f => f.Bounds.Height > 0 && f.Bounds.Y < childTop + Math.Max(probe.BorderBox.Height, 1) && f.Bounds.Y + f.Bounds.Height > childTop).Select(f => f.Bounds.Y + f.Bounds.Height).ToArray();
                                if (bottoms.Length == 0) break;
                                childTop = bottoms.Min();
                                RollbackScope(scope, scopeMark);
                                probe = LayoutBox(child, contentX, childTop - childMargin.Top, contentWidth, fontSize, scope, floats, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color);
                                laid = probe;
                            }
                        }
                        else
                        {
                            double guessHeight = probe.BorderBox.Height;
                            for (int pass = 0; pass < 3; pass++)
                            {
                                var interval = floats.AvailableIn(childTop, Math.Max(guessHeight, 1), cbRect);
                                if (interval.Left <= contentX + 0.01 && interval.Right >= contentX + contentWidth - 0.01) break;
                                RollbackScope(scope, scopeMark);
                                var attempt = LayoutBox(child, interval.Left, childTop - childMargin.Top, interval.Width, fontSize, scope, floats, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color);
                                laid = attempt;
                                if (Math.Abs(attempt.BorderBox.Height - guessHeight) < 0.01) break;
                                guessHeight = attempt.BorderBox.Height;
                            }
                        }
                        finalY = childTop;
                    }
                    else
                    {
                        laid = LayoutBox(child, contentX, finalY - childMargin.Top, contentWidth, fontSize, scope, floats, inheritedLineHeight: lineHeight, inheritedTextAlign: textAlign, inheritedFace: face, inheritedWhiteSpace: whiteSpace, inheritedWordBreak: wordBreak, inheritedLineBreak: lineBreak, cbHeight: childCbHeight, inheritedLineClamp: lineClamp, inheritedColor: color);
                    }
                    // A block-level child centres under a container
                    // whose text-align is the <center> element's
                    // internal value, -webkit-center: the HTML
                    // centring behaviour, for tables and other block
                    // boxes alike (a fixed-width div inside <center>
                    // centres too). A plain author text-align: center
                    // never moves block boxes -- it aligns inline
                    // content only -- and -webkit-center does not
                    // inherit into tables (see Cascade), so a table
                    // inside a centred cell stays at the cell's edge.
                    // (Simple-first geometry stage, cluster K4.)
                    double centerDx = textAlign == "-webkit-center"
                        ? Math.Max(0, (contentWidth - laid.BorderBox.Width - childMargin.Left - childMargin.Right) / 2) : 0;
                    // A block hoisted out of a split inline (CSS 2.1
                    // 9.2.1.1) rides the relative offsets of its split
                    // ancestors: a browser shifts the whole broken
                    // inline, the intervening block included, by a
                    // position:relative ancestor's offset (fixture-
                    // measured against Chrome 158: left:7px/top:4px on
                    // the span moves the block by the same 7/4). The
                    // ancestors' font sizes chain from this box's, as
                    // their inheritance does.
                    double splitDx = 0, splitDy = 0;
                    if (child.Value.SplitAncestors is { } splitAncestors)
                    {
                        double ancestorFont = fontSize;
                        foreach (var ancestorId in splitAncestors)
                        {
                            if (!styles.TryGetValue(ancestorId, out var ancestorStyle)) continue;
                            ancestorFont = FontSize(ancestorStyle, ancestorFont);
                            if (ancestorStyle.Get("position") != "relative") continue;
                            var ancestorFace = FaceOf(ancestorStyle, face ?? FontFace.Default);
                            var ctxX = Ctx(ancestorFont, ancestorFace, contentWidth, viewportWidth, viewportHeight);
                            var ctxY = Ctx(ancestorFont, ancestorFace, childCbHeight, viewportWidth, viewportHeight);
                            splitDx += Length(ancestorStyle, "left", ctxX) ?? -(Length(ancestorStyle, "right", ctxX) ?? 0);
                            splitDy += Length(ancestorStyle, "top", ctxY) ?? -(Length(ancestorStyle, "bottom", ctxY) ?? 0);
                        }
                    }
                    if (laid.OffsetX != 0 || laid.OffsetY != 0 || centerDx != 0 || splitDx != 0 || splitDy != 0)
                    {
                        fragments.AddRange(Translate(laid.Fragments, laid.OffsetX + centerDx + splitDx, laid.OffsetY + splitDy));
                        lines.AddRange(laid.Lines.Select(l => TranslateLine(l, laid.OffsetX + centerDx + splitDx, laid.OffsetY + splitDy)));
                    }
                    else { fragments.AddRange(laid.Fragments); lines.AddRange(laid.Lines); }
                    if (laid.Baseline is { } childBaseline) lastBaseline = childBaseline + laid.BorderBox.Y + laid.OffsetY;
                    if (firstBaseline is null && laid.FirstBaseline is { } childFirst) firstBaseline = childFirst + laid.BorderBox.Y + laid.OffsetY;
                    // An empty block whose own top and bottom margins
                    // are adjoining (no border, padding, content or
                    // clearance separates them) collapses through
                    // itself: its two margins join the neighbours'
                    // chain as ONE collapsed margin. The block is
                    // positioned as if it had a bottom border — its
                    // top margin against the preceding chain — while
                    // the cursor stays at the last solid content edge
                    // and the chain carries forward whole.
                    bool selfCollapses = clear == ClearSide.None
                        && laid.BorderBox.Height == 0
                        && CollapsesThrough(child, childStyle, true, childFont)
                        && CollapsesThrough(child, childStyle, false, childFont)
                        && ContentCollapsesThrough(child, childFont);
                    if (selfCollapses)
                    {
                        if (topChainSpent)
                        {
                            double effBottom = EffectiveBottomMargin(child, contentWidth, fontSize);
                            prevBottomMargin = prevBottomMargin is { } pb
                                ? BlockFormatting.CollapseMargins([pb, effTop, effBottom])
                                : BlockFormatting.CollapseMargins([effTop, effBottom]);
                            if (quirksBody)
                            {
                                // The same merge under the quirks
                                // zeroing, for the trailing value
                                // the height computation reads when
                                // this box is the quirks body: both
                                // of the empty box's chains join the
                                // trailing chain, so both are taken
                                // flagged here.
                                double effTopQ = EffectiveTopMargin(child, contentWidth, fontSize, quirksChain: true);
                                double effBottomQ = EffectiveBottomMargin(child, contentWidth, fontSize, quirksChain: true);
                                prevBottomMarginQuirked = prevBottomMarginQuirked is { } pbq
                                    ? BlockFormatting.CollapseMargins([pbq, effTopQ, effBottomQ])
                                    : BlockFormatting.CollapseMargins([effTopQ, effBottomQ]);
                            }
                        }
                        chainHead = false;
                        placedAny = true;
                        i++; continue;
                    }
                    indentPending = false;
                    cursor = finalY + laid.BorderBox.Height;
                    prevBottomMargin = EffectiveBottomMargin(child, contentWidth, fontSize);
                    if (quirksBody) prevBottomMarginQuirked = EffectiveBottomMargin(child, contentWidth, fontSize, quirksChain: true);
                    chainHead = false;
                    topChainSpent = true;
                    placedAny = true;
                    i++;
                    if (PrefixLastBlockId is null && PrefixStopAfterY is { } stopY && cursor >= stopY)
                    {
                        PrefixLastBlockId = child.Id;
                        PrefixStopY = cursor;
                    }
                    continue;
                }
                // Inline run: consecutive inline-level children that are not positioned out of flow. A floated inline-level child joins the run too -- Collect places it at its line's position (section 204); only a positioned candidate breaks the run.
                var run = new List<TreeDocument<BoxData>.Node>();
                while (i < children.Count)
                {
                    var candidate = children[i];
                    var candidateStyle = StyleOf(candidate);
                    // A positioned candidate with content already
                    // gathered joins the run whatever its kind:
                    // Collect emits its zero-size marker and the
                    // run's registration seats it on the line it
                    // would have occupied, so the text after it
                    // continues that line instead of dropping to a
                    // fresh one (the block-level run-split family,
                    // section 260). A positioned candidate at an
                    // empty run still breaks it: the block loop's
                    // positioned branch seats those, as before.
                    bool candidatePositioned = candidate.Value.Text is null && IsPositionedOutOfFlow(candidateStyle);
                    if (candidatePositioned && run.Count == 0) break;
                    // A floated box of ANY kind joins the run:
                    // Collect's float placement is kind-agnostic,
                    // so a floated div after inline content anchors
                    // to its line's position and the run's lines
                    // shorten around it, instead of taking the
                    // block path at the run's bottom, one line too
                    // low (the cppreference title floats, section
                    // 214). A float that FOLLOWS a block sibling
                    // never reaches this loop -- the block float
                    // branch above takes it at the cursor, as
                    // before.
                    bool candidateFloats = candidate.Value.Text is null && candidateStyle?.Get("float") is "left" or "right";
                    if (!candidateFloats && !candidatePositioned && candidate.Value.Kind is not (BoxKind.Inline or BoxKind.InlineBlock) && !IsInlineLevelAtomic(candidate)) break;
                    run.Add(candidate); i++;
                }
                double runY = cursor + (prevBottomMargin is { } p ? BlockFormatting.CollapseMargins([p, 0]) : 0);
                topChainSpent = true;
                chainHead = false;
                bool passIndentSpec = indentPending || prevRunBroke;
                var (runFragments, runHeight, runLines, rawLines) = LayoutRun(run, contentWidth, fontSize, floats, contentX, runY, scope, color, lineHeight, textAlign, face, DirectionOf(box, StyleOf(box)), whiteSpace, wordBreak, lineBreak, cbHeight: childCbHeight, lineClamp: lineClamp, indentSpec: passIndentSpec ? indentSpec : TextIndentSpec.None, firstLineExtra: indentPending ? markerFirstLineExtra : 0, lineIndexBase: blockLineBase);
                foreach (var raw in rawLines) rawLineBoxes.Add((raw.Index, raw.Bounds));
                bool runTrailingBreak = false;
                fragments.AddRange(runFragments);
                lines.AddRange(runLines.Select(l => l with { BlockSourceNodeId = box.Value.SourceNodeId }));
                if (runLines.Count > 0)
                {
                    indentPending = false;
                    var lastLine = runLines[^1];
                    lastRunEndX = lastLine.Fragments.Count > 0
                        ? lastLine.Fragments.Max(f => f.Rect.X + f.Rect.Width)
                        : lastLine.Bounds.X;
                    // The last line's top edge: the run's start
                    // plus the preceding lines' heights (a line
                    // record's own Y is its first fragment's
                    // top, which sits a half-leading below the
                    // line's top edge -- the edge the static
                    // position continues from). The raw line
                    // record for the same line carries the true
                    // line-box top with the run's per-line shifts
                    // (strut growth, clearance) already applied;
                    // the height sum understates it whenever an
                    // earlier line grew past its fragments (a
                    // 10px line in a 20px strut), so the raw
                    // record wins when present (section 259).
                    double lineTop = runY;
                    for (int li = 0; li < runLines.Count - 1; li++) lineTop += runLines[li].Bounds.Height;
                    foreach (var raw in rawLines)
                        if (raw.Index == lastLine.Index) { lineTop = raw.Bounds.Y; break; }
                    lastRunLineTop = lineTop;
                    // A run whose last line ends at a forced break
                    // leaves the continuation at the START of the
                    // line that follows the break, not at the end
                    // of the broken line: a positioned sibling
                    // after a <br> -- clearing or not -- statically
                    // sits at the following line's inline-start
                    // edge, at that line's top (the run's height
                    // already extends to it, clearance included:
                    // the S9-6 trailing-break extension). This is
                    // the block-loop face of the registrations
                    // remainder: the run-marker face is the
                    // lineTopOf repair in LayoutRun. (Section 259.)
                    runTrailingBreak = RunEndsWithBreak(run, rawLines);
                    if (runTrailingBreak)
                    {
                        double nextIndent = indentSpec.IndentFor(blockLineBase + rawLines.Count, true);
                        lastRunEndX = DirectionOf(box, StyleOf(box)) == "rtl"
                            ? contentX + contentWidth - nextIndent
                            : contentX + nextIndent;
                        lastRunLineTop = runY + runHeight;
                    }
                }
                // A run that produced no lines and no height was
                // pure collapsible content (a space between two
                // positioned siblings): it leaves no trace, and
                // the continuation point of the run before it
                // stays in force for the next positioned sibling
                // (section 259). A run that consumed height or
                // produced fragments (a float) does reset it. A
                // wordless run can still end at a break (a lone
                // <br> is its own run): the same following-line
                // continuation applies.
                else
                {
                    if (runHeight > 0 || runFragments.Count > 0) lastRunEndX = null;
                    runTrailingBreak = RunEndsWithBreak(run, rawLines);
                    if (runTrailingBreak)
                    {
                        double nextIndent = indentSpec.IndentFor(blockLineBase + rawLines.Count, true);
                        lastRunEndX = DirectionOf(box, StyleOf(box)) == "rtl"
                            ? contentX + contentWidth - nextIndent
                            : contentX + nextIndent;
                        lastRunLineTop = runY + runHeight;
                    }
                }
                prevRunBroke = runTrailingBreak;
                blockLineBase += rawLines.Count;
                if (rawLines.Count > 0) lastBaseline = rawLines[^1].Baseline;
                if (firstBaseline is null && rawLines.Count > 0) firstBaseline = rawLines[0].Baseline;
                cursor = runY + runHeight;
                prevBottomMargin = 0;
                prevBottomMarginQuirked = 0;
                placedAny = true;
            }
            double height = cursor - contentY + (collapseBottom ? 0 : ((quirksBody ? prevBottomMarginQuirked ?? prevBottomMargin : prevBottomMargin) ?? 0));
            // A block formatting context contains its floats: its
            // height extends to the lowest float bottom inside it.
            if (ownContext && floats.Floats.Count > 0)
                height = Math.Max(height, floats.Floats.Max(f => f.Bounds.Y + f.Bounds.Height) - contentY);
            return (height, fragments, lines, lastBaseline, firstBaseline, rawLineBoxes);
        }

        // ----- flex -----

        private (double Height, List<Fragment> Fragments, double? LastBaseline, double? FirstBaseline) LayoutFlexChildren(TreeDocument<BoxData>.Node box, ComputedStyle? style, double contentX, double contentY, double contentWidth, double fontSize, PositionedScope scope, double? containerCbHeight = null, double? definiteContentHeight = null, string? effectiveLineHeight = null)
        {
            var direction = style?.Get("flex-direction") ?? "row";
            bool column = direction.StartsWith("column", StringComparison.Ordinal);
            if (direction.EndsWith("reverse", StringComparison.Ordinal)) note("Reverse flex directions lay out in source order in this slice.");
            bool wrap = style?.Get("flex-wrap") == "wrap";
            var widthContext = Ctx(fontSize, FaceOf(style, FontFace.Default), contentWidth, viewportWidth, viewportHeight);
            var (rowGap, columnGap) = Gaps(style, widthContext);
            double mainGap = column ? rowGap : columnGap, crossGap = column ? columnGap : rowGap;
            string justify = style?.Get("justify-content") ?? "flex-start";
            string align = style?.Get("align-items") ?? "stretch";

            var entries = new List<(string Id, TreeDocument<BoxData>.Node? Node, List<TreeDocument<BoxData>.Node>? Run)>();
            var children = box.Children;
            for (int i = 0; i < children.Count;)
            {
                var childStyle = StyleOf(children[i]);
                if (children[i].Value.Text is null && IsPositionedOutOfFlow(childStyle))
                {
                    var m = Edges(childStyle, "margin", Ctx(FontSize(childStyle, fontSize), FaceOf(childStyle, FontFace.Default), contentWidth, contentWidth, 0));
                    // The static position of an out-of-flow child of
                    // a flex container is its position as the sole
                    // flex item: justify-content along the main
                    // axis, align-items / align-self across it --
                    // not the container's content origin (a centred
                    // visually-hidden label sat at 0,0 of its button
                    // instead of its centre). The size is the
                    // fit-content size: an intrinsic width when the
                    // width is auto, then a probe layout at that
                    // width for the height, in a throwaway scope so
                    // the probe registers nothing. With an
                    // indefinite container height the main / cross
                    // extent falls back to the child's own size,
                    // which centres nothing -- the definite cases
                    // (fixed-height bars and buttons) are exact.
                    var probeScope = new PositionedScope();
                    double probeWidth = Length(childStyle, "width", Ctx(FontSize(childStyle, fontSize), FaceOf(childStyle, FontFace.Default), contentWidth, contentWidth, 0)) is not null
                        ? LayoutBox(children[i], 0, 0, contentWidth, fontSize, probeScope, null, inheritedLineHeight: effectiveLineHeight, cbHeight: definiteContentHeight).BorderBox.Width
                        : Math.Min(Math.Max(0, MaxContentOuter(children[i], fontSize) - m.Left - m.Right), contentWidth);
                    var probe = LayoutBox(children[i], 0, 0, Math.Max(probeWidth, 0), fontSize, probeScope, null, inheritedLineHeight: effectiveLineHeight, cbHeight: definiteContentHeight);
                    double outerW = probe.BorderBox.Width + m.Left + m.Right;
                    double outerH = probe.BorderBox.Height + m.Top + m.Bottom;
                    double mainExtent = column ? definiteContentHeight ?? outerH : contentWidth;
                    double crossExtent = column ? contentWidth : definiteContentHeight ?? outerH;
                    string selfAlign = childStyle?.Get("align-self") is { } self && self != "auto" ? self : align;
                    double mainPos = justify switch
                    {
                        "center" => (mainExtent - (column ? outerH : outerW)) / 2,
                        "flex-end" or "end" => mainExtent - (column ? outerH : outerW),
                        _ => 0,
                    };
                    double crossPos = selfAlign switch
                    {
                        "center" => (crossExtent - (column ? outerW : outerH)) / 2,
                        "flex-end" or "end" => crossExtent - (column ? outerW : outerH),
                        _ => 0,
                    };
                    double staticX = contentX + (column ? crossPos : mainPos) + m.Left;
                    double staticY = contentY + (column ? mainPos : crossPos) + m.Top;
                    scope.Items.Add(new(children[i], staticX, staticY, fontSize, childStyle?.Get("position") == "fixed"));
                    i++; continue;
                }
                if (children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock)
                {
                    // Every element child of a flex container is
                    // a flex item in its own right (blockified):
                    // its width, flex basis, grow, shrink and
                    // margins all apply. Only bare text and
                    // anonymous inline wrappers gather into an
                    // anonymous run item. Treating the elements
                    // as one run measured them by their inline
                    // sizes alone -- the Gutenberg search form's
                    // text input (width:100%) kept its control
                    // metrics width, never shrank against its
                    // button, and the button wrapped to a second
                    // line (section 228).
                    if (children[i].Value.Text is null && !children[i].Value.Anonymous)
                    {
                        entries.Add((children[i].Id, children[i], null));
                        i++;
                    }
                    else
                    {
                        var run = new List<TreeDocument<BoxData>.Node>();
                        while (i < children.Count && children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock
                               && (children[i].Value.Text is not null || children[i].Value.Anonymous)) { run.Add(children[i]); i++; }
                        if (!IsWhitespaceOnlyRun(run)) entries.Add(($"flexrun{entries.Count}:{box.Id}", null, run));
                    }
                }
                else { entries.Add((children[i].Id, children[i], null)); i++; }
            }

            var flexItems = new List<FlexItem>();
            var margins = new Dictionary<string, CssEdges<double>>(StringComparer.Ordinal);
            var marginAutos = new Dictionary<string, (bool Left, bool Right, bool Top, bool Bottom)>(StringComparer.Ordinal);
            foreach (var (id, node, run) in entries)
            {
                // Section 196: a column run entry is measured here
                // for its height only and laid out again in the
                // placement loop, so the measure runs against a
                // throwaway scope (its positioned descendants
                // register only in the kept layout).
                if (node is null) { flexItems.Add(new(id, column ? LayoutRun(run!, contentWidth, fontSize, scope: new PositionedScope(), color: style?.Get("color"), lineHeight: effectiveLineHeight, face: FaceOf(style, FontFace.Default), direction: DirectionOf(box, style), whiteSpace: style?.Get("white-space"), wordBreak: style?.Get("word-break"), lineBreak: style?.Get("line-break"), cbHeight: definiteContentHeight, indentSpec: TextIndentOf(style, fontSize, contentWidth)).Height : run!.Sum(r => InlineMaxWidth(r, fontSize, FaceOf(style, FontFace.Default))))); margins[id] = new(0, 0, 0, 0); marginAutos[id] = default; continue; }
                var itemStyle = StyleOf(node);
                var itemFont = FontSize(itemStyle, fontSize);
                var itemContext = Ctx(itemFont, FaceOf(itemStyle, FontFace.Default), contentWidth, contentWidth, 0);
                var m = Edges(itemStyle, "margin", itemContext);
                margins[id] = m;
                marginAutos[id] = (MarginAuto(itemStyle, "left"), MarginAuto(itemStyle, "right"), MarginAuto(itemStyle, "top"), MarginAuto(itemStyle, "bottom"));
                double grow = 0, shrink = 1; string? basisRaw = null;
                if (itemStyle?.Get("flex") is { } flex)
                {
                    try { var parsed = FlexFormatting.ParseShorthand(flex); grow = parsed.Grow; shrink = parsed.Shrink; basisRaw = parsed.Basis; }
                    catch (FormatException) { }
                }
                if (double.TryParse(itemStyle?.Get("flex-grow"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var g)) grow = g;
                if (double.TryParse(itemStyle?.Get("flex-shrink"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) shrink = s;
                basisRaw = itemStyle?.Get("flex-basis") ?? basisRaw;
                // The item's content main size, measured once: the
                // flex base when the basis is auto (row: max-content;
                // column: the laid-out height), and the automatic
                // minimum size's measure when the minimum is auto.
                // Section 196: the column measure's result is a
                // number only -- the item is laid out again for
                // real in the placement loop -- so it runs against
                // a throwaway scope and its positioned descendants
                // register only in the kept layout.
                double? contentMain = null;
                double ContentMain() => contentMain ??= column
                    ? LayoutBox(node, 0, 0, contentWidth, fontSize, new PositionedScope(), null, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight).BorderBox.Height
                    : MaxContentOuter(node, fontSize) - m.Left - m.Right;
                double hypothetical;
                double? basisLength = null;
                if (basisRaw is not null and not "auto")
                {
                    try { basisLength = CssCalc.Parse(basisRaw).ResolveLength(itemContext); } catch (FormatException) { }
                }
                // The basis is a size in the item's box-sizing
                // terms, like the width / height beside it: under
                // content-box sizing it names the content box and
                // the item's border box grows by its padding and
                // border; under border-box it names the border box
                // itself (section 267). Taking the length as the
                // border box unconditionally shrank every
                // content-box item by its main-axis edges.
                var itemPadding = Edges(itemStyle, "padding", itemContext);
                var itemBorder = Edges(itemStyle, "border-width", itemContext);
                if (basisLength is { } b) hypothetical = itemStyle?.Get("box-sizing") == "border-box" ? b
                    : b + (column ? itemPadding.Top + itemPadding.Bottom + itemBorder.Top + itemBorder.Bottom
                                  : itemPadding.Left + itemPadding.Right + itemBorder.Left + itemBorder.Right);
                else if (!column && Length(itemStyle, "width", itemContext) is { } w) hypothetical = itemStyle?.Get("box-sizing") == "border-box" ? w : w + Edges(itemStyle, "padding", itemContext).Left + Edges(itemStyle, "padding", itemContext).Right + Edges(itemStyle, "border-width", itemContext).Left + Edges(itemStyle, "border-width", itemContext).Right;
                else if (column && Length(itemStyle, "height", Ctx(itemFont, FaceOf(itemStyle, FontFace.Default), definiteContentHeight, contentWidth, 0)) is { } h) hypothetical = itemStyle?.Get("box-sizing") == "border-box" ? h : h + Edges(itemStyle, "padding", itemContext).Top + Edges(itemStyle, "padding", itemContext).Bottom + Edges(itemStyle, "border-width", itemContext).Top + Edges(itemStyle, "border-width", itemContext).Bottom;
                else hypothetical = ContentMain();
                double maxMain = (column ? Length(itemStyle, "max-height", Ctx(itemFont, FaceOf(itemStyle, FontFace.Default), definiteContentHeight, contentWidth, 0)) : Length(itemStyle, "max-width", itemContext)) ?? double.PositiveInfinity;
                double? specifiedMin = column ? Length(itemStyle, "min-height", Ctx(itemFont, FaceOf(itemStyle, FontFace.Default), definiteContentHeight, contentWidth, 0)) : Length(itemStyle, "min-width", itemContext);
                // MinMain now carries only a SPECIFIED minimum:
                // the automatic minimum travels separately as
                // AutoMinMain, which floors the resolved size
                // without inflating the base (section 228).
                double minMain = specifiedMin ?? 0;
                double autoMinMain = 0;
                if (specifiedMin is { } sm) minMain = sm;
                else
                {
                    // The automatic minimum size (flexbox section
                    // 4.5): with min-width / min-height auto, an
                    // item does not shrink below its content size
                    // -- a column item's content height, a row
                    // item's min-content width -- unless its
                    // overflow in that axis is not visible, when
                    // the minimum is zero. Capped by the max size.
                    // Without it, a flex:1 item (basis 0) in an
                    // auto-height column container collapsed to
                    // height 0 and the container sized to the
                    // remaining items alone (the Gutenberg body:
                    // its .container vanished and the footer
                    // stacked at the document top).
                    var overflow = (column ? itemStyle?.Get("overflow-y") : itemStyle?.Get("overflow-x")) ?? itemStyle?.Get("overflow");
                    if (overflow is not null and not "visible") autoMinMain = 0;
                    else
                    {
                        double content = column ? ContentMain() : Math.Max(0, MinContentOuter(node, fontSize, style?.Get("white-space")) - m.Left - m.Right);
                        autoMinMain = Math.Min(Math.Max(0, content), maxMain);
                        // The content-based minimum is capped by the
                        // specified size suggestion: the preferred
                        // main size when definite and not automatic
                        // (width for row items, height for column
                        // items -- flex-basis is not the preferred
                        // size). Without the cap an item with a
                        // definite preferred size never shrinks below
                        // its min-content even when the author
                        // constrained it smaller (debian .column:
                        // width:50% with 1024px image content floored
                        // at 1066 where Chrome floors at 682).
                        // autoMinMain is border-box, so a content-box
                        // specified size grows by the item's edges.
                        double? specifiedMain = column
                            ? Length(itemStyle, "height", Ctx(itemFont, FaceOf(itemStyle, FontFace.Default), definiteContentHeight, contentWidth, 0))
                            : Length(itemStyle, "width", itemContext);
                        if (specifiedMain is { } specM)
                        {
                            double specBorder = itemStyle?.Get("box-sizing") == "border-box" ? specM
                                : specM + (column ? itemPadding.Top + itemPadding.Bottom + itemBorder.Top + itemBorder.Bottom
                                                 : itemPadding.Left + itemPadding.Right + itemBorder.Left + itemBorder.Right);
                            autoMinMain = Math.Min(autoMinMain, Math.Max(0, specBorder));
                        }
                    }
                }
                flexItems.Add(new(id, Math.Max(0, hypothetical), grow, shrink, minMain, maxMain, column ? m.Top : m.Left, column ? m.Bottom : m.Right,
                    column ? marginAutos[id].Top : marginAutos[id].Left, column ? marginAutos[id].Bottom : marginAutos[id].Right, autoMinMain));
            }

            // The column container's main size: its height property
            // when it has one; when the height came from OUTSIDE the
            // property -- a forced height (an inset-stretched
            // positioned box, a flex item's resolved size, a
            // stretched cross size) -- the property read finds
            // nothing and the container would size to content,
            // leaving flex-grow items at their hypothetical size
            // (kevlar's #guide-inner-content, flex:1 in a stretched
            // column-flex #guide-content, measured 0 against
            // Chrome's 744). The caller's definite content height
            // is exactly that forced size, already resolved.
            // A min-height floors the column container's used main
            // size the same way: with height auto and content
            // shorter than the minimum, the used size is the
            // minimum and flex-grow distributes into it (the
            // Gutenberg body's min-height:100vh: the flex:1 child
            // fills the viewport height above the footer). When
            // the content is taller, ResolveMain's shrink is
            // clamped by the items' minimum sizes, so the finite
            // floor never compresses content.
            double containerMain = column
                ? Length(style, "height", Ctx(fontSize, FaceOf(style, FontFace.Default), containerCbHeight, contentWidth, 0)) ?? definiteContentHeight ?? Length(style, "min-height", Ctx(fontSize, FaceOf(style, FontFace.Default), containerCbHeight, viewportWidth, viewportHeight)) ?? double.PositiveInfinity
                : contentWidth;
            var resolved = FlexFormatting.ResolveMain(flexItems, containerMain, wrap, mainGap, justify);

            if (column && align == "baseline") note("align-items: baseline in a column flex container falls back to flex-start in this slice.");
            var fragments = new List<Fragment>();
            double lineStart = 0, totalCross = 0, usedMain = 0;
            // The container's own baselines, for a parent that
            // aligns this box by them (an inline-block flex
            // container in a line box, a block reading its last
            // child's baseline): the first baseline of the first
            // line and the last baseline of the last line, tracked
            // as items are placed at their final positions below.
            // Without them the box reported no baseline at all and
            // line layout fell back to its bottom margin edge --
            // the Gutenberg shelf: an inline-block wrapping a flex
            // rail stood one strut-descent taller than its content
            // (section 267).
            double? flexFirstBaseline = null, flexLastBaseline = null;
            for (int line = 0; line < resolved.LineCount; line++)
            {
                var linePlacements = resolved.Placements.Where(p => p.Line == line).ToList();
                var laid = new List<(FlexPlacement Placement, Rect Border, List<Fragment> Fragments, CssEdges<double> Margin, bool CrossAuto, double OffsetX, double OffsetY, double? Baseline, int ScopeStart, int ScopeCount, double? LastBaseline)>();
                foreach (var placement in linePlacements)
                {
                    var entry = entries.Single(e => e.Id == placement.Id);
                    var m = margins[placement.Id];
                    if (entry.Run is not null)
                    {
                        int scopeStart = scope.Items.Count;
                        var (runFragments, runHeight, runLines, rawLines) = LayoutRun(entry.Run, column ? contentWidth : placement.MainSize, fontSize, scope: scope, color: style?.Get("color"), lineHeight: effectiveLineHeight, face: FaceOf(style, FontFace.Default), direction: DirectionOf(box, style), whiteSpace: style?.Get("white-space"), wordBreak: style?.Get("word-break"), lineBreak: style?.Get("line-break"), cbHeight: definiteContentHeight, indentSpec: TextIndentOf(style, fontSize, contentWidth));
                        var runBorder = new Rect(0, 0, column ? contentWidth : placement.MainSize, column ? runHeight : runHeight);
                        // The raw lines include wordless ones (a line
                        // holding only an inline-block or a control);
                        // the line records skip those, and a flex item
                        // that is a lone control still has a baseline.
                        double? runBaseline = rawLines.Count > 0 ? rawLines[0].Baseline : runLines.Count > 0 ? runLines[0].Baseline : null;
                        double? runLastBaseline = rawLines.Count > 0 ? rawLines[^1].Baseline : runLines.Count > 0 ? runLines[^1].Baseline : null;
                        laid.Add((placement, runBorder, runFragments, m, true, 0, 0, runBaseline, scopeStart, scope.Items.Count - scopeStart, runLastBaseline));
                    }
                    else
                    {
                        int scopeStart = scope.Items.Count;
                        var itemLayout = column
                            ? LayoutBox(entry.Node!, 0, 0, contentWidth, fontSize, scope, null, forcedHeight: placement.MainSize, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight)
                            : LayoutBox(entry.Node!, 0, 0, contentWidth, fontSize, scope, null, forcedWidth: placement.MainSize, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight);
                        var itemStyle = StyleOf(entry.Node!);
                        bool crossAuto = column ? Length(itemStyle, "width", widthContext) is null : Length(itemStyle, "height", Ctx(fontSize, FaceOf(itemStyle, FontFace.Default), definiteContentHeight, contentWidth, 0)) is null;
                        // A flex item's baseline is its FIRST line's
                        // baseline (flexbox baseline alignment uses the
                        // first baseline set, unlike inline-blocks, which
                        // use the last); a control with no line boxes
                        // reports its host baseline through LayoutBox.
                        double? itemBaseline = itemLayout.FirstBaseline ?? itemLayout.Baseline;
                        laid.Add((placement, itemLayout.BorderBox, itemLayout.Fragments, m, crossAuto, itemLayout.OffsetX, itemLayout.OffsetY, itemBaseline, scopeStart, scope.Items.Count - scopeStart, itemLayout.Baseline));
                    }
                }
                double lineCross = laid.Count == 0 ? 0 : laid.Max(l => (column ? l.Border.Width : l.Border.Height) + (column ? l.Margin.Left + l.Margin.Right : l.Margin.Top + l.Margin.Bottom));
                // A single-line row container with a definite height
                // sizes its line to the container's content height, so
                // align-items positions items within the full height
                // rather than the tallest item's height.
                if (!column && resolved.LineCount == 1 && Length(style, "height", Ctx(fontSize, FaceOf(style, FontFace.Default), containerCbHeight, viewportWidth, viewportHeight)) is { } definiteH)
                    lineCross = style?.Get("box-sizing") == "border-box" ? Math.Max(0, definiteH - Edges(style, "padding", widthContext).Top - Edges(style, "padding", widthContext).Bottom - Edges(style, "border-width", widthContext).Top - Edges(style, "border-width", widthContext).Bottom) : definiteH;
                // A definite used cross size from outside the height
                // property floors the single line's cross size the
                // same way: a row stretched by its own flex parent
                // (OSM's #content, flex-grown in the body column)
                // has a resolved content height the property read
                // above cannot see. Without this, the stretched
                // item (the #map pane) measured 0 against a 0 line
                // -- the row mirror of the column contentWidth rule
                // below.
                if (!column && resolved.LineCount == 1 && definiteContentHeight is { } forcedCross)
                    lineCross = Math.Max(lineCross, forcedCross);
                // A min-height floors the single line's cross size the
                // same way: the container's used height cannot be
                // smaller, so stretch and alignment work against the
                // floored line. (Without this, an auto-height item in
                // a min-height row kept its natural height -- a
                // browser stretches it into the row -- and the
                // container's extra height sat empty below it.)
                if (!column && resolved.LineCount == 1 && Length(style, "min-height", Ctx(fontSize, FaceOf(style, FontFace.Default), containerCbHeight, viewportWidth, viewportHeight)) is { } minH)
                {
                    double minContent = style?.Get("box-sizing") == "border-box" ? Math.Max(0, minH - Edges(style, "padding", widthContext).Top - Edges(style, "padding", widthContext).Bottom - Edges(style, "border-width", widthContext).Top - Edges(style, "border-width", widthContext).Bottom) : minH;
                    lineCross = Math.Max(lineCross, minContent);
                }
                // A single-line COLUMN container's line takes the
                // container's content width: the cross size is
                // resolved before the items are laid out (a
                // block-filled container is definite, a
                // shrink-to-fit one already equals its widest
                // item), so stretch and alignment work against
                // the full width rather than the widest item's
                // natural width -- the mirror of the two rules
                // above. Without it, a shrink-to-fit item (an
                // inline-flex label in a Codex radio row,
                // section 226) kept its natural width inside a
                // full-width column container: the line measured
                // the item, so there was nothing to stretch to.
                if (column && resolved.LineCount == 1)
                    lineCross = contentWidth;
                // Baseline alignment (row direction): every item's
                // first baseline lands on one shared line baseline,
                // placed at the deepest item baseline measured from the
                // items' margin-box tops. An item with no baseline uses
                // its bottom margin edge (the synthesized baseline).
                double lineBaseline = 0;
                if (!column && align == "baseline" && laid.Count > 0)
                {
                    double BaselineFromMarginTop((FlexPlacement Placement, Rect Border, List<Fragment> Fragments, CssEdges<double> Margin, bool CrossAuto, double OffsetX, double OffsetY, double? Baseline, int ScopeStart, int ScopeCount, double? LastBaseline) l)
                        => l.Margin.Top + (l.Baseline ?? (l.Border.Height + l.Margin.Bottom));
                    lineBaseline = laid.Max(BaselineFromMarginTop);
                    double belowBaseline = Math.Max(0, laid.Max(l => l.Margin.Top + l.Border.Height + l.Margin.Bottom - BaselineFromMarginTop(l)));
                    lineCross = Math.Max(lineCross, lineBaseline + belowBaseline);
                }
                int scopeShift = 0;
                foreach (var (placement, border, itemFragments, m, crossAuto, offsetX, offsetY, itemBaseline, scopeStart, scopeCount, itemLastBaseline) in laid)
                {
                    int scopeShiftBefore = scopeShift;
                    double? effFirstBaseline = itemBaseline, effLastBaseline = itemLastBaseline;
                    double crossSize = column ? border.Width : border.Height;
                    double crossMarginStart = column ? m.Left : m.Top, crossMarginEnd = column ? m.Right : m.Bottom;
                    // Cross-axis auto margins absorb the line's free
                    // cross space and pre-empt alignment and stretch
                    // for the item (flexbox section 9.7; the main
                    // axis is resolved inside ResolveMain, section
                    // 208): both auto margins share the space (the
                    // item centres), a single one takes it all.
                    var autos = marginAutos[placement.Id];
                    bool crossStartAuto = column ? autos.Left : autos.Top;
                    bool crossEndAuto = column ? autos.Right : autos.Bottom;
                    bool crossAutoMargins = crossStartAuto || crossEndAuto;
                    if (crossAutoMargins)
                    {
                        double freeCross = lineCross - crossSize
                            - (crossStartAuto ? 0 : crossMarginStart) - (crossEndAuto ? 0 : crossMarginEnd);
                        if (freeCross > 0)
                        {
                            if (crossStartAuto) crossMarginStart = crossEndAuto ? freeCross / 2 : freeCross;
                            if (crossEndAuto) crossMarginEnd = crossStartAuto ? freeCross / 2 : freeCross;
                        }
                    }
                    // The item's own align-self overrides the
                    // container's align-items for its alignment
                    // and stretching: an align-self:flex-start
                    // item in a stretch container keeps its
                    // natural cross size (the Codex label beside
                    // its stretching siblings, section 226).
                    // 'normal', the initial value, behaves as
                    // stretch for a flex item, as in a browser.
                    var alignEntry = entries.Single(e => e.Id == placement.Id);
                    var alignNode = alignEntry.Node ?? (alignEntry.Run is { Count: 1 } onlyRun && onlyRun[0].Value.Text is null ? onlyRun[0] : null);
                    string itemAlign = alignNode is not null && StyleOf(alignNode)?.Get("align-self") is { } selfRaw && selfRaw != "auto"
                        ? selfRaw switch { "normal" => "stretch", "self-start" => "flex-start", "self-end" => "flex-end", _ => selfRaw }
                        : align;
                    double alignOffset = crossAutoMargins ? 0 : itemAlign switch
                    {
                        "center" => (lineCross - crossMarginStart - crossMarginEnd - crossSize) / 2,
                        "flex-end" or "end" => lineCross - crossMarginStart - crossMarginEnd - crossSize,
                        "baseline" when !column => lineBaseline - crossMarginStart - (itemBaseline ?? (crossSize + crossMarginEnd)),
                        _ => 0.0
                    };
                    double finalMain = (column ? contentY : contentX) + placement.MainOffset;
                    double finalCross = (column ? contentX : contentY) + lineStart + alignOffset + crossMarginStart;
                    var effBorder = border;
                    var effFragments = itemFragments;
                    double effOffsetX = offsetX, effOffsetY = offsetY;
                    bool relaidStretch = false;
                    if (itemAlign == "stretch" && crossAuto && !crossAutoMargins)
                    {
                        double stretchedSize = Math.Max(0, lineCross - crossMarginStart - crossMarginEnd);
                        var stretchEntry = entries.Single(e => e.Id == placement.Id);
                        // A run entry holding exactly one element (an
                        // inline-level flex item -- a <button> is the
                        // common case) stretches by relayout like a
                        // block item; the run's synthetic id matches
                        // no fragment, so without this the fallback
                        // below silently leaves it unstretched. A
                        // multi-node run (bare text and friends)
                        // keeps the fallback.
                        var itemNode = stretchEntry.Node ?? (stretchEntry.Run is { Count: 1 } singleRun && singleRun[0].Value.Text is null ? singleRun[0] : null);
                        if (itemNode is not null && Math.Abs(stretchedSize - crossSize) > 0.01)
                        {
                            // Lay the item out AT its stretched cross
                            // size. Resizing only the item's own
                            // fragment afterwards (the path below, kept
                            // for run items) leaves its subtree sized
                            // for the natural cross size: a stretched
                            // column-flex item's flex-grow children
                            // measured 0 inside a fragment that
                            // reported the full stretched height
                            // (kevlar's #guide-inner-content inside
                            // the stretched #guide-content: fragment
                            // 800, child 0, Chrome 744).
                            // Section 196: the natural layout above
                            // is discarded, so its positioned
                            // registrations are replaced in place by
                            // the stretched layout's (later items'
                            // registrations keep their order after
                            // it).
                            BoxLayout relaid = null!;
                            scopeShift += ReplaceScopeRange(scope, scopeStart + scopeShift, scopeCount, () => relaid = column
                                ? LayoutBox(itemNode, 0, 0, contentWidth, fontSize, scope, null, forcedHeight: placement.MainSize, forcedWidth: stretchedSize, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight)
                                : LayoutBox(itemNode, 0, 0, contentWidth, fontSize, scope, null, forcedWidth: placement.MainSize, forcedHeight: stretchedSize, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight));
                            effBorder = relaid.BorderBox;
                            effFragments = relaid.Fragments;
                            effOffsetX = relaid.OffsetX; effOffsetY = relaid.OffsetY;
                            effFirstBaseline = relaid.FirstBaseline ?? relaid.Baseline;
                            effLastBaseline = relaid.Baseline;
                            relaidStretch = true;
                        }
                    }
                    double dx = (column ? finalCross : finalMain) - effBorder.X + effOffsetX;
                    double dy = (column ? finalMain : finalCross) - effBorder.Y + effOffsetY;
                    var translated = Translate(effFragments, dx, dy);
                    if (itemAlign == "stretch" && crossAuto && !relaidStretch && !crossAutoMargins)
                    {
                        int own = translated.FindIndex(f => f.BoxId == placement.Id);
                        if (own >= 0)
                        {
                            var f = translated[own];
                            double stretched = Math.Max(0, lineCross - crossMarginStart - crossMarginEnd);
                            translated[own] = column
                                ? f with { BorderBox = new Rect(f.BorderBox.X, f.BorderBox.Y, stretched, f.BorderBox.Height), ContentBox = new Rect(f.ContentBox.X, f.ContentBox.Y, Math.Max(0, stretched - (f.BorderBox.Width - f.ContentBox.Width)), f.ContentBox.Height), PaddingBox = f.PaddingBox is { } padByX ? new Rect(padByX.X, padByX.Y, Math.Max(0, stretched - (f.BorderBox.Width - padByX.Width)), padByX.Height) : null }
                                : f with { BorderBox = new Rect(f.BorderBox.X, f.BorderBox.Y, f.BorderBox.Width, stretched), ContentBox = new Rect(f.ContentBox.X, f.ContentBox.Y, f.ContentBox.Width, Math.Max(0, stretched - (f.BorderBox.Height - f.ContentBox.Height))), PaddingBox = f.PaddingBox is { } padByY ? new Rect(padByY.X, padByY.Y, padByY.Width, Math.Max(0, stretched - (f.BorderBox.Height - padByY.Height))) : null };
                        }
                    }
                    fragments.AddRange(translated);
                    TranslateScopeRange(scope, scopeStart + scopeShiftBefore, scopeCount + (scopeShift - scopeShiftBefore), dx, dy);
                    // The item's baselines at its final position:
                    // the container's first baseline is the first
                    // placed item's that has one; its last baseline
                    // is overwritten by every later placed item, so
                    // the last line's last item with a baseline
                    // wins, in document order.
                    if (effLastBaseline is { } placedLast)
                    {
                        if (flexFirstBaseline is null && effFirstBaseline is { } placedFirst)
                            flexFirstBaseline = effBorder.Y + placedFirst + dy;
                        flexLastBaseline = effBorder.Y + placedLast + dy;
                    }
                    usedMain = Math.Max(usedMain, placement.MainOffset + placement.MainSize + (column ? m.Bottom : m.Right));
                }
                lineStart += lineCross + crossGap;
                totalCross = lineStart - (resolved.LineCount > 0 ? crossGap : 0);
            }
            return (column ? usedMain : totalCross, fragments, flexLastBaseline, flexFirstBaseline);
        }

        // ----- grid -----

        /// <summary>Parses grid-template-areas into a name ->
        /// (row, column, row span, column span) map with the grid's
        /// row and column counts. Null when the value is absent,
        /// 'none', or ragged (rows of unequal length invalidate the
        /// whole value, as they do in a browser).</summary>
        private (int Rows, int Columns, Dictionary<string, (int Row, int Col, int RowSpan, int ColSpan)> Map)? ParseGridAreas(string? raw)
        {
            if (raw is null || raw == "none") return null;
            var rows = new List<string[]>();
            foreach (var token in CssShorthand.Tokenize(raw))
            {
                if (token.Length < 2 || (token[0] != '"' && token[0] != '\'')) return null;
                rows.Add(token[1..^1].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
            }
            if (rows.Count == 0 || rows[0].Length == 0 || rows.Any(r => r.Length != rows[0].Length)) return null;
            var bounds = new Dictionary<string, (int MinR, int MinC, int MaxR, int MaxC)>(StringComparer.Ordinal);
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var name = rows[r][c];
                    if (name.All(ch => ch == '.')) continue;
                    if (bounds.TryGetValue(name, out var b)) bounds[name] = (Math.Min(b.MinR, r), Math.Min(b.MinC, c), Math.Max(b.MaxR, r), Math.Max(b.MaxC, c));
                    else bounds[name] = (r, c, r, c);
                }
            var map = bounds.ToDictionary(kv => kv.Key, kv => (kv.Value.MinR, kv.Value.MinC, kv.Value.MaxR - kv.Value.MinR + 1, kv.Value.MaxC - kv.Value.MinC + 1), StringComparer.Ordinal);
            return (rows.Count, rows[0].Length, map);
        }

        /// <summary>Resolves one axis of an item's placement from
        /// its start and end line values (the grid-row-start /
        /// grid-row-end or grid-column-start / grid-column-end
        /// longhands the cascade expanded the shorthands into):
        /// a line number (1-based; negative counts back from the
        /// explicit grid's end line), a 'span N', a named area's
        /// lines (including the implicit foo-start / foo-end line
        /// names an area generates), or a named template line --
        /// bare (the first line carrying the name; on the end side,
        /// the first such line after the start), or with an ordinal
        /// ('content-start 2' / '2 content-start': the Nth line
        /// carrying the name). Returns the 0-based start line (null
        /// when the axis is automatic) and the span. A 'span' with a
        /// name still reads as span 1: spanning TO a named line is
        /// not modelled.</summary>
        private (int? Start, int Span) GridAxis(ComputedStyle? itemStyle, string axis, (int Rows, int Columns, Dictionary<string, (int Row, int Col, int RowSpan, int ColSpan)> Map)? areas, IReadOnlyList<IReadOnlyList<string>>? lineNames = null, int trackCount = 0)
        {
            string? startRaw = itemStyle?.Get($"grid-{axis}-start");
            string? endRaw = itemStyle?.Get($"grid-{axis}-end");
            int? start = null, end = null;
            int span = 1;
            bool startSpan = false;
            // The line index (0-based) of the ordinal-th line
            // carrying the name (ordinal 1-based; a negative ordinal
            // counts back from the last carrier), or null.
            int? NamedLine(string name, int ordinal, int after = -1)
            {
                if (lineNames is null) return null;
                if (ordinal < 0)
                {
                    int seen = 0;
                    for (int i = lineNames.Count - 1; i > after; i--)
                        if (lineNames[i].Contains(name) && ++seen == -ordinal) return i;
                    return null;
                }
                int count = 0;
                for (int i = after + 1; i < lineNames.Count; i++)
                    if (lineNames[i].Contains(name) && ++count == ordinal) return i;
                return null;
            }
            void Parse(string? raw, bool isStart)
            {
                if (raw is null) return;
                var value = raw.Trim();
                if (value.Length == 0 || value == "auto") return;
                if (value.StartsWith("span", StringComparison.Ordinal))
                {
                    if (int.TryParse(value[4..].Trim(), out int n) && n > 0) { if (isStart) { span = n; startSpan = true; } else span = n; }
                    return;
                }
                if (int.TryParse(value, out int line))
                {
                    if (line > 0) { if (isStart) start = line - 1; else end = line - 1; }
                    else if (line < 0 && trackCount > 0)
                    {
                        int resolved = trackCount + 1 + line;
                        if (resolved >= 0) { if (isStart) start = resolved; else end = resolved; }
                    }
                    return;
                }
                // A named area contributes its lines on this axis;
                // the implicit <area>-start / <area>-end line names
                // resolve through the same rect.
                string areaName = value;
                bool areaEnd = false, areaSuffix = false;
                if (areas is { } a0)
                {
                    if (!a0.Map.ContainsKey(areaName) && value.EndsWith("-start", StringComparison.Ordinal)) { areaName = value[..^6]; areaSuffix = true; }
                    else if (!a0.Map.ContainsKey(areaName) && value.EndsWith("-end", StringComparison.Ordinal)) { areaName = value[..^4]; areaEnd = true; areaSuffix = true; }
                    if (a0.Map.TryGetValue(areaName, out var rect))
                    {
                        int rectStart = axis == "row" ? rect.Row : rect.Col;
                        int rectEnd = axis == "row" ? rect.Row + rect.RowSpan : rect.Col + rect.ColSpan;
                        // An explicit -start/-end suffix names that
                        // line on either side; a bare area name
                        // contributes its start line to the start
                        // side and its end line to the end side.
                        int areaLine = areaSuffix ? (areaEnd ? rectEnd : rectStart) : (isStart ? rectStart : rectEnd);
                        if (isStart) start = areaLine; else end = areaLine;
                        return;
                    }
                }
                // A named template line, bare or with an ordinal on
                // either side of the name. On the end side a bare
                // name reads as the first carrier after the start
                // line, so 'content-start / content-end' and a
                // repeated same-name pair span the named track.
                var tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                string? name = null;
                int ordinal = 1;
                if (tokens.Length == 1) name = tokens[0];
                else if (tokens.Length == 2 && int.TryParse(tokens[0], out int o1)) { name = tokens[1]; ordinal = o1; }
                else if (tokens.Length == 2 && int.TryParse(tokens[1], out int o2)) { name = tokens[0]; ordinal = o2; }
                if (name is not null && NamedLine(name, ordinal, isStart ? -1 : start ?? -1) is { } named)
                {
                    if (isStart) start = named; else end = named;
                }
            }
            Parse(startRaw, true);
            Parse(endRaw, false);
            if (start is { } s && end is { } e && e > s) span = e - s;
            else if (start is null && end is { } e2) start = Math.Max(0, e2 - span);
            else if (startSpan && start is null) span = Math.Max(1, span);
            return (start, Math.Max(1, span));
        }

        private (double Height, List<Fragment> Fragments, double? LastBaseline, double? FirstBaseline) LayoutGridChildren(TreeDocument<BoxData>.Node box, ComputedStyle? style, double contentX, double contentY, double contentWidth, double fontSize, PositionedScope scope, double? definiteContentHeight = null, string? effectiveLineHeight = null)
        {
            var widthContext = Ctx(fontSize, FaceOf(style, FontFace.Default), contentWidth, viewportWidth, viewportHeight);
            var (rowGap, columnGap) = Gaps(style, widthContext);
            var entries = new List<(TreeDocument<BoxData>.Node? Node, List<TreeDocument<BoxData>.Node>? Run, double MaxContent)>();
            var children = box.Children;
            for (int i = 0; i < children.Count;)
            {
                var childStyle = StyleOf(children[i]);
                if (children[i].Value.Text is null && IsPositionedOutOfFlow(childStyle))
                {
                    var m = Edges(childStyle, "margin", Ctx(FontSize(childStyle, fontSize), FaceOf(childStyle, FontFace.Default), contentWidth, contentWidth, 0));
                    scope.Items.Add(new(children[i], contentX + m.Left, contentY + m.Top, fontSize, childStyle?.Get("position") == "fixed"));
                    i++; continue;
                }
                if (children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock)
                {
                    var run = new List<TreeDocument<BoxData>.Node>();
                    while (i < children.Count && children[i].Value.Kind is BoxKind.Inline or BoxKind.InlineBlock) { run.Add(children[i]); i++; }
                    if (!IsWhitespaceOnlyRun(run)) entries.Add((null, run, run.Sum(r => InlineMaxWidth(r, fontSize, FaceOf(style, FontFace.Default)))));
                }
                else { entries.Add((children[i], null, MaxContentOuter(children[i], fontSize))); i++; }
            }

            // ---- placement ----
            var areas = ParseGridAreas(style?.Get("grid-template-areas"));
            IReadOnlyList<GridTrack>? colTemplate = null, rowTemplate = null;
            IReadOnlyList<IReadOnlyList<string>>? colLineNames = null, rowLineNames = null;
            bool colTemplateFailed = false, colAutoFit = false, rowAutoFit = false;
            if (style?.Get("grid-template-columns") is { } colRaw && colRaw != "none")
            {
                try { (colTemplate, colLineNames, colAutoFit) = GridFormatting.ParseTemplateLines(colRaw, widthContext, contentWidth, columnGap); }
                catch (FormatException) { note($"grid-template-columns '{colRaw}' is not supported in this slice; a single column is used."); colTemplateFailed = true; }
            }
            if (style?.Get("grid-template-rows") is { } rowRaw && rowRaw != "none")
            {
                try { (rowTemplate, rowLineNames, rowAutoFit) = GridFormatting.ParseTemplateLines(rowRaw, widthContext, definiteContentHeight ?? double.PositiveInfinity, rowGap); }
                catch (FormatException) { note($"grid-template-rows '{rowRaw}' is not supported; rows size to content."); }
            }
            if (colTemplateFailed || (colTemplate is null && areas is null))
            {
                // The historical fallback: one full-width column,
                // items stacked in order -- kept for templates the
                // parser still cannot read, and for a grid with no
                // columns template and no areas at all.
                if (!colTemplateFailed) note("Grid container without grid-template-columns gets a single column in this slice.");
                var single = new List<GridTrack> { new(GridTrackKind.Fixed, contentWidth) };
                var stacked = LayoutGridStacked(box, entries, single, contentX, contentY, contentWidth, fontSize, scope, definiteContentHeight, rowGap, columnGap, style, effectiveLineHeight);
                return (stacked.Height, stacked.Fragments, null, null);
            }
            int columns = Math.Max(colTemplate?.Count ?? 0, areas?.Columns ?? 0);
            if (columns == 0) columns = 1;
            var placed = new (int Row, int Col, int RowSpan, int ColSpan)[entries.Count];
            var occupancy = new List<bool[]>();
            void EnsureRows(int count) { while (occupancy.Count < count) occupancy.Add(new bool[columns]); }
            bool Free(int r, int c, int rs, int cs)
            {
                if (c + cs > columns) return false;
                EnsureRows(r + rs);
                for (int rr = r; rr < r + rs; rr++) for (int cc = c; cc < c + cs; cc++) if (occupancy[rr][cc]) return false;
                return true;
            }
            void Mark(int r, int c, int rs, int cs)
            {
                EnsureRows(r + rs);
                for (int rr = r; rr < r + rs; rr++) for (int cc = c; cc < c + cs; cc++) occupancy[rr][cc] = true;
            }
            var axes = new (int? RowStart, int RowSpan, int? ColStart, int ColSpan)[entries.Count];
            for (int index = 0; index < entries.Count; index++)
            {
                var itemStyle = entries[index].Node is { } n ? StyleOf(n) : null;
                var (rowStart, rowSpan) = GridAxis(itemStyle, "row", areas, rowLineNames, rowTemplate?.Count ?? areas?.Rows ?? 0);
                var (colStart, colSpan) = GridAxis(itemStyle, "column", areas, colLineNames, colTemplate?.Count ?? areas?.Columns ?? 0);
                axes[index] = (rowStart, rowSpan, colStart, colSpan);
            }
            // Fully placed items first, then one-axis items, then
            // automatic items in row-major flow order.
            for (int index = 0; index < entries.Count; index++)
            {
                var a = axes[index];
                if (a.RowStart is { } r && a.ColStart is { } c)
                {
                    int cs = Math.Min(a.ColSpan, columns - Math.Min(c, columns - 1));
                    placed[index] = (r, Math.Min(c, columns - 1), a.RowSpan, Math.Max(1, cs));
                    Mark(placed[index].Row, placed[index].Col, placed[index].RowSpan, placed[index].ColSpan);
                }
            }
            for (int index = 0; index < entries.Count; index++)
            {
                var a = axes[index];
                if (a.RowStart is not null && a.ColStart is not null) continue;
                if (a.RowStart is { } r)
                {
                    int cs = Math.Min(a.ColSpan, columns);
                    int found = -1;
                    for (int c = 0; c + cs <= columns; c++) if (Free(r, c, a.RowSpan, cs)) { found = c; break; }
                    if (found < 0) found = 0;
                    placed[index] = (r, found, a.RowSpan, cs);
                    Mark(r, found, a.RowSpan, cs);
                }
                else if (a.ColStart is { } c0)
                {
                    int cs = Math.Min(a.ColSpan, columns - Math.Min(c0, columns - 1));
                    int col = Math.Min(c0, columns - 1);
                    int row = 0;
                    while (!Free(row, col, a.RowSpan, Math.Max(1, cs))) row++;
                    placed[index] = (row, col, a.RowSpan, Math.Max(1, cs));
                    Mark(row, col, a.RowSpan, Math.Max(1, cs));
                }
            }
            int cursorRow = 0, cursorCol = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                var a = axes[index];
                if (a.RowStart is not null || a.ColStart is not null) continue;
                int cs = Math.Min(a.ColSpan, columns), rs = a.RowSpan;
                int r = cursorRow, c = cursorCol;
                while (true)
                {
                    if (c + cs > columns) { r++; c = 0; continue; }
                    if (Free(r, c, rs, cs)) break;
                    c++;
                }
                placed[index] = (r, c, rs, cs);
                Mark(r, c, rs, cs);
                cursorRow = r; cursorCol = c + cs;
            }
            int rowCount = Math.Max(Math.Max(occupancy.Count, rowTemplate?.Count ?? 0), areas?.Rows ?? 0);

            // ---- column sizing ----
            IReadOnlyList<GridTrack> colTracks = colTemplate ?? Enumerable.Repeat(new GridTrack(GridTrackKind.Auto), columns).ToArray();
            // Areas can name more columns than the template lists;
            // those columns are implicit tracks, sized as the
            // grid-auto-columns initial value (auto) -- the same
            // padding the row axis applies to its template below.
            if (colTracks.Count < columns) colTracks = colTracks.Concat(Enumerable.Repeat(new GridTrack(GridTrackKind.Auto), columns - colTracks.Count)).ToArray();
            // repeat(auto-fit, ...) collapses the tracks no item
            // occupies (T4): unoccupied columns become zero-width
            // fixed tracks before sizing, so fr distribution only
            // sees live tracks, while line numbers stay stable for
            // explicitly placed items. auto-fill keeps its empties
            // (no flag, no collapse). A gap adjoining a collapsed
            // track collapses with it (trackX/CellWidth below).
            var collapsedCols = new HashSet<int>();
            if (colAutoFit)
            {
                var occupied = new bool[columns];
                foreach (var p in placed) for (int oc = p.Col; oc < p.Col + p.ColSpan && oc < columns; oc++) occupied[oc] = true;
                var adjusted = colTracks.ToList();
                for (int cc = 0; cc < columns && cc < adjusted.Count; cc++)
                    if (!occupied[cc]) { adjusted[cc] = new(GridTrackKind.Fixed, 0); collapsedCols.Add(cc); }
                colTracks = adjusted;
            }
            (double Min, double Max) ColMeasure(int col)
            {
                double min = 0, max = 0;
                for (int index = 0; index < entries.Count; index++)
                {
                    if (placed[index].Col != col || placed[index].ColSpan != 1) continue;
                    var e = entries[index];
                    double itemMin = e.Node is { } n ? MinContentOuter(n, fontSize, style?.Get("white-space")) : e.Run!.Sum(r => InlineMinWidth(r, fontSize, FaceOf(style, FontFace.Default), style?.Get("white-space")));
                    min = Math.Max(min, itemMin);
                    max = Math.Max(max, e.MaxContent);
                }
                return (min, max);
            }
            // Sizing sees the gaps the collapsed tracks gave up:
            // ResolveTracks subtracts a gap per track pair, so the
            // available size is widened by the collapsed pairs'
            // share (trackX/CellWidth already place the live gaps).
            int liveColGaps = 0;
            for (int c = 1; c < colTracks.Count; c++) if (!collapsedCols.Contains(c - 1) && !collapsedCols.Contains(c)) liveColGaps++;
            double colAvail = contentWidth + (colTracks.Count - 1 - liveColGaps) * columnGap;
            var trackWidths = GridFormatting.ResolveTracks(colTracks, colAvail, columnGap, ColMeasure, GridStretchAllowed(style, "justify-content"));
            var trackX = new double[columns];
            for (int c = 1; c < columns; c++) trackX[c] = trackX[c - 1] + trackWidths[c - 1] + (collapsedCols.Contains(c - 1) || collapsedCols.Contains(c) ? 0 : columnGap);
            double CellWidth(int index)
            {
                double w = 0;
                for (int c = placed[index].Col; c < placed[index].Col + placed[index].ColSpan; c++) w += trackWidths[c];
                int gaps = 0;
                for (int c = placed[index].Col + 1; c < placed[index].Col + placed[index].ColSpan; c++)
                    if (!collapsedCols.Contains(c - 1) && !collapsedCols.Contains(c)) gaps++;
                return w + columnGap * gaps;
            }

            // ---- item measure at final widths (drives row sizing) ----
            var natural = new (BoxLayout? Layout, double RunHeight, List<Fragment>? RunFragments, CssEdges<double> Margin, int ScopeStart, int ScopeCount)[entries.Count];
            for (int index = 0; index < entries.Count; index++)
            {
                var e = entries[index];
                double cellW = CellWidth(index);
                int scopeStart = scope.Items.Count;
                if (e.Run is not null)
                {
                    var (runFragments, runHeight, _, _) = LayoutRun(e.Run, cellW, fontSize, scope: scope, color: style?.Get("color"), lineHeight: effectiveLineHeight, face: FaceOf(style, FontFace.Default), direction: DirectionOf(box, style), whiteSpace: style?.Get("white-space"), wordBreak: style?.Get("word-break"), lineBreak: style?.Get("line-break"), cbHeight: definiteContentHeight, indentSpec: TextIndentOf(style, fontSize, cellW));
                    natural[index] = (null, runHeight, runFragments, default, scopeStart, scope.Items.Count - scopeStart);
                }
                else
                {
                    var itemLayout = LayoutBox(e.Node!, 0, 0, cellW, fontSize, scope, null, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight);
                    var itemStyle = StyleOf(e.Node!);
                    var m = Edges(itemStyle, "margin", Ctx(FontSize(itemStyle, fontSize), FaceOf(itemStyle, FontFace.Default), cellW, cellW, 0));
                    natural[index] = (itemLayout, 0, null, m, scopeStart, scope.Items.Count - scopeStart);
                }
            }
            double NaturalHeight(int index) => natural[index].Layout is { } l
                ? l.BorderBox.Height + natural[index].Margin.Top + natural[index].Margin.Bottom
                : natural[index].RunHeight;

            // ---- row sizing ----
            IReadOnlyList<GridTrack> rowTracks = rowTemplate ?? Enumerable.Repeat(new GridTrack(GridTrackKind.Auto), rowCount).ToArray();
            if (rowTracks.Count < rowCount) rowTracks = rowTracks.Concat(Enumerable.Repeat(new GridTrack(GridTrackKind.Auto), rowCount - rowTracks.Count)).ToArray();
            // Row-axis mirror of the auto-fit column collapse
            // above: grid-auto-flow rarely leaves row holes, but
            // an explicitly placed item can skip a row, and an
            // auto-fit rows template must collapse it the same
            // way rather than size it.
            var collapsedRows = new HashSet<int>();
            if (rowAutoFit)
            {
                var rowOccupied = new bool[rowCount];
                foreach (var p in placed) for (int rr = p.Row; rr < p.Row + p.RowSpan && rr < rowCount; rr++) rowOccupied[rr] = true;
                var rowAdjusted = rowTracks.ToList();
                for (int rr = 0; rr < rowCount && rr < rowAdjusted.Count; rr++)
                    if (!rowOccupied[rr]) { rowAdjusted[rr] = new(GridTrackKind.Fixed, 0); collapsedRows.Add(rr); }
                rowTracks = rowAdjusted;
            }
            (double Min, double Max) RowMeasure(int row)
            {
                double h = 0;
                for (int index = 0; index < entries.Count; index++)
                    if (placed[index].Row == row && placed[index].RowSpan == 1) h = Math.Max(h, NaturalHeight(index));
                return (h, h);
            }
            // Row-axis mirror of the collapsed-gap widening above.
            int liveRowGaps = 0;
            for (int r = 1; r < rowTracks.Count; r++) if (!collapsedRows.Contains(r - 1) && !collapsedRows.Contains(r)) liveRowGaps++;
            double rowAvail = (definiteContentHeight ?? double.PositiveInfinity) + (rowTracks.Count - 1 - liveRowGaps) * rowGap;
            var rowHeights = GridFormatting.ResolveTracks(rowTracks, rowAvail, rowGap, RowMeasure, GridStretchAllowed(style, "align-content"));
            var rowY = new double[rowCount];
            for (int r = 1; r < rowCount; r++) rowY[r] = rowY[r - 1] + rowHeights[r - 1] + (collapsedRows.Contains(r - 1) || collapsedRows.Contains(r) ? 0 : rowGap);
            double CellHeight(int index)
            {
                double h = 0;
                for (int r = placed[index].Row; r < placed[index].Row + placed[index].RowSpan && r < rowCount; r++) h += rowHeights[r];
                int gaps = 0;
                for (int r = placed[index].Row + 1; r < placed[index].Row + placed[index].RowSpan; r++)
                    if (!collapsedRows.Contains(r - 1) && !collapsedRows.Contains(r)) gaps++;
                return h + rowGap * gaps;
            }

            // ---- final layout: stretch auto-sized items to their
            // area, translate everything into place ----
            var fragments = new List<Fragment>();
            int scopeShift = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                var e = entries[index];
                int scopeShiftBefore = scopeShift;
                double cellX = contentX + trackX[placed[index].Col], cellY = contentY + rowY[placed[index].Row];
                double cellW = CellWidth(index), cellH = CellHeight(index);
                if (e.Run is not null)
                {
                    fragments.AddRange(Translate(natural[index].RunFragments!, cellX, cellY));
                    TranslateScopeRange(scope, natural[index].ScopeStart + scopeShift, natural[index].ScopeCount, cellX, cellY);
                    continue;
                }
                var itemStyle = StyleOf(e.Node!);
                var m = natural[index].Margin;
                var laidItem = natural[index].Layout!;
                // Stretch: an item whose height is auto fills its
                // area (the default align-self), re-laid at the
                // area height; one whose height is definite keeps
                // it and aligns to the area's start.
                var heightContext = Ctx(FontSize(itemStyle, fontSize), FaceOf(itemStyle, FontFace.Default), definiteContentHeight, cellW, 0);
                if (Length(itemStyle, "height", heightContext) is null && Math.Abs(cellH - m.Top - m.Bottom - laidItem.BorderBox.Height) > 0.01 && cellH - m.Top - m.Bottom > laidItem.BorderBox.Height)
                {
                    // Section 196: the natural layout is discarded,
                    // so its positioned registrations are replaced
                    // in place by the stretched layout's.
                    BoxLayout relaidItem = null!;
                    scopeShift += ReplaceScopeRange(scope, natural[index].ScopeStart + scopeShift, natural[index].ScopeCount, () => relaidItem = LayoutBox(e.Node!, 0, 0, cellW, fontSize, scope, null, forcedHeight: Math.Max(0, cellH - m.Top - m.Bottom), inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight));
                    laidItem = relaidItem;
                }
                double itemDx = cellX + m.Left - laidItem.BorderBox.X + laidItem.OffsetX;
                // justify-self on the inline axis (the container's
                // justify-items is the default): a non-stretch item
                // keeps its own width inside the area and aligns
                // within it. Start and stretch leave it at the
                // area's inline-start edge -- a width:auto block
                // item already fills the area, so its shift
                // computes to zero. (Render-fixes batch 2, cluster
                // J4: Mozilla's flag button sits justify-self:end
                // in a full-width named row.)
                var justifySelf = itemStyle?.Get("justify-self");
                if (justifySelf is null || justifySelf.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
                    justifySelf = style?.Get("justify-items");
                double justifyShift = justifySelf?.Trim().ToLowerInvariant() switch
                {
                    "end" or "self-end" or "right" => Math.Max(0, cellW - m.Left - m.Right - laidItem.BorderBox.Width),
                    "center" => Math.Max(0, (cellW - m.Left - m.Right - laidItem.BorderBox.Width) / 2),
                    _ => 0,
                };
                itemDx += justifyShift;
                double itemDy = cellY + m.Top - laidItem.BorderBox.Y + laidItem.OffsetY;
                fragments.AddRange(Translate(laidItem.Fragments, itemDx, itemDy));
                TranslateScopeRange(scope, natural[index].ScopeStart + scopeShiftBefore, natural[index].ScopeCount + (scopeShift - scopeShiftBefore), itemDx, itemDy);
            }
            double height = rowCount == 0 ? 0 : rowY[rowCount - 1] + rowHeights[rowCount - 1];
            return (height, fragments, null, null);
        }

        /// <summary>Whether the grid stretch-auto-tracks step
        /// (section 249) applies on one axis: the container's
        /// content alignment for the axis -- justify-content for
        /// columns, align-content for rows -- is unset, normal
        /// or stretch. Any other value takes the free space for
        /// alignment, which NCT does not distribute, so the
        /// tracks stay at their sized values packed at the
        /// start.</summary>
        private static bool GridStretchAllowed(ComputedStyle? style, string property)
        {
            var value = style?.Get(property)?.Trim().ToLowerInvariant();
            return value is null or "" or "normal" or "stretch";
        }

        /// <summary>The pre-areas grid behaviour, kept as the
        /// fallback for a columns template the parser cannot read:
        /// one full-width column, items stacked in order, rows sized
        /// by content.</summary>
        private (double Height, List<Fragment> Fragments) LayoutGridStacked(TreeDocument<BoxData>.Node box, List<(TreeDocument<BoxData>.Node? Node, List<TreeDocument<BoxData>.Node>? Run, double MaxContent)> entries, IReadOnlyList<GridTrack> tracks, double contentX, double contentY, double contentWidth, double fontSize, PositionedScope scope, double? definiteContentHeight, double rowGap, double columnGap, ComputedStyle? style, string? effectiveLineHeight = null)
        {
            int columns = tracks.Count;
            var trackWidths = GridFormatting.ResolveTracks(tracks, contentWidth, columnGap, col =>
                entries.Where((_, index) => index % columns == col).Select(e => e.MaxContent).DefaultIfEmpty(0).Max(), GridStretchAllowed(style, "justify-content"));
            var trackX = new double[columns];
            for (int c = 1; c < columns; c++) trackX[c] = trackX[c - 1] + trackWidths[c - 1] + columnGap;
            int rows = (entries.Count + columns - 1) / columns;
            var rowHeights = new double[rows];
            var laid = new List<(int Index, Rect Border, List<Fragment> Fragments, double MarginTop, double MarginLeft, double OffsetX, double OffsetY, int ScopeStart, int ScopeCount)>();
            for (int index = 0; index < entries.Count; index++)
            {
                int col = index % columns, row = index / columns;
                var entry = entries[index];
                if (entry.Run is not null)
                {
                    int runScopeStart = scope.Items.Count;
                    var (runFragments, runHeight, _, _) = LayoutRun(entry.Run, trackWidths[col], fontSize, scope: scope, color: style?.Get("color"), lineHeight: effectiveLineHeight, face: FaceOf(style, FontFace.Default), direction: DirectionOf(box, style), whiteSpace: style?.Get("white-space"), wordBreak: style?.Get("word-break"), lineBreak: style?.Get("line-break"), cbHeight: definiteContentHeight, indentSpec: TextIndentOf(style, fontSize, trackWidths[col]));
                    laid.Add((index, new Rect(0, 0, trackWidths[col], runHeight), runFragments, 0, 0, 0, 0, runScopeStart, scope.Items.Count - runScopeStart));
                    rowHeights[row] = Math.Max(rowHeights[row], runHeight);
                }
                else
                {
                    int itemScopeStart = scope.Items.Count;
                    var itemLayout = LayoutBox(entry.Node!, 0, 0, trackWidths[col], fontSize, scope, null, inheritedLineHeight: effectiveLineHeight, suppressCollapse: true, cbHeight: definiteContentHeight);
                    var itemStyle = StyleOf(entry.Node!);
                    var m = Edges(itemStyle, "margin", Ctx(FontSize(itemStyle, fontSize), FaceOf(itemStyle, FontFace.Default), trackWidths[col], trackWidths[col], 0));
                    laid.Add((index, itemLayout.BorderBox, itemLayout.Fragments, m.Top, m.Left, itemLayout.OffsetX, itemLayout.OffsetY, itemScopeStart, scope.Items.Count - itemScopeStart));
                    rowHeights[row] = Math.Max(rowHeights[row], itemLayout.BorderBox.Height + m.Top + m.Bottom);
                }
            }
            var rowY = new double[rows];
            for (int r = 1; r < rows; r++) rowY[r] = rowY[r - 1] + rowHeights[r - 1] + rowGap;
            var fragments = new List<Fragment>();
            foreach (var (index, border, itemFragments, marginTop, marginLeft, offsetX, offsetY, itemScopeStart2, itemScopeCount2) in laid)
            {
                int col = index % columns, row = index / columns;
                double sdx = contentX + trackX[col] + marginLeft - border.X + offsetX;
                double sdy = contentY + rowY[row] + marginTop - border.Y + offsetY;
                fragments.AddRange(Translate(itemFragments, sdx, sdy));
                TranslateScopeRange(scope, itemScopeStart2, itemScopeCount2, sdx, sdy);
            }
            double height = rows == 0 ? 0 : rowY[rows - 1] + rowHeights[rows - 1];
            return (height, fragments);
        }

        // ----- inline runs -----

        /// <summary>A parsed text-indent: the length (percentages
        /// already resolved against the basis the caller passed) and
        /// the hanging / each-line keywords. The first-line set --
        /// the block's first line, plus lines after a forced break
        /// when each-line is set -- takes the indent; hanging inverts
        /// the set, so every other line takes it instead.
        /// (Simple-first geometry stage, step 9 residue S9-4,
        /// completed at section 259.)</summary>
        private readonly record struct TextIndentSpec(double Length, bool Hanging, bool EachLine)
        {
            public static readonly TextIndentSpec None = new(0, false, false);

            /// <summary>The indent for one line: segmentStart says
            /// the line opens a segment (it is the first line, or it
            /// follows a forced break).</summary>
            public double IndentFor(int lineIndex, bool segmentStart)
            {
                if (Length == 0) return 0;
                bool inSet = segmentStart && (EachLine || lineIndex == 0);
                return (Hanging ? !inSet : inSet) ? Length : 0;
            }
        }

        /// <summary>The used text-indent of a block container: a
        /// length, or a percentage resolved against the basis the
        /// caller passes (its content width at the block-container
        /// site -- Chrome 158 resolves the percentage against the
        /// block's own content width too, fixture-verified at
        /// section 259 against a narrower block in a wider
        /// container), with the hanging and each-line keywords
        /// split off before the length is parsed (they may precede
        /// or follow it). An unparseable length is no indent.
        /// (Simple-first geometry stage, step 9 residue S9-4.)</summary>
        private TextIndentSpec TextIndentOf(ComputedStyle? style, double fontSize, double percentBasis)
        {
            var raw = style?.Get("text-indent");
            if (string.IsNullOrWhiteSpace(raw)) return TextIndentSpec.None;
            bool hanging = false, eachLine = false;
            var rest = new List<string>();
            foreach (var token in raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Equals("hanging", StringComparison.OrdinalIgnoreCase)) hanging = true;
                else if (token.Equals("each-line", StringComparison.OrdinalIgnoreCase)) eachLine = true;
                else rest.Add(token);
            }
            double length = 0;
            if (rest.Count > 0)
            {
                try { length = CssCalc.Parse(string.Join(" ", rest)).ResolveLength(new CssLengthContext(fontSize, RootFontSize, percentBasis, viewportWidth, viewportHeight)) ?? 0; }
                catch (FormatException) { return TextIndentSpec.None; }
            }
            return new TextIndentSpec(length, hanging, eachLine);
        }

        /// <summary>The width of a list marker's box (leads backlog
        /// block B item 2): for a text marker, its advance plus one
        /// space advance (Chrome's measured model); for a bullet
        /// glyph, 0.9em + 6.5px (the measured inside-content shift;
        /// the ink square itself is 0.3em).</summary>
        private double MarkerBoxWidth(BoxData data, double fontSize, FontFace face) =>
            data.MarkerGlyph is not ListMarkerGlyph.None
                ? 0.9 * fontSize + 6.5
                : measurer.Measure(data.MarkerText ?? "", fontSize, face).Size.Width + measurer.Measure(" ", fontSize, face).Size.Width;

        private (List<Fragment> Fragments, double Height, List<LayoutLine> Lines, IReadOnlyList<InlineLine> RawLines) LayoutRun(List<TreeDocument<BoxData>.Node> run, double width, double fontSize, FloatFormatting? floats = null, double absX = 0, double absY = 0, PositionedScope? scope = null, string? color = null, string? lineHeight = null, string? textAlign = null, FontFace? face = null, string? direction = null, string? whiteSpace = null, string? wordBreak = null, string? lineBreak = null, double? cbHeight = null, int? lineClamp = null, TextIndentSpec indentSpec = default, double firstLineExtra = 0, int lineIndexBase = 0)
        {
            var inlineFragments = new List<InlineFragment>();
            // The run's text-indent as a per-line indent at the
            // inline-start edge (the spec's first-line set, inverted
            // under hanging), with an inside list marker's extra
            // shift riding the first line on top of it. The line
            // index is the line's absolute index within its block:
            // a run that follows a forced break in an earlier run
            // of the same block starts at that base, so the rule
            // sees the true first line and the true segment starts.
            // The breakers and the align pass below share this one
            // rule (section 259).
            double LineIndent(int lineIndex, bool segmentStart) =>
                indentSpec.IndentFor(lineIndex + lineIndexBase, segmentStart) + (lineIndex == 0 && lineIndexBase == 0 ? firstLineExtra : 0);
            var words = new Dictionary<string, (TreeDocument<BoxData>.Node Box, string Text, double FontSize, string? Color, FontFace Face, int RunOffset, int SourceOffset)>(StringComparer.Ordinal);
            // The run's full text in document order (what bidi resolution
            // sees) and the segment a following text node could continue:
            // a word split across text-node boundaries (script-built text,
            // an inline element starting mid-word) must stay ONE segment,
            // or joining scripts break at the seam.
            var runText = new System.Text.StringBuilder();
            string? lastSegmentId = null;
            bool lastSegmentOpen = false;
            // The line-height context the open segment was measured
            // under: a segment's item height and baseline derive from
            // it, so a line-height change breaks the segment exactly
            // like a font change does.
            string? lastSegmentLh = null;
            var inlineBlocks = new Dictionary<string, (List<Fragment> Fragments, Rect BorderBox, double OffsetX, double OffsetY, CssEdges<double> Margin, PositionedScope Scope, int ScopeStart, int ScopeCount)>(StringComparer.Ordinal);
            // Fragments of floated elements found inside the run:
            // they leave the line entirely (see Collect), are placed
            // in the run's float context, and merge into the run's
            // output at their placed positions.
            var runFloatFragments = new List<Fragment>();
            // Hidden controls keep a zero-sized box (the host still
            // enumerates them for form submission) but, being
            // display:none in every browser's UA sheet, they must not
            // summon the strut or otherwise size a line.
            var hiddenItems = new HashSet<string>(StringComparer.Ordinal);
            // Inline elements (links, spans) get their own fragment — the
            // union of their content's fragments — so backgrounds paint,
            // hit tests find the element, and box comparisons can see it.
            var inlineElements = new Dictionary<string, (TreeDocument<BoxData>.Node Box, List<(string Id, int Start, int Length)> Parts, double FontSize, FontFace Face, double PadBorderTop, double PadBorderBottom)>(StringComparer.Ordinal);
            var breakNodes = new Dictionary<string, (TreeDocument<BoxData>.Node Node, double ItemBaseline, double FontSize, FontFace Face)>(StringComparer.Ordinal);
            // Out-of-flow elements met inside the run's inline
            // content (Collect leaves a zero-size marker item for
            // each): registered in the run's positioned scope once
            // line layout fixes their static positions.
            var positionedInRun = new List<(TreeDocument<BoxData>.Node Node, string MarkerId, double ParentFontSize, bool Fixed, PositionedScope? Target)>();
            // The scope Collect's markers currently register into:
            // the run's own scope, or the scope of an enclosing
            // positioned inline element -- a position:relative
            // inline is the containing block for its positioned
            // descendants even though it generates no box in the
            // block tree, so its descendants resolve against its
            // union box once the run's lines are final.
            var currentScope = scope;
            var inlineCbScopes = new List<(TreeDocument<BoxData>.Node Box, PositionedScope Scope, CssEdges<double> Border)>();
            var markerIds = new HashSet<string>(StringComparer.Ordinal);
            // An inline element's horizontal edges (margin/border/padding)
            // are line items of their own: they take space in the line and
            // bound the element's reported box (the border box — padding
            // inside, margin outside). Keyed by the edge item's id:
            // (owning element's box id, margin width on that side, isStart).
            var inlineEdges = new Dictionary<string, (string Owner, double Margin, bool IsStart)>(StringComparer.Ordinal);
            var inlineRelShifts = new Dictionary<string, (double Dx, double Dy)>(StringComparer.Ordinal);
            var openElements = new List<string>();
            // A collapsed space that falls on a text-node boundary (a
            // node ending or starting with whitespace, or a
            // whitespace-only node between elements) has no word of
            // its own to carry it — the scan below only carries spaces
            // between words of ONE node as hang. It waits here and is
            // flushed onto the preceding item as hang when the next
            // content item arrives; if the run ends first it is never
            // flushed, which trims it exactly like a line-final space.
            // pendingOwners are the inline elements open where the
            // space character lives: they decide, at union time,
            // whether the space counts into an element's reported box
            // (a space inside an element is its content; a space
            // between elements belongs to neither).
            double pendingSpace = 0;
            string[] pendingOwners = [];
            // The pending space's break suppression: a space recorded
            // under white-space: nowrap leaves no soft break
            // opportunity behind it, so the gap item it may become
            // carries NoBreakBefore like the words around it
            // (section 230).
            bool pendingNoBreak = false;
            // Break-boundary state for the fragment stream (section
            // 257): a fragment's NoBreakBefore must describe the
            // boundary BEFORE it, so the collector tracks the previous
            // fragment's nowrap owner (the nearest ancestor-or-self
            // element whose own white-space is nowrap), whether the
            // trailing space in force was itself recorded under
            // nowrap, and the last text character emitted.
            string? lastFragOwner = null;
            bool lastSpaceNowrap = false;
            char? lastTextChar = null;
            int gapSerial = 0;
            (double Advance, string[] Owners)? lastGap = null;
            var hangOwners = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var gapBefore = new Dictionary<string, (double Advance, string[] Owners)>(StringComparer.Ordinal);
            void FlushPendingSpace()
            {
                if (pendingSpace <= 0) return;
                var sp = pendingSpace; var owners = pendingOwners; var spNoBreak = pendingNoBreak;
                pendingSpace = 0; pendingOwners = []; pendingNoBreak = false;
                if (inlineFragments.Count == 0) return;
                var last = inlineFragments[^1];
                // A positioned marker is transparent to white-space
                // collapsing (section 260): the collapse checks look
                // past any trailing markers to the last content
                // fragment, so a space on each side of a marker
                // collapses to one, exactly as if the marker were
                // not there. The hang itself still attaches to the
                // last item when no earlier space is carried.
                var probe = last;
                bool probeFound = false;
                for (int pi = inlineFragments.Count - 1; pi >= 0; pi--)
                {
                    if (inlineFragments[pi].Id.EndsWith("#pos", StringComparison.Ordinal)) continue;
                    // Hidden controls are transparent here too: they
                    // generate no box, so a space whose only content
                    // predecessors are hidden items is line-leading,
                    // and a space after a hidden item collapses
                    // against the last real fragment's hang exactly
                    // as if the hidden item were absent (section 264).
                    if (hiddenItems.Contains(inlineFragments[pi].Id)) continue;
                    probe = inlineFragments[pi];
                    probeFound = true;
                    break;
                }
                if (!probeFound) return; // only hidden controls / markers precede: line-leading, trimmed
                if (breakNodes.ContainsKey(probe.Id)) return; // line-leading after a break: trimmed
                if (probe.TrailingHang > 0) return; // a space is already carried: collapse keeps one
                lastGap = (sp, owners);
                if (inlineEdges.ContainsKey(last.Id))
                {
                    // The space sits outside the element whose edge is
                    // last: it belongs to neither element, so it becomes
                    // its own pure-hang item (invisible, unpainted, in
                    // no element's union).
                    var gapItem = new InlineFragment($"gap#{gapSerial++}", new Size(sp, 0), null, sp, NoBreakBefore: spNoBreak);
                    inlineFragments.Add(gapItem);
                    lastSpaceNowrap = spNoBreak;
                    gapBefore[gapItem.Id] = (sp, owners);
                    lastGap = null;
                    return;
                }
                inlineFragments[^1] = last with { Size = new Size(last.Size.Width + sp, last.Size.Height), TrailingHang = sp };
                hangOwners[last.Id] = owners;
                lastSpaceNowrap = spNoBreak;
            }
            void AddItem(InlineFragment fragment)
            {
                FlushPendingSpace();
                inlineFragments.Add(fragment);
                if (lastGap is { } g) { gapBefore[fragment.Id] = g; lastGap = null; }
            }
            // Whether the break opportunity before a fragment is
            // suppressed. firstText is the fragment's first text (null
            // for a non-text item); owner is the nowrap owner in force
            // for the fragment's node. A collapsed space carries the
            // opportunity: it is suppressed only when the space itself
            // was recorded under nowrap. With no intervening space,
            // the characters across the boundary decide first (UAX
            // #14: no break before closing punctuation and friends, no
            // break after an opening bracket or quote); failing that,
            // the boundary is suppressed exactly when both sides
            // belong to the same nowrap element's span -- nowrap
            // suppresses opportunities INSIDE its span, so the
            // boundary at the span's own start (after a space outside
            // it, or after another element's content) stays a real
            // opportunity (section 257).
            bool BoundaryNb(string? firstText, string? owner)
            {
                if (inlineFragments.Count == 0) return false;
                if (pendingSpace > 0) return pendingNoBreak;
                if (inlineFragments[^1].TrailingHang > 0) return lastSpaceNowrap;
                if (firstText is { Length: > 0 } ft && StartsWithNoBreakBefore(ft)) return true;
                if (lastTextChar is { } lc && IsNoBreakAfterChar(lc)) return true;
                return owner is not null && owner == lastFragOwner;
            }
            // Registers a fragment (or one character range of a merged
            // segment) under every inline element currently open, so each
            // element's union fragment can be sliced to its own content
            // even when a word was shaped as one segment across element
            // boundaries. Length -1 means the whole fragment rect (an
            // inline-block, which is never sliced).
            void NoteFragment(string id, int start = 0, int length = -1)
            {
                foreach (var open in openElements) inlineElements[open].Parts.Add((id, start, length));
            }
            // The strut a forced break contributes to the line it ends:
            // the break's own line-height when it has one (a number or a
            // length; line-height: 0 leaves a zero-height line), else the
            // font's natural line height. Its baseline follows the same
            // half-leading model as the text items (see StrutFrom), so
            // the break aligns with the line's text instead of adding a
            // phantom descent below it.
            (double Height, double Baseline) StrutFrom(string? lh, double fontSize, FontFace face)
            {
                var natural = measurer.Measure(" ", fontSize, face);
                double height = natural.Size.Height;
                if (lh is not null && lh != "normal")
                {
                    if (double.TryParse(lh, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var factor)) height = Math.Max(0, factor * fontSize);
                    else try { var c = CssCalc.Parse(lh); if (c.IsNumber) height = Math.Max(0, c.Number * fontSize); else if (c.ResolveLength(Ctx(fontSize, face, fontSize, viewportWidth, viewportHeight)) is { } v) height = Math.Max(0, v); } catch (FormatException) { }
                }
                // The baseline sits at ascent plus half the leading,
                // the leading being the used height minus the font's
                // natural height: the CSS line-box model, which splits
                // the leading evenly above and below the content —
                // under line-height: normal that is the bare ascent.
                // The baseline is NOT clamped into the box: under a
                // line-height tighter than the font's natural height
                // (negative leading) it legitimately sits below the
                // line box's bottom (or above its top), the line box
                // keeps the used height, and the content overflows
                // both sides -- the kernel.org banner shape, where a
                // 130% line-height at the root computes to a 20.8px
                // length inherited into a 48px heading whose natural
                // height is 73px, putting the true baseline at 30.9
                // inside a 20.8px line box. Clamping it to the box
                // (the previous behaviour) shifted the whole line's
                // content up by the excess (9.2px on kernel.org).
                // The line builders accept baselines outside
                // [0, height] and place items by the same
                // ascent/descent maxima (section 279).
                double baseline = natural.Baseline + (height - natural.Size.Height) / 2;
                return (height, baseline);
            }
            // The containing block's strut, computed once: the align
            // pass below grows every line to contain it, and the float
            // band queries must avoid floats for a line box of at
            // least this height from the start -- a line whose items
            // are all shorter than the strut (a zero-height edge item
            // is the extreme case) still occupies a strut-tall line
            // box, so a band queried with the first item's height
            // alone can slip it beside a float the real line box
            // overlaps (section 264).
            var blockStrut = StrutFrom(lineHeight, fontSize, face ?? FontFace.Default);
            // line-height's computed value is what inherits: a length
            // or a percentage resolves against the font size in force
            // where it is specified, and children inherit the resulting
            // length; a bare number inherits as the number, to be
            // multiplied by each child's own font size (CSS 2.1
            // §10.8.1). The cascade passes declared strings down, so
            // the computation happens at this hand-off instead.
            string? InheritableLh(string? lh, double fontSize, FontFace face)
            {
                if (lh is null || lh == "normal") return lh;
                if (double.TryParse(lh, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)) return lh;
                try
                {
                    var c = CssCalc.Parse(lh);
                    if (c.IsNumber) return lh; // a number-typed calc inherits as the number, like a bare number
                    if (c.ResolveLength(Ctx(fontSize, face, fontSize, viewportWidth, viewportHeight)) is { } v)
                        return v.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
                }
                catch (FormatException) { }
                return lh;
            }
            void Collect(TreeDocument<BoxData>.Node node, double inheritedFontSize, string? inheritedColor, FontFace inheritedFace, string? inheritedWs, string? inheritedWb, string? inheritedLb, string? inheritedLh, string? inheritedOwner = null)
            {
                var nodeStyle = StyleOf(node);
                var nodeFontSize = FontSize(nodeStyle, inheritedFontSize);
                var nodeColor = nodeStyle?.Get("color") ?? inheritedColor;
                var nodeFace = FaceOf(nodeStyle, inheritedFace);
                var nodeWs = nodeStyle?.Get("white-space") ?? inheritedWs;
                var nodeWb = nodeStyle?.Get("word-break") ?? inheritedWb;
                var nodeLb = nodeStyle?.Get("line-break") ?? inheritedLb;
                // line-height inherits like the other text properties,
                // but a text node has no style of its own: the value in
                // force is its parent element's, passed down the walk.
                var nodeLh = nodeStyle?.Get("line-height") ?? inheritedLh;
                // The nowrap owner in force for this node: the nearest
                // ancestor-or-self element whose OWN white-space is
                // nowrap. An element's own non-nowrap value ends an
                // inherited span, because its white-space computes to
                // that value instead (section 257).
                var ownWs = nodeStyle?.Get("white-space");
                var nodeOwner = ownWs == "nowrap" ? node.Id : ownWs is null ? inheritedOwner : null;
                if (node.Value.Text is { } text)
                {
                    // Whitespace and line-breaking behaviour for this
                    // text: the node's own (cascade-inherited) properties,
                    // resolved at Collect entry, decide the mode.
                    static bool IsWs(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';
                    bool perChar = nodeWb == "break-all" || nodeLb == "anywhere";
                    // The run's used line-height, applied to every text
                    // fragment this node contributes: an inline box's
                    // height is its line-height, not the font's natural
                    // height (CSS 2.1 §10.8) — with line-height under
                    // the natural metrics the glyphs overflow the line
                    // box instead of stretching it (CJK faces at
                    // line-height: 1 are the visible case). The baseline
                    // follows the half-leading model (see StrutFrom):
                    // ascent plus half of (used height - natural
                    // height), unclamped -- under negative leading the
                    // baseline sits outside the fragment's line-height
                    // box, exactly as the strut's does.
                    var runStrut = StrutFrom(nodeLh, nodeFontSize, nodeFace);
                    (double Height, double? Baseline) ApplyLineHeight(Size size, double? baseline) =>
                        size.Height > 0 && baseline is { } b
                            ? (runStrut.Height, b + (runStrut.Height - size.Height) / 2)
                            : (size.Height, baseline);
                    int nodeBase = runText.Length;
                    runText.Append(text);
                    int segmentIndex = 0;
                    void Emit(string piece, int sourceOffset)
                    {
                        var measured = measurer.Measure(piece, nodeFontSize, nodeFace);
                        var (emitH, emitB) = ApplyLineHeight(measured.Size, measured.Baseline);
                        var id = $"{node.Id}#{segmentIndex++}";
                        inlineFragments.Add(new(id, new Size(measured.Size.Width, emitH), emitB));
                        words[id] = (node, piece, nodeFontSize, nodeColor, nodeFace, nodeBase + sourceOffset, sourceOffset);
                        NoteFragment(id, 0, piece.Length);
                        lastSegmentId = id;
                    }
                    void EmitBreak()
                    {
                        lastSegmentOpen = false;
                        inlineFragments.Add(new($"{node.Id}#br{segmentIndex++}", new Size(0, 0), null, 0, true));
                    }

                    // Measures a word's pieces. Under per-character
                    // breaking the pieces are break opportunities, not
                    // shaping units: each piece's advance is its step in
                    // the shaped whole word (successive prefix measures),
                    // so kerning survives and the pieces sum to the
                    // word's true advance. Shaping the pieces separately
                    // would inflate the line by the word's total kerning
                    // and wrap it early.
                    List<(string Text, Size Size, double? Baseline, double Hang)> MeasurePieces(string word, bool lastCarriesSpace)
                    {
                        var result = new List<(string, Size, double?, double)>();
                        double spaceAdvance = lastCarriesSpace ? measurer.Measure(" ", nodeFontSize, nodeFace).Size.Width : 0;
                        if (!perChar)
                        {
                            var segments = BreakableSegments(word).ToArray();
                            for (int j = 0; j < segments.Length; j++)
                            {
                                bool last = j == segments.Length - 1;
                                var m = measurer.Measure(last && lastCarriesSpace ? segments[j] + " " : segments[j], nodeFontSize, nodeFace);
                                var (segH, segB) = ApplyLineHeight(m.Size, m.Baseline);
                                double hang = last && lastCarriesSpace ? spaceAdvance : 0;
                                // An ideographic space hangs at a line
                                // end like any other space (CSS Text 3
                                // phase II): its whole advance is hang, so
                                // it paints past the line's accounted
                                // width instead of counting into it.
                                if (segments[j] == "　" && nodeWs != "break-spaces")
                                    hang = m.Size.Width - (last && lastCarriesSpace ? spaceAdvance : 0);
                                result.Add((segments[j], new Size(m.Size.Width, segH), segB, hang));
                            }
                            return result;
                        }
                        var whole = measurer.Measure(lastCarriesSpace ? word + " " : word, nodeFontSize, nodeFace);
                        var (wholeH, wholeB) = ApplyLineHeight(whole.Size, whole.Baseline);
                        double prev = 0;
                        for (int k = 0; k < word.Length; k++)
                        {
                            int len = char.IsHighSurrogate(word[k]) && k + 1 < word.Length ? 2 : 1;
                            bool lastPiece = k + len >= word.Length;
                            double upto = lastPiece ? whole.Size.Width : measurer.Measure(word[..(k + len)], nodeFontSize, nodeFace).Size.Width;
                            double pieceHang = lastPiece && lastCarriesSpace ? spaceAdvance : 0;
                            if (word.Substring(k, len) == "　" && nodeWs != "break-spaces") pieceHang = upto - prev;
                            result.Add((word.Substring(k, len), new Size(upto - prev, wholeH), wholeB, pieceHang));
                            prev = upto;
                            k += len - 1;
                        }
                        return result;
                    }
                    // The collapsing scan (normal / nowrap, and each
                    // pre-line segment): whitespace collapses between
                    // words; a word followed by more text in its node
                    // carries its trailing space as hang, and a word
                    // split across text nodes merges into one segment
                    // (not under per-character breaking, where every
                    // character must stay its own segment). segBase is
                    // the segment's offset in the node's text (0 for a
                    // whole node; a pre-line segment's start for
                    // pre-line, whose forced breaks sit between
                    // segments, never inside this scan).
                    void ScanCollapsed(string segText, int segBase)
                    {
                        if (segText.Length > 0 && IsWs(segText[0]) && inlineFragments.Count > 0 && pendingSpace <= 0)
                        {
                            pendingSpace = measurer.Measure(" ", nodeFontSize, nodeFace).Size.Width;
                            pendingOwners = openElements.ToArray();
                            pendingNoBreak = nodeWs is "nowrap";
                        }
                        int scan = 0;
                        bool firstPieceOfNode = true;
                        while (scan < segText.Length)
                        {
                            while (scan < segText.Length && IsWs(segText[scan])) scan++;
                            if (scan >= segText.Length) break;
                            int wordStart = scan;
                            while (scan < segText.Length && !IsWs(segText[scan])) scan++;
                            var wordText = segText[wordStart..scan];
                            bool moreWords = false;
                            for (int k = scan; k < segText.Length; k++) if (!IsWs(segText[k])) { moreWords = true; break; }
                            var pieces = MeasurePieces(wordText, moreWords);
                            int pieceOffset = wordStart;
                            for (int j = 0; j < pieces.Count; j++)
                            {
                                var (piece, pieceSize, pieceBaseline, pieceHang) = pieces[j];
                                bool partEnd = j == pieces.Count - 1 && moreWords;
                                // Merging across a text-node boundary is
                                // only valid within one shaping context: a
                                // font change (size, family, weight, style)
                                // breaks the run in browsers -- each part is
                                // shaped with its own font and no kerning
                                // crosses the seam. A color change or a
                                // generated-content boundary (either side a
                                // pseudo box's text) also breaks it: the
                                // merged fragment paints with one color and
                                // one identity.
                                static string? PseudoKeyOf(TreeDocument<BoxData>.Node box) =>
                                    box.Value.SourceNodeId is { } sid && sid.Contains("::", StringComparison.Ordinal) ? sid : null;
                                bool sameShapingContext = lastSegmentId is not null
                                    && words[lastSegmentId].FontSize == nodeFontSize
                                    && words[lastSegmentId].Face == nodeFace
                                    && words[lastSegmentId].Color == nodeColor
                                    && PseudoKeyOf(words[lastSegmentId].Box) == PseudoKeyOf(node)
                                    && lastSegmentLh == (nodeLh == "normal" ? null : nodeLh);
                                if (!perChar && firstPieceOfNode && pieceOffset == 0 && lastSegmentOpen && lastSegmentId is not null && sameShapingContext)
                                {
                                    // The previous text node ended mid-word
                                    // and this one continues it: shape them
                                    // as ONE segment, or joining scripts
                                    // (Arabic) break at the seam.
                                    var prev = words[lastSegmentId];
                                    // The continuation belongs to the elements
                                    // open NOW (a different link/span than the
                                    // segment's first piece): register this
                                    // piece's character range under them, so
                                    // their unions slice the merged segment
                                    // instead of losing it entirely.
                                    NoteFragment(lastSegmentId, prev.Text.Length, piece.Length);
                                    var mergedText = prev.Text + piece;
                                    var m = measurer.Measure(partEnd ? mergedText + " " : mergedText, prev.FontSize, prev.Face);
                                    var (mergedH, mergedB) = ApplyLineHeight(m.Size, m.Baseline);
                                    double mHang = partEnd ? measurer.Measure(" ", prev.FontSize, prev.Face).Size.Width : 0;
                                    // A merged segment ending in an ideographic
                                    // space hangs by that space's advance, the
                                    // same rule MeasurePieces applies to its
                                    // own pieces.
                                    if (mergedText.EndsWith('\u3000') && nodeWs != "break-spaces")
                                        mHang = measurer.Measure("\u3000", prev.FontSize, prev.Face).Size.Width;
                                    inlineFragments[^1] = new(lastSegmentId, new Size(m.Size.Width, mergedH), mergedB, mHang, NoBreakBefore: inlineFragments[^1].NoBreakBefore);
                                    words[lastSegmentId] = (prev.Box, mergedText, prev.FontSize, prev.Color, prev.Face, prev.RunOffset, prev.SourceOffset);
                                    lastFragOwner = nodeOwner;
                                    lastTextChar = mergedText[^1];
                                    lastSpaceNowrap = mHang > 0 && nodeWs is "nowrap";
                                }
                                else
                                {
                                    var id = $"{node.Id}#{segmentIndex++}";
                                    AddItem(new(id, pieceSize, pieceBaseline, pieceHang, NoBreakBefore: BoundaryNb(piece, nodeOwner)));
                                    words[id] = (node, piece, nodeFontSize, nodeColor, nodeFace, nodeBase + segBase + pieceOffset, segBase + pieceOffset);
                                    NoteFragment(id, 0, piece.Length);
                                    lastSegmentId = id;
                                    lastSegmentLh = nodeLh == "normal" ? null : nodeLh;
                                    lastFragOwner = nodeOwner;
                                    lastTextChar = piece[^1];
                                    lastSpaceNowrap = pieceHang > 0 && nodeWs is "nowrap";
                                }
                                firstPieceOfNode = false;
                                pieceOffset += piece.Length;
                                lastSegmentOpen = j == pieces.Count - 1 && !moreWords;
                            }
                        }
                        if (segText.Length > 0 && IsWs(segText[^1]) && inlineFragments.Count > 0 && pendingSpace <= 0)
                        {
                            pendingSpace = measurer.Measure(" ", nodeFontSize, nodeFace).Size.Width;
                            pendingOwners = openElements.ToArray();
                            pendingNoBreak = nodeWs is "nowrap";
                        }
                        if (segText.Length == 0 || IsWs(segText[^1])) lastSegmentOpen = false;
                        return;
                    }
                    if (nodeWs == "pre")
                    {
                        // Preserved text, no soft wrapping: each source
                        // line is one unbreakable segment and newlines
                        // are forced breaks. (A blank source line
                        // contributes only its break — no height of its
                        // own in this slice.)
                        lastSegmentOpen = false;
                        int start = 0, i = 0;
                        while (i <= text.Length)
                        {
                            if (i == text.Length || text[i] is '\n' or '\r' or '\f')
                            {
                                if (i > start) Emit(text[start..i], start);
                                if (i < text.Length)
                                {
                                    if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                                    EmitBreak();
                                }
                                start = i + 1;
                            }
                            i++;
                        }
                        return;
                    }
                    if (nodeWs is "pre-wrap" or "break-spaces")
                    {
                        // Preserved whitespace: every space is its own
                        // item, newlines force breaks, words segment as
                        // usual. A pre-wrap space may hang past a line end
                        // (its whole advance is hang); a break-spaces
                        // space never hangs — it wraps like a character,
                        // which is the defining difference of the mode.
                        // Cross-node word merging is not attempted in
                        // preserved modes in this slice.
                        lastSegmentOpen = false;
                        int i = 0;
                        while (i < text.Length)
                        {
                            char c = text[i];
                            if (c is '\n' or '\r' or '\f')
                            {
                                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                                i++;
                                EmitBreak();
                                continue;
                            }
                            if (c is ' ' or '\t')
                            {
                                var m = measurer.Measure(c.ToString(), nodeFontSize, nodeFace);
                                var (spaceH, spaceB) = ApplyLineHeight(m.Size, m.Baseline);
                                var id = $"{node.Id}#{segmentIndex++}";
                                inlineFragments.Add(new(id, new Size(m.Size.Width, spaceH), spaceB, nodeWs == "pre-wrap" ? m.Size.Width : 0));
                                words[id] = (node, c.ToString(), nodeFontSize, nodeColor, nodeFace, nodeBase + i, i);
                                NoteFragment(id, 0, 1);
                                lastSegmentId = id;
                                i++;
                                continue;
                            }
                            int wordStart = i;
                            while (i < text.Length && text[i] is not (' ' or '\t' or '\r' or '\n' or '\f')) i++;
                            int pieceOffset = wordStart;
                            foreach (var (piece, pieceSize, pieceBaseline, _) in MeasurePieces(text[wordStart..i], false))
                            {
                                var id = $"{node.Id}#{segmentIndex++}";
                                inlineFragments.Add(new(id, pieceSize, pieceBaseline));
                                words[id] = (node, piece, nodeFontSize, nodeColor, nodeFace, nodeBase + pieceOffset, pieceOffset);
                                NoteFragment(id, 0, piece.Length);
                                lastSegmentId = id;
                                pieceOffset += piece.Length;
                            }
                        }
                        return;
                    }
                    if (nodeWs == "pre-line")
                    {
                        // pre-line (section 205; the gate's D2):
                        // whitespace collapses as in normal flow, but
                        // a newline is a forced break. Each source
                        // segment goes through the collapsing scan and
                        // a break item closes the line between
                        // segments. (A trailing empty segment after a
                        // final newline contributes only the break,
                        // exactly as the pre path treats it.)
                        lastSegmentOpen = false;
                        int segStart = 0;
                        for (int i = 0; i <= text.Length; i++)
                        {
                            if (i == text.Length || text[i] is '\n' or '\r' or '\f')
                            {
                                ScanCollapsed(text[segStart..i], segStart);
                                if (i < text.Length)
                                {
                                    if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                                    EmitBreak();
                                    lastSegmentOpen = false;
                                }
                                segStart = i + 1;
                            }
                        }
                        return;
                    }
                    ScanCollapsed(text, 0);
                    return;
                }

                if (node.Value.ForcedBreak)
                {
                    // <br>: a zero-width item that ends the current line
                    // and closes any split word (nothing merges across a
                    // break). It carries the strut height of its own
                    // line-height context, so the line it ends — even an
                    // otherwise empty one — takes that height.
                    lastSegmentOpen = false;
                    var strut = StrutFrom(nodeLh, nodeFontSize, nodeFace);
                    AddItem(new(node.Id, new Size(0, strut.Height), strut.Baseline, 0, true, NoBreakBefore: BoundaryNb(null, nodeOwner), ClearAfter: ClearOf(StyleOf(node))));
                    lastFragOwner = nodeOwner;
                    lastTextChar = null;
                    lastSpaceNowrap = false;
                    breakNodes[node.Id] = (node, strut.Baseline, nodeFontSize, nodeFace);
                    return;
                }
                if (node.Value.Text is null && nodeStyle?.Get("position") is "absolute" or "fixed")
                {
                    // An out-of-flow element inside inline content
                    // contributes no line item and its content is
                    // not collected in flow (position wins over
                    // float, so this precedes the float branch).
                    // A zero-size marker holds its place in the
                    // fragment stream; after line layout, the
                    // marker's line position becomes the element's
                    // static position in the run's positioned
                    // scope. The block loop's registrations
                    // (section 229) cover positioned children of
                    // blocks; nested inside inline elements was
                    // the gap -- such an element was collected as
                    // if in flow, or lost when its inline parent
                    // stopped being a block container (Slashdot's
                    // .slant badge and hidden nav labels; step 9
                    // residue S9-3 / S9-4).
                    lastSegmentOpen = false;
                    var markerId = node.Id + "#pos";
                    AddItem(new(markerId, new Size(0, 0), 0, NoBreakBefore: true));
                    markerIds.Add(markerId);
                    positionedInRun.Add((node, markerId, inheritedFontSize, nodeStyle.Get("position") == "fixed", currentScope));
                    return;
                }
                if (node.Value.Text is null && nodeStyle?.Get("float") is "left" or "right")
                {
                    // A floated element inside inline content leaves
                    // the line: it is laid out as a box and placed
                    // into the run's float context, and contributes
                    // NO line item -- the run's lines shorten around
                    // it through the context, and an inline element
                    // left holding only the float registers no parts,
                    // so it reports no fragment of its own. (The
                    // SQLite header: an <a> wrapping only the floated
                    // logo image grew a phantom in-flow box that
                    // pushed the whole header down the page.)
                    // The placement top is the top of the line the
                    // float is encountered on (section 204): the items
                    // collected so far are laid out provisionally --
                    // the same layout the run will use, this float not
                    // yet in the context -- and the float anchors to
                    // the last line's top; if it does not fit in that
                    // line's remaining width it anchors to the line's
                    // bottom instead, behaving as an item that wraps
                    // (Chrome's pinned behaviour: after a full line
                    // the float sits on the next line; after a part
                    // line with room, on that line). A float leading
                    // its run anchors at the run's top, as before.
                    lastSegmentOpen = false;
                    var fMargin = Edges(nodeStyle, "margin", Ctx(nodeFontSize, nodeFace, width, viewportWidth, viewportHeight));
                    var fScope = scope ?? new PositionedScope();
                    int fScopeStart = fScope.Items.Count;
                    var fLayout = LayoutBox(node, 0, 0, width, inheritedFontSize, fScope, null, cbHeight: cbHeight);
                    var fSize = new Size(Math.Max(0, fLayout.BorderBox.Width + fMargin.Left + fMargin.Right), Math.Max(0, fLayout.BorderBox.Height + fMargin.Top + fMargin.Bottom));
                    double fTop = absY;
                    if (inlineFragments.Count > 0)
                    {
                        var probeBounds = new Rect(absX, absY, width, 0);
                        var probe = floats is not null
                            ? InlineFormatting.LayoutAroundFloats(probeBounds, inlineFragments, floats, lineIndent: LineIndent, indentFromRight: direction == "rtl", minBandHeight: blockStrut.Height)
                            : InlineFormatting.Layout(probeBounds, inlineFragments, lineIndent: LineIndent, indentFromRight: direction == "rtl");
                        if (probe.Lines.Count > 0)
                        {
                            var probeLastLine = probe.Lines[^1];
                            fTop = probeLastLine.Bounds.Y;
                            if (inlineFragments[^1].BreakAfter)
                            {
                                fTop = probeLastLine.Bounds.Y + probeLastLine.Bounds.Height;
                            }
                            else
                            {
                                var fragById = new Dictionary<string, InlineFragment>(StringComparer.Ordinal);
                                foreach (var f in inlineFragments) fragById[f.Id] = f;
                                double contentRight = absX;
                                foreach (var id in probeLastLine.Fragments)
                                    if (probe.Fragments.TryGetValue(id, out var pRect))
                                        contentRight = Math.Max(contentRight, pRect.X + pRect.Width - (fragById.TryGetValue(id, out var pFrag) ? pFrag.TrailingHang : 0));
                                double segRight = absX + width;
                                if (floats is not null)
                                {
                                    var interval = floats.LineIntervalAt(probeLastLine.Bounds.Y, probeLastLine.Bounds.Height);
                                    segRight = Math.Min(absX + width, interval.Right);
                                }
                                if (contentRight + fSize.Width > segRight + 0.01)
                                    fTop = probeLastLine.Bounds.Y + probeLastLine.Bounds.Height;
                            }
                        }
                    }
                    var fContext = floats ??= new FloatFormatting(new Rect(absX, absY, width, 1_000_000));
                    var fPlaced = fContext.Place(node.Id, nodeStyle.Get("float") == "left" ? FloatSide.Left : FloatSide.Right, fSize, fTop, new Rect(absX, absY, width, 1_000_000), ClearOf(nodeStyle));
                    double fdx = fPlaced.Bounds.X + fMargin.Left - fLayout.BorderBox.X + fLayout.OffsetX;
                    double fdy = fPlaced.Bounds.Y + fMargin.Top - fLayout.BorderBox.Y + fLayout.OffsetY;
                    runFloatFragments.AddRange(Translate(fLayout.Fragments, fdx, fdy));
                    // Positioned descendants registered during the
                    // local layout ride the same translation (their
                    // static positions are in the local space).
                    if (fScope.Items.Count > fScopeStart) TranslateScopeRange(fScope, fScopeStart, fScope.Items.Count - fScopeStart, fdx, fdy);
                    return;
                }
                if (node.Value.Kind == BoxKind.InlineBlock || IsInlineLevelAtomic(node))
                {
                    lastSegmentOpen = false;
                    // An inline-block's margins are part of its line-box
                    // footprint: the item placed in the run is the margin
                    // box, and the border box sits inside it offset by
                    // the top/left margins.
                    var ibMargin = Edges(nodeStyle, "margin", Ctx(nodeFontSize, nodeFace, width, viewportWidth, viewportHeight));
                    var ibScope = scope ?? new PositionedScope();
                    int ibScopeStart = ibScope.Items.Count;
                    var ibLayout = LayoutBox(node, 0, 0, width, inheritedFontSize, ibScope, null, cbHeight: cbHeight);
                    // The item's baseline is the inline-block's own
                    // baseline — the baseline of its last in-flow line
                    // box — when it has one; only a box with no line
                    // boxes (empty, replaced, overflow not visible)
                    // aligns on its bottom margin edge (CSS 2.1 §10.8).
                    // The baseline can sit BELOW the border box when
                    // content overflows a fixed height; the item then
                    // grows to contain its baseline (the line builder's
                    // contract), and the extra depth is overflow, not
                    // box — the element's own fragment keeps the stored
                    // border box.
                    double ibBaseline = Math.Max(0, ibMargin.Top + (ibLayout.Baseline ?? ibLayout.BorderBox.Height));
                    double ibHeight = Math.Max(0, Math.Max(ibLayout.BorderBox.Height + ibMargin.Top + ibMargin.Bottom, ibBaseline));
                    var ibAlign = nodeStyle?.Get("vertical-align") switch { "top" => LineAlign.Top, "bottom" => LineAlign.Bottom, _ => LineAlign.Baseline };
                    if (ibAlign == LineAlign.Baseline && nodeStyle?.Get("vertical-align") == "middle")
                    {
                        // vertical-align: middle (CSS 2.1 10.8.1):
                        // the box's vertical midpoint sits on the
                        // line's baseline shifted up by half the
                        // PARENT's x-height. In the line builder's
                        // ascent/descent model that is a synthetic
                        // baseline of half the item's margin-box
                        // height plus half the x-height: the item
                        // centres on baseline - xHeight/2 and grows
                        // the line by exactly its extents above and
                        // below that point. (The kernel #latest
                        // button cell read 52 against Chrome's 48
                        // under plain baseline alignment, and the
                        // #donors logos' centres missed by 5;
                        // section 210.)
                        double xHeight = measurer.XHeight(inheritedFontSize, inheritedFace) ?? inheritedFontSize / 2;
                        ibBaseline = (ibLayout.BorderBox.Height + ibMargin.Top + ibMargin.Bottom) / 2 + xHeight / 2;
                        // The synthetic baseline can exceed the item's
                        // height when the margin box is shorter than the
                        // x-height -- a zero-height atomic (an empty
                        // inline-block, a replaced element before its
                        // load) is the extreme case, (width, 0,
                        // xHeight/2), which the line builder's item
                        // contract forbids (baseline outside
                        // [0, Height] threw and aborted the run).
                        // Re-apply the plain path's containment: the
                        // item grows to contain its baseline (section
                        // 268).
                        ibHeight = Math.Max(ibHeight, ibBaseline);
                    }
                    // Negative margins can make the margin-box advance
                    // negative; line items require a nonnegative footprint.
                    // The stored margin still positions the painted border box.
                    AddItem(new(node.Id, new Size(Math.Max(0, ibLayout.BorderBox.Width + ibMargin.Left + ibMargin.Right), ibHeight), ibBaseline, 0, false, ibAlign, NoBreakBefore: BoundaryNb(null, nodeOwner)));
                    lastFragOwner = nodeOwner;
                    lastTextChar = null;
                    lastSpaceNowrap = false;
                    inlineBlocks[node.Id] = (ibLayout.Fragments, ibLayout.BorderBox, ibLayout.OffsetX, ibLayout.OffsetY, ibMargin, ibScope, ibScopeStart, ibScope.Items.Count - ibScopeStart);
                    if (node.Value.Control == ControlKind.Hidden) hiddenItems.Add(node.Id);
                    NoteFragment(node.Id);
                    return;
                }
                bool track = node.Value.Kind == BoxKind.Inline && node.Value.SourceNodeId is not null && node.Value.Text is null;
                if (track)
                {
                    // The element's horizontal edges are items in the
                    // line: margin + border + padding take advance
                    // before the first content and after the last, and
                    // they break any open shaped segment (a shaped run
                    // does not cross a box edge). Vertical edges do not
                    // affect the line (CSS inline non-replaced boxes).
                    var edgeCtx = Ctx(nodeFontSize, nodeFace, width, viewportWidth, viewportHeight);
                    var eMargin = Edges(nodeStyle, "margin", edgeCtx);
                    var ePadding = Edges(nodeStyle, "padding", edgeCtx);
                    var eBorder = Edges(nodeStyle, "border-width", edgeCtx);
                    inlineElements[node.Id] = (node, [], nodeFontSize, nodeFace,
                        ePadding.Top + eBorder.Top, ePadding.Bottom + eBorder.Bottom);
                    // A relatively positioned inline element shifts its
                    // whole subtree visually (the shift is folded into the
                    // run's per-item shifts after line layout, below);
                    // block boxes get the same treatment through
                    // BoxLayout.OffsetX/OffsetY in LayoutBox.
                    if (nodeStyle?.Get("position") == "relative")
                    {
                        var relCtxX = Ctx(nodeFontSize, nodeFace, width, viewportWidth, viewportHeight);
                        var relCtxY = Ctx(nodeFontSize, nodeFace, null, viewportWidth, viewportHeight);
                        double rdx = Length(nodeStyle, "left", relCtxX) ?? -(Length(nodeStyle, "right", relCtxX) ?? 0);
                        double rdy = Length(nodeStyle, "top", relCtxY) ?? -(Length(nodeStyle, "bottom", relCtxY) ?? 0);
                        if (rdx != 0 || rdy != 0) inlineRelShifts[node.Id] = (rdx, rdy);
                    }
                    openElements.Add(node.Id);
                    // A positioned inline element is the
                    // containing block for its positioned
                    // descendants: while its content is collected
                    // they register into its own scope, resolved
                    // against its union box after line layout.
                    bool cbPushed = false;
                    PositionedScope? cbSaved = null;
                    if (nodeStyle?.Get("position") is "relative" or "sticky")
                    {
                        cbSaved = currentScope;
                        var cbScope = new PositionedScope();
                        inlineCbScopes.Add((node, cbScope, eBorder));
                        currentScope = cbScope;
                        cbPushed = true;
                    }
                    // A split inline's pieces (section 9.2.1.1
                    // splitting in box generation) apply the
                    // element's horizontal edges only at its true
                    // start and end: a continuation piece has no
                    // start edge and a continued piece no end edge
                    // (box-decoration-break: slice -- the border and
                    // padding are cut at the break, not redrawn).
                    double startW = node.Value.SplitContinuation ? 0 : eMargin.Left + eBorder.Left + ePadding.Left;
                    double endW = node.Value.SplitContinued ? 0 : ePadding.Right + eBorder.Right + eMargin.Right;
                    if (startW > 0)
                    {
                        lastSegmentOpen = false;
                        var edgeId = node.Id + "#edgeL";
                        AddItem(new(edgeId, new Size(startW, 0), 0, NoBreakBefore: BoundaryNb(null, nodeOwner)));
                        lastFragOwner = nodeOwner;
                        lastSpaceNowrap = false;
                        inlineEdges[edgeId] = (node.Id, eMargin.Left, true);
                        NoteFragment(edgeId, 0, -2);
                    }
                    foreach (var child in node.Children) Collect(child, nodeFontSize, nodeColor, nodeFace, nodeWs, nodeWb, nodeLb, InheritableLh(nodeLh, nodeFontSize, nodeFace), nodeOwner);
                    if (endW > 0)
                    {
                        lastSegmentOpen = false;
                        var edgeId = node.Id + "#edgeR";
                        AddItem(new(edgeId, new Size(endW, 0), 0, NoBreakBefore: BoundaryNb(null, nodeOwner)));
                        lastFragOwner = nodeOwner;
                        lastSpaceNowrap = false;
                        inlineEdges[edgeId] = (node.Id, eMargin.Right, false);
                        NoteFragment(edgeId, 0, -3);
                    }
                    if (cbPushed) currentScope = cbSaved;
                    openElements.Remove(node.Id);
                    return;
                }
                foreach (var child in node.Children) Collect(child, nodeFontSize, nodeColor, nodeFace, nodeWs, nodeWb, nodeLb, InheritableLh(nodeLh, nodeFontSize, nodeFace), nodeOwner);
            }
            foreach (var node in run) Collect(node, fontSize, color, face ?? FontFace.Default, whiteSpace, wordBreak, lineBreak, InheritableLh(lineHeight, fontSize, face ?? FontFace.Default));
            if (inlineFragments.Count == 0) return (runFloatFragments, 0, [], []);
            if (positionedInRun.Count > 0 && inlineFragments.All(f => markerIds.Contains(f.Id) || f.Id.StartsWith("gap#", StringComparison.Ordinal)))
            {
                foreach (var (pNode, _, pFontSize, pFixed, pTarget) in positionedInRun)
                    (pTarget ?? scope)?.Items.Add(new(pNode, absX, absY, pFontSize, pFixed));
                return (runFloatFragments, 0, [], []);
            }
            // Glue each inline element's edges to the content they belong
            // to: CSS takes line breaks only at text break opportunities,
            // never between an element's start edge (margin/border/
            // padding) and its first fragment, nor between its last
            // fragment and its end edge. Without the glue, an element
            // whose edges alone exceed the line width — Slashdot's
            // .extlnk is a 14px inline-block holding a link with 15px
            // side margins — breaks at every edge, stacking its content
            // a line per piece and inflating the containing line box.
            for (int fi = 0; fi < inlineFragments.Count; fi++)
            {
                if (!inlineEdges.TryGetValue(inlineFragments[fi].Id, out var glueEdge)) continue;
                if (glueEdge.IsStart)
                {
                    // The glue reaches the element's first real content:
                    // a collapsed space sitting right after the edge is a
                    // pure-hang gap item of its own (see FlushPendingSpace),
                    // and the chain continues through it to the first
                    // content item — otherwise the break lands between
                    // the gap and the content instead.
                    for (int fj = fi + 1; fj < inlineFragments.Count; fj++)
                    {
                        if (!inlineFragments[fj].NoBreakBefore)
                            inlineFragments[fj] = inlineFragments[fj] with { NoBreakBefore = true };
                        if (!inlineFragments[fj].Id.StartsWith("gap#", StringComparison.Ordinal)) break;
                    }
                }
                else if (!inlineFragments[fi].NoBreakBefore)
                    inlineFragments[fi] = inlineFragments[fi] with { NoBreakBefore = true };
            }
            void ApplyLineClamp(InlineLayout firstLayout, int clampCount)
            {
                var fragById = new Dictionary<string, InlineFragment>(StringComparer.Ordinal);
                foreach (var f in inlineFragments) fragById[f.Id] = f;
                var keep = new HashSet<string>(StringComparer.Ordinal);
                for (int li = 0; li < clampCount - 1; li++)
                    foreach (var id in firstLayout.Lines[li].Fragments) keep.Add(id);
                var lastLine = firstLayout.Lines[clampCount - 1];
                var keptLast = new List<string>(lastLine.Fragments);
                foreach (var id in keptLast) keep.Add(id);
                // The ellipsis is measured in the last word's font on
                // the clamped line (the run's font when the line holds
                // no word of its own).
                double ellipsisFontSize = fontSize;
                var ellipsisFace = face ?? FontFace.Default;
                string? ellipsisColor = color;
                TreeDocument<BoxData>.Node? ellipsisBox = null;
                foreach (var id in keptLast)
                    if (words.TryGetValue(id, out var wLast))
                    { ellipsisFontSize = wLast.FontSize; ellipsisFace = wLast.Face; ellipsisColor = wLast.Color; ellipsisBox = wLast.Box; }
                double ellipsisWidth = measurer.Measure("\u2026", ellipsisFontSize, ellipsisFace).Size.Width;
                // The interval the clamped line was broken against:
                // the run width, narrowed by floats at that band.
                double lineLeft = absX, segRight = absX + width;
                if (keptLast.Count > 0 && firstLayout.Fragments.TryGetValue(keptLast[0], out var firstRect)) lineLeft = firstRect.X;
                if (floats is not null)
                {
                    var interval = floats.LineIntervalAt(lastLine.Bounds.Y, lastLine.Bounds.Height);
                    segRight = Math.Min(absX + width, interval.Right);
                    lineLeft = Math.Max(lineLeft, Math.Max(absX, interval.Left));
                }
                double avail = Math.Max(0, segRight - lineLeft);
                double Accounted()
                {
                    double s = 0;
                    foreach (var id in keptLast) s += fragById[id].Size.Width;
                    return s;
                }
                // Truncate from the line's end until the ellipsis
                // fits: an item that is not a word drops whole; a word
                // is cut character by character (batched while the
                // excess is large, single-stepped at the boundary, so
                // the cut lands where Chrome's does -- the ellipsis
                // takes the place of the first dropped character,
                // after any space that precedes it, which the kept
                // items' advances already account).
                while (keptLast.Count > 0 && Accounted() + ellipsisWidth > avail)
                {
                    var lastId = keptLast[^1];
                    if (words.TryGetValue(lastId, out var w) && w.Text.Length > 0)
                    {
                        double excess = Accounted() + ellipsisWidth - avail;
                        double avg = fragById[lastId].Size.Width / w.Text.Length;
                        int drop = avg > 0 ? Math.Min(w.Text.Length, Math.Max(1, (int)Math.Floor(excess / avg))) : 1;
                        var newText = w.Text[..^drop];
                        if (newText.Length == 0) { keptLast.RemoveAt(keptLast.Count - 1); continue; }
                        var m = measurer.Measure(newText, w.FontSize, w.Face);
                        var orig = fragById[lastId];
                        var replacement = orig with { Size = new Size(m.Size.Width, orig.Size.Height), TrailingHang = 0 };
                        fragById[lastId] = replacement;
                        inlineFragments[inlineFragments.FindIndex(f => f.Id == lastId)] = replacement;
                        words[lastId] = (w.Box, newText, w.FontSize, w.Color, w.Face, w.RunOffset, w.SourceOffset);
                        // Inline-element parts slice this item by
                        // character range: clamp them to the shortened
                        // text so the union pass stays in range.
                        foreach (var entry in inlineElements.Values)
                        {
                            var parts = entry.Parts;
                            for (int pi = 0; pi < parts.Count; pi++)
                            {
                                var p = parts[pi];
                                if (p.Id != lastId || p.Length <= 0) continue;
                                int start = Math.Min(p.Start, newText.Length);
                                int length = Math.Min(p.Length, newText.Length - start);
                                if (start != p.Start || length != p.Length) parts[pi] = (p.Id, start, length);
                            }
                        }
                    }
                    else keptLast.RemoveAt(keptLast.Count - 1);
                }
                // Remove everything the clamp clips: the items of the
                // lines past the count, and whatever the truncation
                // dropped from the last kept line. Inline-element
                // parts referencing removed items go with them (the
                // union pass resolves every part against the final
                // layout).
                var removeIds = new HashSet<string>(StringComparer.Ordinal);
                for (int li = clampCount; li < firstLayout.Lines.Count; li++)
                    foreach (var id in firstLayout.Lines[li].Fragments) removeIds.Add(id);
                foreach (var id in lastLine.Fragments)
                    if (!keptLast.Contains(id)) removeIds.Add(id);
                if (removeIds.Count > 0)
                {
                    inlineFragments.RemoveAll(f => removeIds.Contains(f.Id));
                    foreach (var entry in inlineElements.Values)
                        entry.Parts.RemoveAll(p => removeIds.Contains(p.Id));
                }
                // The ellipsis item closes the clamped line. It is a
                // word in the words table (so it paints and appears in
                // the line records) whose run offset sits past the
                // run's text: bidi gives it the base level, and the
                // record merger never joins it to the kept text (the
                // clipped text stands between them in the run).
                var anchor = keptLast.Count > 0 ? fragById[keptLast[^1]] : null;
                var ellipsisId = (keptLast.Count > 0 ? keptLast[^1] : run[0].Id) + "#clamp";
                var ellipsisMeasure = measurer.Measure("\u2026", ellipsisFontSize, ellipsisFace);
                inlineFragments.Add(new(ellipsisId,
                    new Size(ellipsisWidth, anchor?.Size.Height ?? ellipsisMeasure.Size.Height),
                    anchor?.Baseline ?? ellipsisMeasure.Baseline));
                words[ellipsisId] = (ellipsisBox ?? run[0], "\u2026", ellipsisFontSize, ellipsisColor, ellipsisFace, runText.Length, 0);
            }
            // The legacy line clamp (section 203), applied as line
            // construction: when the run's block carries a clamp count
            // and the run lays out to more lines than the count, the
            // first layout (the same call the run makes below) learns
            // the lines, ApplyLineClamp removes the clipped content
            // and closes the last kept line with an ellipsis, and the
            // layout below runs on the clamped item list -- so the
            // clamped size is the run's size for every consumer
            // (block height, flex stretch, baselines) by construction,
            // not by a height adjustment after the fact.
            var bounds = new Rect(absX, absY, width, 0);
            if (lineClamp is { } clampCount && clampCount >= 1)
            {
                var firstLayout = floats is not null
                    ? InlineFormatting.LayoutAroundFloats(bounds, inlineFragments, floats, lineIndent: LineIndent, indentFromRight: direction == "rtl", minBandHeight: blockStrut.Height)
                    : InlineFormatting.Layout(bounds, inlineFragments, lineIndent: LineIndent, indentFromRight: direction == "rtl");
                if (firstLayout.Lines.Count > clampCount) ApplyLineClamp(firstLayout, clampCount);
            }
            // Bidirectional resolution for the whole run: the document
            // stays in logical order; the levels arrange each line's items
            // in visual order after line breaking (which UAX #9 requires
            // to happen in logical order). A resolver failure must never
            // break layout — fall back to logical order with a note.
            BidiResult? bidiResult = null;
            if (bidi is not null && runText.Length > 0)
            {
                var para = direction switch { "rtl" => BidiParagraphDirection.RightToLeft, "ltr" => BidiParagraphDirection.LeftToRight, _ => BidiParagraphDirection.Auto };
                try { bidiResult = bidi.Resolve(runText.ToString(), para); }
                catch (Exception ex) { note($"bidi resolution failed ({ex.GetType().Name}); text laid out in logical order."); }
                if (bidiResult is not null && bidiResult.Levels.Length != runText.Length) { note("bidi resolver returned a level count that does not match the text; ignored."); bidiResult = null; }
            }
            byte baseLevel = bidiResult?.IsRightToLeft == true ? (byte)1 : (byte)0;
            byte LevelOf(int runOffset) => bidiResult is { } r && runOffset >= 0 && runOffset < r.Levels.Length ? r.Levels[runOffset] : baseLevel;
            var hangOf = inlineFragments.ToDictionary(f => f.Id, f => f.TrailingHang, StringComparer.Ordinal);
            var breakAfterOf = inlineFragments.ToDictionary(f => f.Id, f => f.BreakAfter, StringComparer.Ordinal);
            // Per-word glyph offset inside its advance box, decided by the
            // visual placement below (an RTL word's trailing space lands
            // on its left; a space whose level differs from its word's can
            // also separate from it — see the ordering pass).
            var glyphOffsets = new Dictionary<string, double>(StringComparer.Ordinal);
            double GlyphOffsetOf(string id) => glyphOffsets.TryGetValue(id, out var go) ? go : 0;
            var layout = floats is not null
                ? InlineFormatting.LayoutAroundFloats(bounds, inlineFragments, floats, lineIndent: LineIndent, indentFromRight: direction == "rtl" || bidiResult?.IsRightToLeft == true, minBandHeight: blockStrut.Height)
                : InlineFormatting.Layout(bounds, inlineFragments, lineIndent: LineIndent, indentFromRight: direction == "rtl" || bidiResult?.IsRightToLeft == true);
            var positions = new Dictionary<string, Rect>(StringComparer.Ordinal);
            foreach (var (id, rect) in layout.Fragments) positions[id] = rect;
            // Visual ordering (UAX #9 L2): re-place each line's items left
            // to right in visual order within the span the logical layout
            // gave the line. The per-line visual order is kept for the
            // line records, whose fragments are listed in visual order.
            var visualOrders = new Dictionary<int, List<string>>();
            if (bidiResult is not null)
            {
                foreach (var line in layout.Lines)
                {
                    var ids = line.Fragments;
                    if (ids.Count == 0) continue;
                    // The ordering items are words AND their trailing
                    // spaces, as separate items with their own levels: a
                    // space whose level differs from its word's (a level-1
                    // space between a level-2 number and a level-2 Latin
                    // word in an RTL paragraph) breaks the run, and
                    // treating word+space as one item orders such pairs
                    // wrong. Inline-blocks are single items at base level.
                    var items = new List<(string? WordId, bool IsSpace, double Width, byte Level)>();
                    foreach (var id in ids)
                    {
                        if (words.TryGetValue(id, out var w))
                        {
                            double hang = hangOf.TryGetValue(id, out var h) ? h : 0;
                            items.Add((id, false, positions[id].Width - hang, LevelOf(w.RunOffset)));
                            if (hang > 0) items.Add((id, true, hang, LevelOf(w.RunOffset + w.Text.Length)));
                        }
                        else items.Add((id, false, positions[id].Width, baseLevel));
                    }
                    var order = VisualOrder(items.Select(it => it.Level).ToArray(), baseLevel);
                    var visualItems = order.Select(i => items[i]).ToList();
                    var wordOrder = visualItems.Where(it => !it.IsSpace).Select(it => it.WordId!).Distinct().ToList();
                    if (!wordOrder.SequenceEqual(ids)) visualOrders[line.Index] = wordOrder;
                    double cursor = ids.Min(id => positions[id].X);
                    for (int vi = 0; vi < visualItems.Count; vi++)
                    {
                        var item = visualItems[vi];
                        if (item.IsSpace) { cursor += item.Width; continue; }
                        var rect = positions[item.WordId!];
                        double wordX = cursor;
                        cursor += item.Width;
                        // The word's advance box spans the word and its
                        // trailing space wherever the space landed: when
                        // the space item sits immediately before the word,
                        // the box starts at the space and the glyphs start
                        // hang-in; immediately after, glyphs start at 0.
                        double rectX = wordX, glyphOffset = 0, rectWidth = rect.Width;
                        bool spaceBefore = vi > 0 && visualItems[vi - 1].IsSpace && visualItems[vi - 1].WordId == item.WordId;
                        bool spaceAfter = vi + 1 < visualItems.Count && visualItems[vi + 1].IsSpace && visualItems[vi + 1].WordId == item.WordId;
                        if (spaceBefore) { rectX = wordX - (hangOf.TryGetValue(item.WordId!, out var hb) ? hb : 0); glyphOffset = wordX - rectX; }
                        else if (!spaceAfter && hangOf.TryGetValue(item.WordId!, out var hn) && hn > 0) rectWidth = rect.Width - hn;
                        positions[item.WordId!] = new Rect(rectX, rect.Y, rectWidth, rect.Height);
                        if (glyphOffset != 0) glyphOffsets[item.WordId!] = glyphOffset;
                    }
                }
            }
            // line-height and text-align belong to the containing block's
            // lines. Text items already carry the used line-height (see
            // ApplyLineHeight in Collect), so a specified line-height
            // sizes text lines directly, above or below the natural
            // height; this pass adds the block strut's participation
            // (below) and stretches lines sized by non-text items.
            // center/right shift each line's content within its
            // segment — the full run width, or the float interval when
            // floats shape the line.
            double specifiedLineHeight = 0;
            if (lineHeight is not null && lineHeight != "normal")
            {
                if (double.TryParse(lineHeight, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var factor)) specifiedLineHeight = factor * fontSize;
                else { try { var c = CssCalc.Parse(lineHeight); specifiedLineHeight = c.IsNumber ? c.Number * fontSize : c.ResolveLength(new CssLengthContext(fontSize, RootFontSize, fontSize, viewportWidth, viewportHeight)) ?? 0; } catch (FormatException) { } }
            }
            // Clearing line breaks: a <br> whose clear is not none
            // ends its line, and the FOLLOWING line is pushed below
            // the floats it clears (the sqlite.org trailing
            // <br clear="both"> shape: the run's height, and so its
            // block container's, extends to the cleared line).
            // (Simple-first geometry stage, step 9 residue S9-6.)
            var clearBreaks = new Dictionary<string, ClearSide>(StringComparer.Ordinal);
            foreach (var (breakId, breakInfo) in breakNodes)
            {
                var side = ClearOf(StyleOf(breakInfo.Node));
                if (side != ClearSide.None) clearBreaks[breakId] = side;
            }
            ClearSide pendingClear = ClearSide.None;
            var shifts = new Dictionary<string, (double Dx, double Dy)>(StringComparer.Ordinal);
            // Every line box also contains the block's strut: a
            // zero-width item in the block's own font and line-height
            // (CSS 2.1 §10.8). The line must reach at least the
            // strut's ascent above its baseline and its descent below
            // it, even when the line's real content is entirely in a
            // smaller or larger font; growth above the baseline shifts
            // the line's fragments down, growth below extends the run.
            var alignOf = new Dictionary<string, LineAlign>(StringComparer.Ordinal);
            foreach (var f in inlineFragments) alignOf[f.Id] = f.Align;
            // Per-line vertical shifts for the line box itself: its top
            // moves only by earlier lines' growth; its baseline also by
            // this line's ascent growth. (Fragment shifts below are
            // align-aware: a top-aligned item rides the line's top and
            // does not move when the baseline sinks.)
            bool indentFromRightNow = direction == "rtl" || bidiResult?.IsRightToLeft == true;
            // Whether a line opens a segment for the text-indent
            // rule: the first line, or a line whose predecessor
            // ended at a forced break (the break item is the last
            // non-marker fragment of its line; an inline edge glued
            // after it does not count, and a word after it means
            // the break was not line-final).
            bool SegmentStart(int lineIndex)
            {
                if (lineIndex == 0) return true;
                InlineLine? prev = null;
                foreach (var l in layout.Lines) if (l.Index == lineIndex - 1) { prev = l; break; }
                if (prev is null) return false;
                bool sawBreak = false;
                for (int fi = prev.Fragments.Count - 1; fi >= 0; fi--)
                {
                    var fid = prev.Fragments[fi];
                    if (words.ContainsKey(fid)) break;
                    if (markerIds.Contains(fid)) continue;
                    if (breakAfterOf.TryGetValue(fid, out var ba) && ba) sawBreak = true;
                }
                return sawBreak;
            }
            var lineTopDy = new Dictionary<int, double>();
            var lineBaselineDy = new Dictionary<int, double>();
            double extraY = 0;
            foreach (var line in layout.Lines)
            {
                if (pendingClear != ClearSide.None && floats is not null)
                {
                    double naturalTop = line.Bounds.Y + extraY;
                    extraY += Math.Max(0, floats.Clearance(naturalTop, pendingClear) - naturalTop);
                    pendingClear = ClearSide.None;
                }
                double lineAscent = line.Baseline - line.Bounds.Y;
                // The strut participates in EVERY line — it is a real
                // zero-width baseline-aligned item in the line box, so
                // it sets a floor under the line's baseline even when
                // the line's content is entirely edge-aligned (an
                // inline-block whose only content is a top-aligned
                // image still takes its baseline from the strut of its
                // own line). The one exception is a line whose items
                // are all hidden controls: display:none content makes
                // no line box at all, so a void line takes neither the
                // strut nor the specified line-height floor below
                // (section 264).
                bool lineIsVoid = line.Fragments.All(id => hiddenItems.Contains(id));
                // The quirks-mode line height calculation quirk
                // (the Quirks Mode Standard's line-height quirk,
                // measured against Chrome): in quirks mode a line
                // that has content of its own -- text, a replaced
                // element, an inline box -- is sized by that content
                // alone; the block's strut does not raise it. A line
                // with no content (an empty line left by a forced
                // break) keeps the strut, so it does not collapse.
                // The specified line-height floor below is a
                // separate term and still applies. (The Hacker News
                // footer, a quirks document: the 10px spacer image's
                // line measured the strut's 16 and pushed the whole
                // footer stack down in steps, +6/+8/+9; section 270.)
                bool quirksContentLine = QuirksMode && !lineIsVoid
                    && line.Fragments.Any(id => !hiddenItems.Contains(id) && !breakNodes.ContainsKey(id));
                double contentAscent = lineAscent;
                double contentDescent = line.Bounds.Height - lineAscent;
                if (quirksContentLine)
                {
                    // The breaker's bounds union includes the break
                    // items, which carry the strut's size; the quirk
                    // sizes the line by its real content, so take the
                    // extent from the non-break fragments. (Zeroing
                    // the break item itself instead disturbed the
                    // clearance path -- a clearing break's line is
                    // not a content line and keeps the strut terms,
                    // section 233; section 270.)
                    double cTop = double.PositiveInfinity, cBottom = double.NegativeInfinity;
                    foreach (var id in line.Fragments)
                    {
                        if (hiddenItems.Contains(id) || breakNodes.ContainsKey(id)) continue;
                        var r = positions[id];
                        if (r.Y < cTop) cTop = r.Y;
                        if (r.Y + r.Height > cBottom) cBottom = r.Y + r.Height;
                    }
                    if (cTop <= cBottom) { contentAscent = line.Baseline - cTop; contentDescent = cBottom - line.Baseline; }
                }
                double targetAscent = lineIsVoid || quirksContentLine ? contentAscent : Math.Max(lineAscent, blockStrut.Baseline);
                double targetDescent = Math.Max(contentDescent, lineIsVoid ? 0 : quirksContentLine ? double.NegativeInfinity : blockStrut.Height - blockStrut.Baseline);
                // The quirks term above is the strut term's ABSENCE, not a
                // floor at 0: a quirks content line is sized by its content
                // alone, and under negative leading the content's own
                // descent is negative -- flooring it at 0 inflated the
                // line box to its baseline (25.9 in place of 20.8 on the
                // section 279 fixture in quirks mode; Chrome keeps 20.8).
                if (specifiedLineHeight > 0 && !lineIsVoid) targetDescent = Math.Max(targetDescent, specifiedLineHeight - targetAscent);
                double ascentGrowth = targetAscent - lineAscent;
                double totalGrowth = ascentGrowth + (targetDescent - (line.Bounds.Height - lineAscent));
                lineTopDy[line.Index] = extraY;
                lineBaselineDy[line.Index] = extraY + ascentGrowth;
                double dy = extraY + ascentGrowth;
                extraY += totalGrowth;
                double dx = 0;
                // text-align start/end resolve against the paragraph
                // direction; the rest are physical. An unspecified
                // text-align is the property's initial value, start —
                // without this, RTL paragraphs never right-anchor.
                var align = textAlign switch
                {
                    "start" or null => bidiResult?.IsRightToLeft == true ? "right" : "left",
                    "end" => bidiResult?.IsRightToLeft == true ? "left" : "right",
                    // The <center> element's internal value aligns
                    // inline content exactly like center.
                    "-webkit-center" => "center",
                    _ => textAlign,
                };
                if (align is "center" or "right" && line.Fragments.Count > 0)
                {
                    double contentLeft = line.Fragments.Min(id => positions[id].X);
                    double contentRight = line.Fragments.Max(id => positions[id].X + positions[id].Width);
                    // A trailing space at the line's end hangs past
                    // the edge: it is not part of the content being
                    // centred or right-anchored, so the hang run at
                    // the line's logical end comes off the content
                    // extent -- off the right for an LTR line, off
                    // the left for an RTL one, whose logical-last
                    // item lands at the visual left (section 257).
                    double hangRun = 0;
                    for (int li = line.Fragments.Count - 1; li >= 0; li--)
                    {
                        var fid = line.Fragments[li];
                        double fw = positions[fid].Width;
                        double fh = hangOf.TryGetValue(fid, out var hv) ? hv : 0;
                        hangRun += fh;
                        if (fw - fh > 0.001 || fh <= 0) break;
                    }
                    if (hangRun > 0)
                    {
                        if (baseLevel % 2 == 1) contentLeft += hangRun;
                        else contentRight -= hangRun;
                    }
                    // The line's segment: the run width, or the interval the
                    // float context leaves at this line's band (the full
                    // width when no floats intrude). A line's own Bounds are
                    // its content box, not the segment.
                    double segLeft = absX, segRight = absX + width;
                    if (floats is not null)
                    {
                        var interval = floats.LineIntervalAt(line.Bounds.Y, line.Bounds.Height);
                        segLeft = Math.Max(absX, interval.Left); segRight = Math.Min(absX + width, interval.Right);
                    }
                    // The line's text-indent narrows its segment
                    // at the inline-start edge (the left for LTR,
                    // the right for an RTL paragraph), for every
                    // line the indent rule covers -- not just the
                    // first (section 259).
                    double segIndent = LineIndent(line.Index, SegmentStart(line.Index));
                    if (segIndent != 0)
                    {
                        if (indentFromRightNow) segRight -= segIndent;
                        else segLeft += segIndent;
                    }
                    dx = align == "center" ? (segLeft + segRight - contentLeft - contentRight) / 2 : segRight - contentRight;
                }
                foreach (var id in line.Fragments)
                {
                    double fdy = alignOf.TryGetValue(id, out var fal) ? fal switch
                    {
                        LineAlign.Top => lineTopDy[line.Index],
                        LineAlign.Bottom => lineTopDy[line.Index] + totalGrowth,
                        _ => dy,
                    } : dy;
                    if (dx != 0 || fdy != 0) shifts[id] = (dx, fdy);
                }
                foreach (var id in line.Fragments)
                    if (clearBreaks.TryGetValue(id, out var clearSide)) pendingClear = clearSide;
            }
            // Relative positioning of inline elements: every part an
            // element registered (its edges, its words, nested boxes)
            // shifts by the element's offset; nested relative elements
            // accumulate because a part is registered under every open
            // ancestor. The layout itself is unaffected — the shift is
            // purely visual, exactly as for block boxes.
            foreach (var (relId, (rdx, rdy)) in inlineRelShifts)
            {
                if (!inlineElements.TryGetValue(relId, out var relEntry)) continue;
                foreach (var (partId, _, _) in relEntry.Parts)
                {
                    var cur = shifts.TryGetValue(partId, out var s) ? s : (0, 0);
                    shifts[partId] = (cur.Item1 + rdx, cur.Item2 + rdy);
                }
            }
            // Fragment rects are the text's ascent+descent box sitting
            // on the line's baseline — the geometry browsers report for
            // text ranges and inline elements, and what backgrounds and
            // hit tests should see. The items' line-height-adjusted
            // heights exist only to size the line box (above); a word
            // under a tight line-height overflows its line box instead
            // of shrinking, and under a loose one it does not stretch.
            // (The box is ascent+descent: the line gap belongs to the
            // line box, not to the fragment — at Arial 16 the reported
            // height is 17, not the natural 18.)
            foreach (var line in layout.Lines)
            {
                foreach (var id in line.Fragments)
                {
                    if (!words.TryGetValue(id, out var w)) continue;
                    var nat = measurer.Measure(w.Text, w.FontSize, w.Face);
                    var rect = positions[id];
                    positions[id] = new Rect(rect.X, line.Baseline - nat.Baseline, rect.Width, nat.FragmentHeight);
                }
            }
            Rect Placed(string id)
            {
                var rect = positions[id];
                return shifts.TryGetValue(id, out var shift) && (shift.Dx != 0 || shift.Dy != 0)
                    ? new Rect(rect.X + shift.Dx, rect.Y + shift.Dy, rect.Width, rect.Height)
                    : rect;
            }
            // The words whose trailing hang falls outside their element's
            // union: the last word of an LTR line (hang past its right
            // edge) and the first word of an RTL line (past its left).
            var hangRightWords = new HashSet<string>(StringComparer.Ordinal);
            var hangLeftWords = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in layout.Lines)
            {
                var ordered = visualOrders.TryGetValue(line.Index, out var visual) ? visual : line.Fragments;
                string? firstWord = ordered.FirstOrDefault(id => words.ContainsKey(id));
                string? lastWord = ordered.LastOrDefault(id => words.ContainsKey(id));
                // The line's direction for hang purposes is the
                // run's BASE direction (the paragraph direction),
                // not the level of whichever word sits first
                // visually: a mixed line that opens with an RTL word
                // is still an LTR line, and its last word's hang
                // falls to the right (section 257).
                bool rtl = baseLevel % 2 == 1;
                if (rtl) { if (firstWord is not null) hangLeftWords.Add(firstWord); }
                else if (lastWord is not null) hangRightWords.Add(lastWord);
            }
            // Each fragment's line and that line's final baseline: an
            // inline element's reported box is, per line it takes part
            // in, the horizontal extent of its parts on that line and
            // vertically its OWN font's ascent+descent box on the line's
            // baseline — a taller child (a bigger font, an image, an
            // inline-block) overflows the element's box instead of
            // stretching it, exactly as browsers report it (a link
            // wrapping a 24px icon reports its 17px font box at 16px).
            var lineIndexOf = new Dictionary<string, int>(StringComparer.Ordinal);
            var lineBaselineFinal = new Dictionary<int, double>();
            foreach (var line in layout.Lines)
            {
                lineBaselineFinal[line.Index] = line.Baseline + (lineBaselineDy.TryGetValue(line.Index, out var bdy) ? bdy : 0);
                foreach (var fid in line.Fragments) lineIndexOf[fid] = line.Index;
            }
            // Register the run's out-of-flow elements now that
            // their markers have final line positions: the static
            // position is the marker's placed X on its line and
            // that line's top -- the point the element would have
            // occupied in flow.
            if (positionedInRun.Count > 0)
            {
                // A registration's static top is its line's top AS
                // FINALLY PLACED: the raw line bounds predate the
                // per-line shifts (strut growth, clearance), which
                // lineTopDy carries -- reading the raw top put a
                // registration a full growth or clearance behind
                // its line (section 259).
                var lineTopOf = new Dictionary<int, double>();
                foreach (var l in layout.Lines) lineTopOf[l.Index] = l.Bounds.Y + (lineTopDy.TryGetValue(l.Index, out var ldy) ? ldy : 0);
                foreach (var (pNode, markerId, pFontSize, pFixed, pTarget) in positionedInRun)
                {
                    double sx = absX, sy = absY;
                    if (positions.TryGetValue(markerId, out var mRect))
                    {
                        sx = Placed(markerId).X;
                        // A trailing collapsible space before the
                        // marker is trimmed from the static X when
                        // nothing in flow follows the marker on its
                        // line: the space hangs at the line's end
                        // and the box continues from the trimmed
                        // point (the space's advance otherwise
                        // survives into the registration, section
                        // 259). When content follows, the space is
                        // interior and stays. LTR paragraphs only:
                        // an RTL line's trailing space hangs at the
                        // visual left, where the marker's X is not
                        // downstream of it.
                        if (!indentFromRightNow && lineIndexOf.TryGetValue(markerId, out var mkLine))
                        {
                            InlineLine? mkLayoutLine = null;
                            foreach (var l in layout.Lines) if (l.Index == mkLine) { mkLayoutLine = l; break; }
                            if (mkLayoutLine is not null)
                            {
                                var frags = mkLayoutLine.Fragments;
                                int mi = -1;
                                for (int fi = 0; fi < frags.Count; fi++) if (frags[fi] == markerId) { mi = fi; break; }
                                bool trailing = mi >= 0;
                                for (int fi = mi + 1; trailing && fi < frags.Count; fi++)
                                    // A forced break after the marker
                                    // is not following content: the
                                    // line ends at the break, so the
                                    // space before the marker is the
                                    // line's trailing hang and trims
                                    // the same way (section 260).
                                    if (!markerIds.Contains(frags[fi]) && !breakNodes.ContainsKey(frags[fi])) trailing = false;
                                if (trailing)
                                {
                                    double trim = 0;
                                    for (int fi = mi - 1; fi >= 0; fi--)
                                    {
                                        var fid = frags[fi];
                                        if (markerIds.Contains(fid)) continue;
                                        double fw = positions.TryGetValue(fid, out var fr) ? fr.Width : 0;
                                        double fh = hangOf.TryGetValue(fid, out var hv) ? hv : 0;
                                        if (fw <= 0) break;
                                        if (fh >= fw - 0.001) { trim += fw; continue; }
                                        trim += fh;
                                        break;
                                    }
                                    sx -= trim;
                                }
                            }
                        }
                        sy = lineIndexOf.TryGetValue(markerId, out var mLine) && lineTopOf.TryGetValue(mLine, out var mTop) ? mTop : mRect.Y;
                    }
                    (pTarget ?? scope)?.Items.Add(new(pNode, sx, sy, pFontSize, pFixed));
                }
            }
            var fragments = new List<Fragment>();
            // Inline element fragments paint first (their backgrounds sit
            // under their text), in document order.
            foreach (var (box, parts, elemFontSize, elemFace, elemPadTop, elemPadBottom) in inlineElements.Values)
            {
                if (parts.Count == 0) continue;
                var ownNat = measurer.Measure(" ", elemFontSize, elemFace);
                double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
                var lineExtents = new Dictionary<int, (double L, double R)>();
                var firstPartOnLine = new Dictionary<int, int>();
                var lastPartOnLine = new Dictionary<int, int>();
                for (int pj = 0; pj < parts.Count; pj++)
                {
                    if (!lineIndexOf.TryGetValue(parts[pj].Id, out var pli)) continue;
                    if (!firstPartOnLine.ContainsKey(pli)) firstPartOnLine[pli] = pj;
                    lastPartOnLine[pli] = pj;
                }
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    var (id, start, len) = parts[pi];
                    var rect = Placed(id);
                    // An atomic part's placed rect is its MARGIN box,
                    // and the margin box is what the element's union
                    // spans: the child's margins are space the
                    // element's line participation occupies. (This
                    // loop once converted the rect down to the
                    // border box; the kernel #donors anchors each
                    // read 16 narrow for it -- their logos carry
                    // 8px side margins and Chrome spans the margin
                    // box, 151 for a 135 logo; section 211.) The
                    // element's vertical extent below remains its
                    // own font box regardless.
                    double subX = rect.X, subW = rect.Width;
                    // An edge part (this element's own or an ancestor's
                    // margin/border/padding item): it bounds the union
                    // horizontally. The owner's border box trims its
                    // margin off the edge; an ancestor's union spans
                    // the whole edge.
                    if ((len == -2 || len == -3) && inlineEdges.TryGetValue(id, out var edge))
                    {
                        if (edge.Owner == box.Id)
                        {
                            if (edge.IsStart) { subX = rect.X + edge.Margin; subW = Math.Max(0, rect.Width - edge.Margin); }
                            else subW = Math.Max(0, rect.Width - edge.Margin);
                        }
                    }
                    // A part of a merged segment (a word shaped as one
                    // segment across an element boundary): slice the
                    // segment's rect to this element's characters by
                    // shaped prefix advances — from the left for LTR
                    // segments, from the right for RTL ones, whose first
                    // logical characters sit rightmost.
                    bool wasSliced = len >= 0 && words.TryGetValue(id, out var wvS) && (start > 0 || len < wvS.Text.Length);
                    if (len >= 0 && words.TryGetValue(id, out var wv) && (start > 0 || len < wv.Text.Length))
                    {
                        double glyphsX = rect.X + GlyphOffsetOf(id);
                        double before, upto, total;
                        if (measurer.ClusterAdvances(wv.Text, wv.FontSize, wv.Face) is { } clusters && clusters.Count == wv.Text.Length)
                        {
                            // Slice by the whole word's shaped cluster
                            // advances: exact at cluster boundaries in
                            // any script.
                            before = 0; upto = 0; total = 0;
                            for (int ci = 0; ci < clusters.Count; ci++)
                            {
                                total += clusters[ci];
                                if (ci < start) before += clusters[ci];
                                if (ci < start + len) upto += clusters[ci];
                            }
                        }
                        else
                        {
                            before = start > 0 ? measurer.Measure(wv.Text[..start], wv.FontSize, wv.Face).Size.Width : 0;
                            upto = measurer.Measure(wv.Text[..(start + len)], wv.FontSize, wv.Face).Size.Width;
                            total = measurer.Measure(wv.Text, wv.FontSize, wv.Face).Size.Width;
                        }
                        if (bidiResult is not null && LevelOf(wv.RunOffset) % 2 == 1)
                        {
                            subX = glyphsX + (total - upto); subW = upto - before;
                        }
                        else { subX = glyphsX + before; subW = upto - before; }
                    }
                    // A word that ends its line hangs its trailing
                    // space past the line's edge; the union follows the
                    // accounted extent (as the line records do), not
                    // the painted advance. A SLICED part is already
                    // character-exact — its slice never included the
                    // hang (the glyph origin skips it), so trimming
                    // here would take the space's width out of the
                    // part's own characters a second time.
                    if (!wasSliced && words.TryGetValue(id, out var wHang) && hangOf.TryGetValue(id, out var hang) && hang > 0
                        && (len < 0 || start + len >= wHang.Text.Length))
                    {
                        if (hangRightWords.Contains(id)) subW = Math.Max(0, subW - hang);
                        else if (hangLeftWords.Contains(id)) { subX += hang; subW = Math.Max(0, subW - hang); }
                        else if (lineIndexOf.TryGetValue(id, out var hli) && lastPartOnLine.TryGetValue(hli, out var lpi) && lpi == pi
                            && !(hangOwners.TryGetValue(id, out var hOwners) && hOwners.Contains(box.Id)))
                        {
                            // The element's last word on the line carries
                            // a boundary space that is not the element's
                            // own content (it lives between elements, or
                            // in a sibling): the union stops at the word,
                            // as it does for a line-final hang. A space
                            // that lives inside this element stays — it
                            // is the element's content.
                            if (bidiResult is not null && LevelOf(wHang.RunOffset) % 2 == 1) { subX += hang; subW = Math.Max(0, subW - hang); }
                            else subW = Math.Max(0, subW - hang);
                        }
                    }
                    // A boundary space that lives inside this element
                    // and precedes its first part on the line (the
                    // element's text starts with a space) belongs to
                    // the element's box: extend the extent over it.
                    double leadGap = 0;
                    if (len != -2 && lineIndexOf.TryGetValue(id, out var gli) && firstPartOnLine.TryGetValue(gli, out var fpi) && fpi == pi
                        && gapBefore.TryGetValue(id, out var gap) && gap.Owners.Contains(box.Id))
                        leadGap = gap.Advance;
                    if (lineIndexOf.TryGetValue(id, out var li))
                    {
                        bool rtlPart = words.TryGetValue(id, out var rtp) && bidiResult is not null && LevelOf(rtp.RunOffset) % 2 == 1;
                        double extL = rtlPart ? subX : subX - leadGap;
                        double extR = rtlPart ? subX + subW + leadGap : subX + subW;
                        if (lineExtents.TryGetValue(li, out var ext)) lineExtents[li] = (Math.Min(ext.L, extL), Math.Max(ext.R, extR));
                        else lineExtents[li] = (extL, extR);
                    }
                    else
                    {
                        // No line claims this part (should not happen
                        // for in-flow content): fall back to its rect.
                        left = Math.Min(left, subX); right = Math.Max(right, subX + subW);
                        top = Math.Min(top, rect.Y); bottom = Math.Max(bottom, rect.Y + rect.Height);
                    }
                }
                foreach (var (li, ext) in lineExtents)
                {
                    // Vertically the element's own font box, extended by
                    // its own vertical padding and border (both paint
                    // and report for non-replaced inlines); its
                    // line-height does NOT extend the reported box. A
                    // relative element's vertical offset shifts the
                    // box with its parts (the horizontal extents above
                    // already ride the placed, shifted part rects; the
                    // baseline-derived vertical extent must add the
                    // same dy, or a top-offset inline reported at its
                    // unshifted line position).
                    double lb = lineBaselineFinal[li] + (inlineRelShifts.TryGetValue(box.Id, out var relShift) ? relShift.Dy : 0);
                    left = Math.Min(left, ext.L); right = Math.Max(right, ext.R);
                    top = Math.Min(top, lb - ownNat.Baseline - elemPadTop);
                    bottom = Math.Max(bottom, lb - ownNat.Baseline + ownNat.FragmentHeight + elemPadBottom);
                }
                var union = new Rect(left, top, right - left, bottom - top);
                fragments.Add(new(box.Id, box.Value.SourceNodeId, union, union, null));
            }
            foreach (var fragment in inlineFragments)
            {
                var rect = Placed(fragment.Id);
                if (inlineBlocks.TryGetValue(fragment.Id, out var ib))
                {
                    double ibDx = rect.X + ib.Margin.Left - ib.BorderBox.X + ib.OffsetX;
                    double ibDy = rect.Y + ib.Margin.Top - ib.BorderBox.Y + ib.OffsetY;
                    fragments.AddRange(Translate(ib.Fragments, ibDx, ibDy));
                    // Positioned descendants of the inline-block were
                    // registered in the shared scope from its local
                    // (0, 0) layout; they ride the item's placement
                    // translation like its fragments. (Without this, a
                    // positioned box inside an inline-block -- the
                    // Slashdot sr-only label inside an icon anchor
                    // inside an inline-block list item -- resolved at
                    // its local coordinates near the page corner;
                    // step 9 residue S9-4 completion.)
                    if (ib.ScopeCount > 0) TranslateScopeRange(ib.Scope, ib.ScopeStart, ib.ScopeCount, ibDx, ibDy);
                }
                else if (words.TryGetValue(fragment.Id, out var wv))
                {
                    var (source, word, wordFontSize, wordColor, wordFace, runOffset, sourceOffset) = wv;
                    fragments.Add(new(fragment.Id, source.Value.SourceNodeId, rect, rect, word, wordFontSize, wordColor, wordFace.Family, wordFace.Weight, wordFace.Italic, sourceOffset, GlyphOffsetOf(fragment.Id), LetterSpacing: wordFace.LetterSpacingAt(wordFontSize), WordSpacing: wordFace.WordSpacingAt(wordFontSize)));
                }
                else if (breakNodes.TryGetValue(fragment.Id, out var brInfo))
                {
                    // A forced break (<br>): it paints nothing, but it
                    // carries a box so box comparisons and hit-testing
                    // can see it — the zero-width ascent+descent box of
                    // its own font, sitting on the baseline of the line
                    // it terminates (the item itself contributed the
                    // strut to that line's height; the reported box is
                    // the natural font box, like a word's).
                    var nat = measurer.Measure(" ", brInfo.FontSize, brInfo.Face);
                    double lineBaseline = rect.Y + brInfo.ItemBaseline;
                    var brRect = new Rect(rect.X, lineBaseline - nat.Baseline, 0, nat.FragmentHeight);
                    fragments.Add(new(fragment.Id, brInfo.Node.Value.SourceNodeId, brRect, brRect, null));
                }
            }
            fragments.AddRange(runFloatFragments);
            // Positioned inline elements that acted as containing
            // blocks for descendants collected in this run: resolve
            // their scopes against their union boxes (the padding
            // box inside the element's reported border box), the
            // same resolution LayoutBox performs for positioned
            // block boxes; fixed descendants left in the scope
            // bubble to the run's own scope, as there.
            var inlineCbLines = new List<LayoutLine>();
            foreach (var (cbBox, cbScope, cbBorder) in inlineCbScopes)
            {
                if (cbScope.Items.Count == 0) continue;
                Rect cbRect;
                var unionFrag = fragments.LastOrDefault(fr => fr.BoxId == cbBox.Id);
                if (unionFrag is not null) cbRect = unionFrag.BorderBox;
                else
                {
                    // No parts of its own (it held only out-of-flow
                    // content): a zero-size box at the first
                    // registration's static position.
                    var firstReg = cbScope.Items[0];
                    cbRect = new Rect(firstReg.StaticX, firstReg.StaticY, 0, 0);
                }
                var paddingBox = new Rect(cbRect.X + cbBorder.Left, cbRect.Y + cbBorder.Top,
                    Math.Max(0, cbRect.Width - cbBorder.Left - cbBorder.Right),
                    Math.Max(0, cbRect.Height - cbBorder.Top - cbBorder.Bottom));
                var (scopedFragments, scopedLines) = ResolvePositioned(cbScope, paddingBox, initial: false);
                fragments.AddRange(scopedFragments);
                inlineCbLines.AddRange(scopedLines);
                if (scope is not null) { scope.Items.AddRange(cbScope.Items); cbScope.Items.Clear(); }
            }
            // Line records for the debug/comparison tooling: final placed
            // positions, the interval each line was broken against, and the
            // baseline shifted by any line-height stretch. Word fragments
            // only — an inline-block on the line appears as a gap.
            var runLines = new List<LayoutLine>();
            foreach (var line in layout.Lines)
            {
                var lineFragments = new List<LayoutLineFragment>();
                double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
                // Fragments are listed in visual order (the order they are
                // placed left to right); SourceOffset on each preserves the
                // mapping back to the logical-order source.
                var orderedIds = visualOrders.TryGetValue(line.Index, out var visual) ? visual : line.Fragments;
                // The line's accounted extent excludes the hanging part
                // of its edge fragments: a trailing space (or ideographic
                // space) paints past the line's right edge in LTR (left
                // edge in RTL) without counting into the line's width —
                // the same accounting the line breaker used.
                // The edge fragments for hang purposes are the first and
                // last WORD fragments — the raw item list can end with a
                // break item, which carries no hang and is not a word.
                string? firstWordId = orderedIds.FirstOrDefault(id => words.ContainsKey(id));
                string? lastWordId = orderedIds.LastOrDefault(id => words.ContainsKey(id));
                bool rtlLine = bidiResult is not null && firstWordId is not null && LevelOf(words[firstWordId].RunOffset) % 2 == 1;
                // The record's fragments are WORDS: pieces shaped as
                // separate segments only because a font or line-height
                // change breaks the shaping run (a bold "red" and the
                // plain "." after it) still form one word when they are
                // character-contiguous in the run, glyph-adjacent on the
                // line, and the seam is not whitespace. Same-node pieces
                // (CJK splits) stay separate; consumers chain those by
                // source offset.
                int lastRunStart = -1, lastRunEnd = -1;
                for (int vi = 0; vi < orderedIds.Count; vi++)
                {
                    var id = orderedIds[vi];
                    if (!words.TryGetValue(id, out var w)) continue;
                    var rect = Placed(id);
                    double hang = hangOf.TryGetValue(id, out var hh) ? hh : 0;
                    bool merged = false;
                    if (lineFragments.Count > 0 && lastRunStart >= 0)
                    {
                        var prev = lineFragments[^1];
                        bool appends = w.RunOffset == lastRunEnd;
                        bool prepends = w.RunOffset + w.Text.Length == lastRunStart;
                        if ((appends || prepends) && prev.SourceNodeId != w.Box.Value.SourceNodeId)
                        {
                            string before = appends ? prev.Text : w.Text, after = appends ? w.Text : prev.Text;
                            double gap = appends ? rect.X - (prev.Rect.X + prev.Rect.Width) : prev.Rect.X - (rect.X + rect.Width);
                            if (Math.Abs(gap) < 1.0 && before.Length > 0 && after.Length > 0
                                && !char.IsWhiteSpace(before[^1]) && !char.IsWhiteSpace(after[0]))
                            {
                                var union = new Rect(Math.Min(prev.Rect.X, rect.X), Math.Min(prev.Rect.Y, rect.Y),
                                    Math.Max(prev.Rect.X + prev.Rect.Width, rect.X + rect.Width) - Math.Min(prev.Rect.X, rect.X),
                                    Math.Max(prev.Rect.Y + prev.Rect.Height, rect.Y + rect.Height) - Math.Min(prev.Rect.Y, rect.Y));
                                lineFragments[^1] = prev with { Text = before + after, Rect = union, TrailingHang = appends ? hang : prev.TrailingHang };
                                if (appends) lastRunEnd = w.RunOffset + w.Text.Length; else lastRunStart = w.RunOffset;
                                merged = true;
                            }
                        }
                    }
                    if (!merged)
                    {
                        lineFragments.Add(new(w.Box.Value.SourceNodeId, w.Text, rect, w.FontSize, w.Face.Family, w.Face.Weight, w.Face.Italic, w.SourceOffset, bidiResult is not null ? LevelOf(w.RunOffset) : 0, GlyphOffsetOf(id), hang));
                        lastRunStart = w.RunOffset; lastRunEnd = w.RunOffset + w.Text.Length;
                    }
                    double accLeft = rect.X + (rtlLine && id == firstWordId ? hang : 0);
                    double accRight = rect.X + rect.Width - (!rtlLine && id == lastWordId ? hang : 0);
                    left = Math.Min(left, accLeft); top = Math.Min(top, rect.Y);
                    right = Math.Max(right, accRight); bottom = Math.Max(bottom, rect.Y + rect.Height);
                }
                if (lineFragments.Count == 0) continue;
                double segLeft = absX, segRight = absX + width;
                if (floats is not null)
                {
                    // The float interval is in the shared context's bounds,
                    // which can be wider than this run (nested blocks): the
                    // segment the line was actually broken against is the
                    // intersection, exactly as LineBuilder clamps it.
                    var interval = floats.LineIntervalAt(line.Bounds.Y, line.Bounds.Height);
                    segLeft = Math.Max(absX, interval.Left); segRight = Math.Min(absX + width, interval.Right);
                }
                double dy = lineBaselineDy.TryGetValue(line.Index, out var bdy2) ? bdy2 : 0;
                runLines.Add(new(null, line.Index, new Rect(left, top, right - left, bottom - top), line.Baseline + dy, segLeft, segRight, lineFragments));
            }
            // The raw scaffold lines (every line, including wordless
            // ones the records above skip): a containing box's baseline
            // is its last line box's baseline, wordless or not — an
            // inline-block holding only an image still has one.
            var rawLines = layout.Lines.Select(line =>
            {
                double tdy = lineTopDy.TryGetValue(line.Index, out var tv) ? tv : 0;
                double bdy = lineBaselineDy.TryGetValue(line.Index, out var bv) ? bv : 0;
                return new InlineLine(line.Index, new Rect(line.Bounds.X, line.Bounds.Y + tdy, line.Bounds.Width, line.Bounds.Height), line.Baseline + bdy, line.Fragments);
            }).ToList();
            runLines.AddRange(inlineCbLines);
            double runHeight = layout.ContentHeight + extraY;
            if (pendingClear != ClearSide.None && floats is not null && layout.Lines.Count > 0)
            {
                // A clearing break as the run's last content: the line
                // it would have started still takes the cleared
                // position, extending the run (and its container) to
                // the floats' bottom without adding a line's height.
                var lastLine = layout.Lines[^1];
                double virtualTop = lastLine.Bounds.Y + lastLine.Bounds.Height + extraY;
                runHeight = Math.Max(runHeight, floats.Clearance(virtualTop, pendingClear) - absY);
            }
            return (fragments, runHeight, runLines, rawLines);
        }
    }
}

/// <summary>Relayout decomposition profiling (scrolling programme,
/// Report 7, WS4 - profiling only; no optimisation is built on it).
/// Enabled by NCT_LAYOUT_PROFILE=1. When disabled, every hook in
/// the layout path is a single null check on the run object. One
/// report is produced per DocumentLayout.Layout call and drained by
/// the host (the browser logs them under [layout]).</summary>
public static class LayoutProfile
{
    public static bool Enabled = Environment.GetEnvironmentVariable("NCT_LAYOUT_PROFILE") == "1";

    private static readonly List<string> Reports = new();

    public static IReadOnlyList<string> DrainReports()
    {
        lock (Reports) { var taken = Reports.ToArray(); Reports.Clear(); return taken; }
    }

    internal static void AddReport(string report) { lock (Reports) Reports.Add(report); }
}

/// <summary>One layout's profile accumulators. Formatting time is
/// SELF time per box kind (a LayoutBox frame's elapsed time minus
/// its child LayoutBox frames'), so the categories sum to the
/// geometry total without double counting nesting. Intrinsic and
/// positioned time are TOP-LEVEL inclusive (nested calls counted
/// separately as calls). Text-measurement time is measured at the
/// measurer the host supplied - inside the layout, so it overlaps
/// the formatting and intrinsic figures by construction; the
/// report's job is attribution, and the overlaps are stated where
/// the numbers are consumed.</summary>
internal sealed class ProfileRun
{
    private readonly long[] formattingSelfTicks = new long[6];
    private readonly List<(long Start, long ChildTicks, int Category)> boxStack = new();
    private readonly Dictionary<string, int> boxVisits = new(StringComparer.Ordinal);
    private readonly HashSet<string> measureKeys = new(StringComparer.Ordinal);
    private int intrinsicDepth;
    private long intrinsicStart;
    private int positionedDepth;
    private long positionedStart;

    public int LayoutBoxCalls;
    public int MinContentCalls;
    public int MaxContentCalls;
    public int IntrinsicTopLevelCalls;
    public long IntrinsicTopTicks;
    public int PositionedCalls;
    public long PositionedTopTicks;
    public long MeasureCalls;
    public long MeasureTicks;
    public long OverflowTicks;

    private static int CategoryOf(BoxKind kind) => kind switch
    {
        BoxKind.Block => 0,
        BoxKind.Inline or BoxKind.InlineBlock => 1,
        BoxKind.Flex => 2,
        BoxKind.Grid => 3,
        BoxKind.Table or BoxKind.TableRowGroup or BoxKind.TableRow or BoxKind.TableCell
            or BoxKind.TableColumnGroup or BoxKind.TableColumn or BoxKind.TableCaption => 4,
        _ => 5,
    };

    public void EnterBox(TreeDocument<BoxData>.Node box)
    {
        LayoutBoxCalls++;
        boxVisits[box.Id] = boxVisits.TryGetValue(box.Id, out var n) ? n + 1 : 1;
        boxStack.Add((System.Diagnostics.Stopwatch.GetTimestamp(), 0, CategoryOf(box.Value.Kind)));
    }

    public void ExitBox()
    {
        var frame = boxStack[^1];
        boxStack.RemoveAt(boxStack.Count - 1);
        var elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - frame.Start;
        formattingSelfTicks[frame.Category] += elapsed - frame.ChildTicks;
        if (boxStack.Count > 0)
        {
            var parent = boxStack[^1];
            boxStack[^1] = (parent.Start, parent.ChildTicks + elapsed, parent.Category);
        }
    }

    public void EnterIntrinsic(bool maxContent)
    {
        if (maxContent) MaxContentCalls++; else MinContentCalls++;
        if (intrinsicDepth++ == 0)
        {
            IntrinsicTopLevelCalls++;
            intrinsicStart = System.Diagnostics.Stopwatch.GetTimestamp();
        }
    }

    public void ExitIntrinsic()
    {
        if (--intrinsicDepth == 0)
            IntrinsicTopTicks += System.Diagnostics.Stopwatch.GetTimestamp() - intrinsicStart;
    }

    public void EnterPositioned()
    {
        PositionedCalls++;
        if (positionedDepth++ == 0) positionedStart = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public void ExitPositioned()
    {
        if (--positionedDepth == 0)
            PositionedTopTicks += System.Diagnostics.Stopwatch.GetTimestamp() - positionedStart;
    }

    public void NoteMeasure(string key, long ticks)
    {
        MeasureCalls++;
        MeasureTicks += ticks;
        measureKeys.Add(key);
    }

    public string Format(int fragments)
    {
        static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var repeatedBoxes = 0;
        var maxVisits = 0;
        var extraVisits = 0;
        foreach (var visits in boxVisits.Values)
        {
            if (visits > 1) repeatedBoxes++;
            if (visits > maxVisits) maxVisits = visits;
            extraVisits += visits - 1;
        }
        return $"profile fragments={fragments} layoutBoxCalls={LayoutBoxCalls} distinctBoxes={boxVisits.Count} repeatedBoxes={repeatedBoxes} maxBoxVisits={maxVisits} extraBoxVisits={extraVisits} formattingSelfMs block={Ms(formattingSelfTicks[0]):F1} inline={Ms(formattingSelfTicks[1]):F1} flex={Ms(formattingSelfTicks[2]):F1} grid={Ms(formattingSelfTicks[3]):F1} table={Ms(formattingSelfTicks[4]):F1} other={Ms(formattingSelfTicks[5]):F1} intrinsicTopMs={Ms(IntrinsicTopTicks):F1} intrinsicTopCalls={IntrinsicTopLevelCalls} minContentCalls={MinContentCalls} maxContentCalls={MaxContentCalls} positionedTopMs={Ms(PositionedTopTicks):F1} positionedCalls={PositionedCalls} measureCalls={MeasureCalls} measureDistinct={measureKeys.Count} measureMs={Ms(MeasureTicks):F1} overflowMs={Ms(OverflowTicks):F1}";
    }
}
