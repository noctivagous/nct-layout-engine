using System.Globalization;
using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

public enum BoxKind { Block, Inline, InlineBlock, Flex, Grid, Table, TableRowGroup, TableRow, TableCell, TableColumnGroup, TableColumn, TableCaption }

/// <summary>One box in the generated box tree. SourceNodeId is null for anonymous boxes; Text carries text-box content.
/// ReplacedWidth/ReplacedHeight carry a replaced element's intrinsic size (images), when known.</summary>
public sealed record BoxData(string? SourceNodeId, BoxKind Kind, bool Anonymous = false, string? Text = null, int ColumnSpan = 1, int RowSpan = 1, double? ReplacedWidth = null, double? ReplacedHeight = null, string? Direction = null, bool ForcedBreak = false, ControlKind? Control = null, double? ControlBaseline = null, bool StraddledLegend = false, bool SvgViewportWidth = false, Rect? SvgBounds = null, AffineTransform? SvgTransform = null, SvgViewportSpec? SvgViewport = null, bool ReplacedRatioOnly = false, string? MarkerText = null, ListMarkerGlyph MarkerGlyph = ListMarkerGlyph.None, bool MarkerInside = false, IReadOnlyList<string>? SplitAncestors = null, bool SplitContinuation = false, bool SplitContinued = false, bool ControlMetricsBorderBox = false);

/// <summary>The geometric list-marker glyphs (CSS Lists): the
/// bullet shapes layout places as shapes rather than text.
/// Counter and string list-style-types travel as MarkerText on
/// the box instead. (Leads backlog block B item 2.)</summary>
public enum ListMarkerGlyph { None, Disc, Circle, Square }

/// <summary>An &lt;svg&gt; element's viewport data, carried on its box:
/// the parsed viewBox (null fields when the attribute is absent or
/// malformed), the preserveAspectRatio alignment (null = the
/// xMidYMid default) and whether it is meet (true) or slice, and --
/// for a nested svg -- its x/y position and width/height attributes
/// in its parent's coordinate space (null sizes when the attributes
/// are absent or percentages, which this slice does not resolve).
/// The root svg's own x/y/sizes are unused: layout maps its subtree
/// through the viewBox against the root's used content box.</summary>
public sealed record SvgViewportSpec(double? ViewBoxX, double? ViewBoxY, double? ViewBoxWidth, double? ViewBoxHeight, string? PreserveAlign, bool PreserveMeet, double X, double Y, double? Width, double? Height);

/// <summary>Host-supplied geometry for SVG-internal elements: the
/// element's own geometry bounds in its local coordinate space (the
/// space its parent maps through the element's transform attribute;
/// the element's own transform is NOT applied, descendants' bounds
/// are NOT included -- containers union their children's boxes in
/// layout), or null when the element has no geometry the host
/// evaluates (text, unknown leaves). The engine never parses path
/// data or shape geometry; the host's paint layer already evaluates
/// the subtree to paint it, so it answers here too -- the same
/// division of labour as images and controls. For a &lt;use&gt;, the
/// bounds are the referenced element's bounds in the use's parent
/// space (the x/y translation applied), as the host's geometry
/// service computes them.</summary>
public interface ISvgGeometryProvider
{
    Rect? GetLocalBounds(BrowserDocument document, BrowserDocument.Node node, IReadOnlyDictionary<string, ComputedStyle> styles);
}

/// <summary>The form-control families the control host contract covers.
/// The list grows by family; every kind travels the one host path —
/// classification here, intrinsic measurement by the host, then layout
/// box, painting, hit testing, focus and accessibility on the host
/// side, keyed by source node id.</summary>
public enum ControlKind { TextInput, Button, Checkbox, Radio, TextArea, Select, Range, Color, File, ImageButton, Hidden, Progress, Meter }

/// <summary>Host-measured intrinsic size of a form control. The
/// default semantics are a replaced element's intrinsic size: the
/// content-box size CSS sizing starts from (padding and border add
/// on top, as they do for images). BorderBox changes the terms for
/// the families whose measured size already includes their UA
/// chrome (buttons, selects, color, checkbox, radio, range): their
/// numbers are the border-box total. Layout converts between the
/// metrics' own terms and the element's box-sizing, so an author
/// box-sizing never distorts an auto size in either direction;
/// box-sizing governs only CSS-specified sizes. Baseline, when the
/// control has one, is the offset of its text baseline from its
/// content-box top (a button aligns on its label's baseline, not
/// its bottom edge); null means the bottom-edge fallback, as for
/// replaced elements.</summary>
public readonly record struct ControlMetrics(double Width, double Height, double? Baseline = null, bool BorderBox = false);

/// <summary>The control host contract, engine side: box generation
/// classifies control elements (tag + type attribute) and asks the
/// host for their intrinsic size at the element's resolved font. The
/// host owns everything stateful about controls — current value,
/// focus, painting, editing, activation, accessibility records.</summary>
public interface IControlInfoProvider
{
    /// <summary>The control's intrinsic size at the given font.
    /// lineHeightPx is the control's used line height in pixels
    /// when its computed line-height is a definite value (a length,
    /// a percentage or a number, resolved against its font size);
    /// null when the computed value is normal, in which case the
    /// font's natural line height rules. A control's used line
    /// height is its own: the UA sheet gives controls
    /// line-height: normal, so an ancestor's line-height never
    /// reaches a control, as Chrome measures.</summary>
    ControlMetrics? GetControlMetrics(string sourceNodeId, ControlKind kind, double fontSize, FontFace face, double? lineHeightPx);
}

/// <summary>Host-supplied intrinsic sizes for replaced elements, keyed by source node id.
/// The engine never fetches anything; the host resolves and decodes.</summary>
public interface IImageInfoProvider
{
    (double Width, double Height)? GetIntrinsicSize(string sourceNodeId);
    /// <summary>Whether the node's image has an intrinsic aspect
    /// ratio but no intrinsic size (an SVG image document whose
    /// root carries a viewBox and neither an absolute width nor
    /// height): the reported size is then a fitted default, not a
    /// natural size, and layout applies the ratio-only default
    /// sizing -- the containing block's width, with the height
    /// derived through the ratio (simple-first geometry stage,
    /// block step 7 item 3; Checks section 218). Default: a
    /// natural size.</summary>
    bool IsRatioOnly(string sourceNodeId) => false;
}

public sealed record GeneratedBoxes(TreeDocument<BoxData> Document, string? RootId, IReadOnlyList<TreeDocument<BoxData>.Node> All, IReadOnlyList<string> Diagnostics,
    IReadOnlyList<string>? ScopedDiagnosticSources = null);

/// <summary>Formats a list-item ordinal in a counter style (CSS
/// Counter Styles): decimal, decimal-leading-zero, bijective
/// base-26 alphabetic, and additive roman numerals. A value
/// outside the style's range falls back to decimal, as the spec
/// requires. (Leads backlog block B item 2.)</summary>
public static class ListCounterFormat
{
    public static string Format(int value, string style) => style switch
    {
        "decimal" => value.ToString(CultureInfo.InvariantCulture),
        "decimal-leading-zero" => (value < 0 ? "-" : "") + Math.Abs(value).ToString("00", CultureInfo.InvariantCulture),
        "lower-alpha" or "lower-latin" => Alpha(value, upper: false),
        "upper-alpha" or "upper-latin" => Alpha(value, upper: true),
        "lower-roman" => Roman(value, upper: false),
        "upper-roman" => Roman(value, upper: true),
        _ => value.ToString(CultureInfo.InvariantCulture),
    };

    private static string Alpha(int value, bool upper)
    {
        if (value <= 0) return value.ToString(CultureInfo.InvariantCulture);
        var chars = new List<char>();
        int v = value;
        while (v > 0) { v--; chars.Insert(0, (char)((upper ? 'A' : 'a') + v % 26)); v /= 26; }
        return new string(chars.ToArray());
    }

    private static string Roman(int value, bool upper)
    {
        if (value <= 0 || value > 3999) return value.ToString(CultureInfo.InvariantCulture);
        (int, string)[] table = [(1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i")];
        var result = new System.Text.StringBuilder();
        int v = value;
        foreach (var (amount, glyph) in table) while (v >= amount) { result.Append(glyph); v -= amount; }
        var text = result.ToString();
        return upper ? text.ToUpperInvariant() : text;
    }
}

/// <summary>
/// DOM + computed style -> box tree, riding the generic TreeDocument with box payloads.
/// Implemented: display:none pruning, whitespace-only text dropped when a block-level
/// sibling exists, anonymous block boxes wrapping inline runs inside block containers,
/// blockification of flex/grid items, table row/cell/group boxes with colspan/rowspan
/// carried from the source attributes, and anonymous rows wrapping orphan cells.
/// Table fixup follows CSS 2.1 §17.2.1: whitespace-only text inside a table,
/// row group or row generates no box, and content that is not table-internal
/// (a misplaced element or text run — a script-inserted form is the classic
/// case) is wrapped in anonymous row/cell boxes instead of being dropped.
/// Inline boxes are split around in-flow block-level descendants
/// (CSS 2.1 section 9.2.1.1): the inline element generates one
/// inline piece box per in-flow segment, the block-level children
/// become siblings of the pieces in the parent container, and each
/// hoisted block carries its split ancestors so layout and the
/// geometry consumers can fold its rect into each ancestor's
/// reported union. display:contents promotion is implemented
/// (section 277): the element generates no box and its children
/// and pseudo-elements splice into its parent's child list; the
/// Inline kind survives only as the fallback for a contents
/// element reached outside a child list (the document root).
/// Table fixup runs as one unified pass (section 277): proper
/// cells and misplaced content share an anonymous row, and
/// table-internal boxes nested inside block containers are
/// wrapped in an anonymous table in place.
/// </summary>
public static class BoxGeneration
{
    /// <summary>Which control kind an element is, by tag and (for
    /// input) type - the one classification the box generator and the
    /// host's control-state creation share. Null for non-controls.</summary>
    public static ControlKind? ClassifyControlNode(BrowserDocument.Node source)
    {
        if (string.Equals(source.Name, "button", StringComparison.OrdinalIgnoreCase)) return ControlKind.Button;
        if (string.Equals(source.Name, "textarea", StringComparison.OrdinalIgnoreCase)) return ControlKind.TextArea;
        if (string.Equals(source.Name, "select", StringComparison.OrdinalIgnoreCase)) return ControlKind.Select;
        if (string.Equals(source.Name, "progress", StringComparison.OrdinalIgnoreCase)) return ControlKind.Progress;
        if (string.Equals(source.Name, "meter", StringComparison.OrdinalIgnoreCase)) return ControlKind.Meter;
        if (!string.Equals(source.Name, "input", StringComparison.OrdinalIgnoreCase)) return null;
        var type = (source.GetAttribute("type") ?? "text").Trim().ToLowerInvariant();
        return type switch
        {
            "button" or "submit" or "reset" => ControlKind.Button,
            "checkbox" => ControlKind.Checkbox,
            "radio" => ControlKind.Radio,
            "range" => ControlKind.Range,
            "color" => ControlKind.Color,
            "file" => ControlKind.File,
            "image" => ControlKind.ImageButton,
            "hidden" => ControlKind.Hidden,
            // The date/time types are text-editable controls in
            // this slice: they render, edit, validate and submit
            // as text; calendar/clock picker UI is not modelled.
            _ => ControlKind.TextInput,
        };
    }

    public static GeneratedBoxes Generate(BrowserDocument document, IReadOnlyDictionary<string, ComputedStyle> styles, IImageInfoProvider? images = null, IControlInfoProvider? controls = null, IReadOnlyDictionary<string, ComputedStyle>? pseudoStyles = null, ISvgGeometryProvider? svgGeometry = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(styles);
        var tree = new TreeDocument<BoxData>();
        var all = new List<TreeDocument<BoxData>.Node>();
        var diagnostics = new List<string>();
        // Only generated-content diagnostics have a known origin whose
        // containing block can be fenced during prefix layout. All other
        // diagnostics retain the whole-document bail.
        var scopedDiagnosticSources = new List<string>();
        int counter = 0;
        string NewId() => $"box{++counter}";
        string DisplayOf(BrowserDocument.Node node) => styles.TryGetValue(node.Id, out var style) ? style.Get("display") ?? "inline" : "inline";
        // A content-visibility:hidden subtree takes no part in
        // box generation (CSS Contain 3, Tier-3 slice E): the
        // element itself keeps its principal box (sized as if
        // empty -- section 121 pins the kept fragment), but its
        // children, text and generated content produce nothing
        // (T4 usa-gov: the script-set hidden banner rendered its
        // whole 96px subtree). content-visibility is not
        // inherited: only the element's own computed value
        // hides its subtree.
        bool SubtreeHidden(BrowserDocument.Node node) => DisplayOf(node) != "none"
            && styles.TryGetValue(node.Id, out var own) && own.Get("content-visibility") == "hidden";
        // Shadow DOM (slice 109 + flat tree): an element with a
        // shadow root renders the shadow root's children instead
        // of its light children, except <slot> placeholders
        // render their assigned light children (matching slot=
        // name, or every unassigned slottable for the default
        // slot), falling back to the slot's own children when
        // nothing is assigned. The same expansion applies to
        // slots nested anywhere in the shadow tree; only
        // slotchange/assignedNodes APIs are not implemented.
        static bool IsSlotElement(BrowserDocument.Node child) =>
            child.Kind == BrowserNodeKind.Element
            && string.Equals(child.Name, "slot", StringComparison.OrdinalIgnoreCase);
        IReadOnlyList<BrowserDocument.Node> EffectiveChildren(BrowserDocument.Node node)
        {
            if (document.ShadowRootOf(node) is not { } shadow)
                return SubtreeHidden(node) ? [] : node.Children;
            var hasSlot = false;
            foreach (var child in shadow.Children)
                if (IsSlotElement(child)) { hasSlot = true; break; }
            if (!hasSlot) return shadow.Children;
            var flat = new List<BrowserDocument.Node>(shadow.Children.Count + node.Children.Count);
            foreach (var child in shadow.Children)
            {
                if (!IsSlotElement(child)) { flat.Add(child); continue; }
                var assigned = AssignedNodes(node, child.GetAttribute("name") ?? "");
                if (assigned.Count != 0) flat.AddRange(assigned);
                else
                    foreach (var fallback in child.Children) flat.Add(fallback);
            }
            return flat;
        }
        static IReadOnlyList<BrowserDocument.Node> AssignedNodes(BrowserDocument.Node host, string name)
        {
            var assigned = new List<BrowserDocument.Node>(host.Children.Count);
            foreach (var light in host.Children)
            {
                if (light.Kind == BrowserNodeKind.Comment) continue;
                if (light.Kind == BrowserNodeKind.Text)
                {
                    if (name.Length != 0) continue;
                }
                else if (light.Kind != BrowserNodeKind.Element) continue;
                else if ((light.GetAttribute("slot") ?? "") != name) continue;
                assigned.Add(light);
            }
            return assigned;
        }
        // A <slot> nested anywhere inside a shadow tree (not only
        // as a direct shadow-root child) renders its host's
        // assigned nodes in place. The walk up stops at the first
        // shadow boundary: a slot in another host's light tree --
        // or in no shadow tree at all -- keeps the legacy
        // rendering (its fallback children), because it is not a
        // slot of that outer tree; its own host assigns it as an
        // element if at all.
        IReadOnlyList<BrowserDocument.Node>? SlottedNodes(BrowserDocument.Node slotChild)
        {
            if (!IsSlotElement(slotChild)) return null;
            var cursor = slotChild.Parent;
            while (cursor is not null)
            {
                if (document.HostOf(cursor) is { } host)
                    return AssignedNodes(host, slotChild.GetAttribute("name") ?? "");
                if (document.ShadowRootOf(cursor) is not null) return null;
                cursor = cursor.Parent;
            }
            return null;
        }
        IReadOnlyList<BrowserDocument.Node> ExpandSlots(IReadOnlyList<BrowserDocument.Node> children)
        {
            List<BrowserDocument.Node>? expanded = null;
            int copied = 0;
            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                var replacement = IsSlotElement(child) && DisplayOf(child) != "none"
                    ? SlottedNodes(child) : null;
                if (replacement is not { Count: > 0 })
                {
                    if (expanded is not null) expanded.Add(child);
                    continue;
                }
                expanded ??= new List<BrowserDocument.Node>(children.Count + replacement.Count);
                for (; copied < i; copied++) expanded.Add(children[copied]);
                copied = i + 1;
                expanded.AddRange(replacement);
            }
            return expanded ?? children;
        }
        BoxKind KindFor(string display, string tag)
        {
            switch (display)
            {
                case "block": case "list-item": case "flow-root": case "-webkit-box": return BoxKind.Block;
                case "inline": return BoxKind.Inline;
                case "inline-block": case "-webkit-inline-box": return BoxKind.InlineBlock;
                case "flex": case "inline-flex": return BoxKind.Flex;
                case "grid": case "inline-grid": return BoxKind.Grid;
                case "table": return BoxKind.Table;
                case "table-row": return BoxKind.TableRow;
                case "table-cell": return BoxKind.TableCell;
                case "table-row-group": case "table-header-group": case "table-footer-group": return BoxKind.TableRowGroup;
                case "table-column": return BoxKind.TableColumn;
                case "table-column-group": return BoxKind.TableColumnGroup;
                case "table-caption": return BoxKind.TableCaption;
                case "contents": return BoxKind.Inline;
                default:
                    if (display.StartsWith("table-", StringComparison.Ordinal)) { diagnostics.Add($"display:{display} on <{tag}> approximated as block; this table-internal display is not implemented."); return BoxKind.Block; }
                    return BoxKind.Inline;
            }
        }
        static bool IsBlockLevel(BoxKind kind) => kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table;
        // The effective kind of an element after the blockification
        // fixup: an inline-level element with a block-level child becomes
        // a block container (its inline content then wraps in anonymous
        // blocks as usual), recursively — CSS splits such an inline box
        // around its block children; a block container stacks them to the
        // same geometry and keeps one box for the element.
        // Whether a child forces an inline parent to blockify (the
        // CSS inline-splitting rule): only a BLOCK-LEVEL child does.
        // The Flex/Grid kinds conflate the outer display types --
        // flex and grid are block-level, but inline-flex and
        // inline-grid are inline-level atomic boxes; keying the test
        // on the kind alone blockified every inline element wrapping
        // an inline-flex child (kevlar's yt-icon inside ytd-logo),
        // stacking its content as block boxes and reporting the
        // wrapper's block box where a browser keeps the inline in
        // the line and reports its own font box.
        bool ChildIsBlockLevel(BrowserDocument.Node child)
        {
            // An out-of-flow child never splits its inline parent:
            // CSS 2.1 9.2.1.1 breaks an inline box around an
            // in-flow block-level box only. An absolutely
            // positioned or floated child is removed from the
            // flow (its display blockifies, which is what made
            // the kind test below see it as block-level), so the
            // inline element keeps its inline participation --
            // Slashdot's .cmntcnt span wraps an abspos
            // display:block .slant badge and stayed 28px wide in
            // Chrome while the promotion made it a full-line
            // block container here (step 9 residue S9-3).
            if (styles.TryGetValue(child.Id, out var childStyle)
                && (childStyle.Get("position") is "absolute" or "fixed"
                    || childStyle.Get("float") is "left" or "right"))
                return false;
            // A display:contents child generates no box of its
            // own: whether it splits an inline parent is decided
            // by the children it promotes (section 277).
            if (DisplayOf(child) == "contents")
                return EffectiveChildren(child).Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none" && ChildIsBlockLevel(c));
            var ck = EffectiveKind(child);
            if (ck is BoxKind.TableCell or BoxKind.TableRow or BoxKind.TableRowGroup) return true;
            if (!IsBlockLevel(ck)) return false;
            return DisplayOf(child) is not ("inline-flex" or "inline-grid");
        }
        var effectiveKinds = new Dictionary<string, BoxKind>(StringComparer.Ordinal);
        BoxKind EffectiveKind(BrowserDocument.Node node)
        {
            if (effectiveKinds.TryGetValue(node.Id, out var cached)) return cached;
            var k = KindFor(DisplayOf(node), node.Name ?? "?");
            effectiveKinds[node.Id] = k;
            if (k == BoxKind.Inline && EffectiveChildren(node).Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none" && ChildIsBlockLevel(c)))
                k = BoxKind.Block;
            effectiveKinds[node.Id] = k;
            return k;
        }

        // ----- in-flow block-in-inline splitting (CSS 2.1 9.2.1.1) -----
        // An element needs splitting when its natural kind is inline
        // but the promotion test fires: it holds an in-flow
        // block-level descendant chain (ChildIsBlockLevel already
        // excludes out-of-flow children, per section 231, and
        // inline-flex / inline-grid atomics). Form controls never
        // split: a button's content lays out inside the control, and
        // the other controls generate no child boxes. Replaced
        // leaves have no element children to split around.
        bool NeedsSplit(BrowserDocument.Node node) =>
            node.Kind == BrowserNodeKind.Element
            && DisplayOf(node) != "none"
            && DisplayOf(node) != "contents"
            && ClassifyControlNode(node) is null
            && KindFor(DisplayOf(node), node.Name ?? "?") == BoxKind.Inline
            && EffectiveKind(node) == BoxKind.Block;
        // Whether the element's first (last) in-flow segment holds
        // inline content -- a split element participates inline at
        // an edge only when the segment at that edge exists. A
        // whitespace neighbour test uses this: the collapsible space
        // before a split span that starts with text is a real
        // in-line space, while one before a span that starts with
        // its block belongs to the block's run edge and trims.
        bool SplitStartsInline(BrowserDocument.Node node)
        {
            foreach (var child in EffectiveChildren(node))
            {
                if (child.Kind == BrowserNodeKind.Comment) continue;
                if (child.Kind == BrowserNodeKind.Text)
                {
                    if (string.IsNullOrWhiteSpace(child.Text)) continue;
                    return true;
                }
                if (child.Kind != BrowserNodeKind.Element || DisplayOf(child) == "none") continue;
                if (ChildIsBlockLevel(child)) return false;
                if (NeedsSplit(child)) return SplitStartsInline(child);
                return true;
            }
            return false;
        }
        bool SplitEndsInline(BrowserDocument.Node node)
        {
            var children = EffectiveChildren(node);
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];
                if (child.Kind == BrowserNodeKind.Comment) continue;
                if (child.Kind == BrowserNodeKind.Text)
                {
                    if (string.IsNullOrWhiteSpace(child.Text)) continue;
                    return true;
                }
                if (child.Kind != BrowserNodeKind.Element || DisplayOf(child) == "none") continue;
                if (ChildIsBlockLevel(child)) return false;
                if (NeedsSplit(child)) return SplitEndsInline(child);
                return true;
            }
            return false;
        }
        // The nature of a display:contents element's promoted
        // stream at its start (end): true when the first (last)
        // promoted content is inline-level, false when it is
        // block-level, null when the element promotes nothing at
        // all. The whitespace neighbour test and the block-sibling
        // test answer for a boxless element through these, the
        // same way split elements answer through their edge
        // segments (section 277).
        bool? PromotedStart(BrowserDocument.Node node)
        {
            foreach (var child in EffectiveChildren(node))
            {
                if (child.Kind == BrowserNodeKind.Comment) continue;
                if (child.Kind == BrowserNodeKind.Text)
                {
                    if (string.IsNullOrWhiteSpace(child.Text)) continue;
                    return true;
                }
                if (child.Kind != BrowserNodeKind.Element || DisplayOf(child) == "none") continue;
                if (DisplayOf(child) == "contents") { if (PromotedStart(child) is { } inner) return inner; continue; }
                if (ChildIsBlockLevel(child)) return false;
                if (NeedsSplit(child)) return SplitStartsInline(child);
                return true;
            }
            return null;
        }
        bool? PromotedEnd(BrowserDocument.Node node)
        {
            var children = EffectiveChildren(node);
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];
                if (child.Kind == BrowserNodeKind.Comment) continue;
                if (child.Kind == BrowserNodeKind.Text)
                {
                    if (string.IsNullOrWhiteSpace(child.Text)) continue;
                    return true;
                }
                if (child.Kind != BrowserNodeKind.Element || DisplayOf(child) == "none") continue;
                if (DisplayOf(child) == "contents") { if (PromotedEnd(child) is { } inner) return inner; continue; }
                if (ChildIsBlockLevel(child)) return false;
                if (NeedsSplit(child)) return SplitEndsInline(child);
                return true;
            }
            return null;
        }

        // The whitespace-only-text neighbour test, generalised over
        // a child list: the sibling in one direction is inline-level
        // content (skipping other whitespace-only text and
        // display:none elements), with split elements answering by
        // the segment at the edge that faces the text node.
        bool InlineSideOf(IReadOnlyList<BrowserDocument.Node> siblings, int index, int step)
        {
            for (int k = index + step; k >= 0 && k < siblings.Count; k += step)
            {
                var sib = siblings[k];
                if (sib.Kind == BrowserNodeKind.Text)
                {
                    if (string.IsNullOrWhiteSpace(sib.Text)) continue;
                    return true;
                }
                if (sib.Kind != BrowserNodeKind.Element || DisplayOf(sib) == "none") continue;
                if (DisplayOf(sib) == "contents") return (step > 0 ? PromotedStart(sib) : PromotedEnd(sib)) == true;
                if (NeedsSplit(sib)) return step > 0 ? SplitStartsInline(sib) : SplitEndsInline(sib);
                return EffectiveKind(sib) is BoxKind.Inline or BoxKind.InlineBlock;
            }
            return false;
        }

        // The element's resolved font for the control provider: font-size
        // resolves like layout's (em and % against the parent, rem
        // against 16; vw/vh resolve against 0 — box generation has no
        // viewport, and control metrics tolerate the approximation),
        // the face comes from the element's computed style directly
        // (font properties are inherited by the cascade).
        double ResolveFontSize(BrowserDocument.Node node, double parent)
        {
            if (!styles.TryGetValue(node.Id, out var style) || style.Get("font-size") is not { } raw) return parent;
            try { return CssCalc.Parse(raw).ResolveLength(new(parent, 16, parent, 0, 0, OnGrid: false)) ?? parent; }
            catch (FormatException) { return parent; }
        }
        // The control's used line height in pixels, or null when its
        // computed line-height is normal (or absent): a number and a
        // percentage resolve against the control's own font size, a
        // length resolves with em against the font size and rem
        // against 16 -- the StrutFrom computation in DocumentLayout,
        // in box generation's viewport-free context.
        double? ResolveLineHeightPx(BrowserDocument.Node node, double fontSize)
        {
            if (!styles.TryGetValue(node.Id, out var style) || style.Get("line-height") is not { } raw) return null;
            var v = raw.Trim();
            if (v.Length == 0 || v == "normal") return null;
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var factor)) return Math.Max(0, factor * fontSize);
            try
            {
                var c = CssCalc.Parse(v);
                if (c.IsNumber) return Math.Max(0, c.Number * fontSize);
                return c.ResolveLength(new(fontSize, 16, fontSize, 0, 0)) is { } px ? Math.Max(0, px) : null;
            }
            catch (FormatException) { return null; }
        }
        FontFace FaceOf(BrowserDocument.Node node)
        {
            if (!styles.TryGetValue(node.Id, out var style)) return FontFace.Default;
            int weight = style.Get("font-weight") switch
            {
                "normal" => 400, "bold" => 700,
                { } w when int.TryParse(w, out var n) => Math.Clamp(n, 1, 1000),
                _ => 400,
            };
            bool italic = style.Get("font-style") is "italic" or "oblique";
            var letter = FontFace.ParseSpacing(style.Get("letter-spacing"), 16) ?? (0.0, 0.0);
            var word = FontFace.ParseSpacing(style.Get("word-spacing"), 16) ?? (0.0, 0.0);
            return new FontFace(style.Get("font-family"), weight, italic, letter.Item1, letter.Item2, word.Item1, word.Item2);
        }
        ControlKind? ClassifyControl(BrowserDocument.Node source) =>
            controls is null ? null : ClassifyControlNode(source);

        // ----- SVG subtree boxes -----
        // The children of an <svg> are not CSS boxes: an element's
        // box is its geometry bounds, evaluated by the host's
        // geometry provider (the paint layer owns path data and
        // shapes; the engine never parses them). Containers (g, a,
        // switch, nested svg, unknown elements with element
        // children) carry no bounds of their own -- layout unions
        // their children's placed boxes, which is the box a
        // browser reports for them. The transform attribute and
        // the viewBox data ride on the box; composing them is
        // layout's work, since the viewBox mapping needs the root
        // svg's used size. Elements the provider does not evaluate
        // and non-rendered subtrees (defs and the other
        // never-rendered SVG containers, display:none) make no box.
        static List<double> ParseSvgNumbers(string source)
        {
            var numbers = new List<double>();
            var i = 0;
            while (i < source.Length)
            {
                var c = source[i];
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                var start = i;
                if (c == '+' || c == '-') i++;
                var seenDot = false;
                while (i < source.Length)
                {
                    var d = source[i];
                    if (char.IsDigit(d)) { i++; continue; }
                    if (d == '.' && !seenDot) { seenDot = true; i++; continue; }
                    if ((d == 'e' || d == 'E') && i > start) { i++; if (i < source.Length && (source[i] == '+' || source[i] == '-')) i++; continue; }
                    break;
                }
                if (i == start) { i++; continue; }
                if (double.TryParse(source.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    numbers.Add(value);
            }
            return numbers;
        }

        SvgViewportSpec SvgViewportOf(BrowserDocument.Node node)
        {
            double? vbX = null, vbY = null, vbW = null, vbH = null;
            if (node.GetAttribute("viewBox") is { } vb)
            {
                var nums = ParseSvgNumbers(vb);
                if (nums.Count == 4) { vbX = nums[0]; vbY = nums[1]; vbW = nums[2]; vbH = nums[3]; }
            }
            string? align = null; bool meet = true;
            if (node.GetAttribute("preserveAspectRatio") is { } par)
            {
                var parts = par.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                int i = parts.Length > 0 && parts[0] == "defer" ? 1 : 0;
                if (parts.Length > i) align = parts[i];
                if (parts.Length > i + 1) meet = parts[i + 1] != "slice";
            }
            double Coord(string attribute) => node.GetAttribute(attribute) is { } raw
                && double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            double? Size(string attribute) => node.GetAttribute(attribute) is { } raw
                && double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
            return new(vbX, vbY, vbW, vbH, align, meet, Coord("x"), Coord("y"), Size("width"), Size("height"));
        }

        // The transform attribute as an affine matrix: the list
        // composes outermost-first (translate(5,6) scale(2) scales
        // in the translated space), each function post-multiplied
        // onto the accumulated matrix. A malformed list leaves the
        // element untransformed, with a diagnostic -- the same
        // recovery the painter's parser makes.
        AffineTransform? ParseSvgTransform(BrowserDocument.Node node)
        {
            var raw = node.GetAttribute("transform");
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                var result = AffineTransform.Identity;
                var i = 0;
                while (i < raw.Length)
                {
                    while (i < raw.Length && (char.IsWhiteSpace(raw[i]) || raw[i] == ',')) i++;
                    if (i >= raw.Length) break;
                    var start = i;
                    while (i < raw.Length && char.IsLetter(raw[i])) i++;
                    var fn = raw[start..i];
                    while (i < raw.Length && char.IsWhiteSpace(raw[i])) i++;
                    if (i >= raw.Length || raw[i] != '(') throw new FormatException("expected (");
                    var close = raw.IndexOf(')', i);
                    if (close < 0) throw new FormatException("expected )");
                    var args = ParseSvgNumbers(raw[(i + 1)..close]);
                    i = close + 1;
                    var radians = (args.Count > 0 ? args[0] : 0) * Math.PI / 180;
                    var step = fn switch
                    {
                        "matrix" when args.Count == 6 => new AffineTransform(args[0], args[1], args[2], args[3], args[4], args[5]),
                        "translate" when args.Count is 1 or 2 => new AffineTransform(1, 0, 0, 1, args[0], args.Count > 1 ? args[1] : 0),
                        "scale" when args.Count is 1 or 2 => new AffineTransform(args[0], 0, 0, args.Count > 1 ? args[1] : args[0], 0, 0),
                        "rotate" when args.Count == 1 => new AffineTransform(Math.Cos(radians), Math.Sin(radians), -Math.Sin(radians), Math.Cos(radians), 0, 0),
                        "rotate" when args.Count == 3 => new AffineTransform(1, 0, 0, 1, args[1], args[2])
                            * new AffineTransform(Math.Cos(radians), Math.Sin(radians), -Math.Sin(radians), Math.Cos(radians), 0, 0)
                            * new AffineTransform(1, 0, 0, 1, -args[1], -args[2]),
                        "skewX" when args.Count == 1 => new AffineTransform(1, 0, Math.Tan(radians), 1, 0, 0),
                        "skewY" when args.Count == 1 => new AffineTransform(1, Math.Tan(radians), 0, 1, 0, 0),
                        _ => throw new FormatException($"unsupported transform function {fn}"),
                    };
                    result = result * step;
                }
                return result;
            }
            catch (FormatException)
            {
                diagnostics.Add($"transform on <{node.Name}> could not be parsed; the element is laid out untransformed.");
                return null;
            }
        }

        TreeDocument<BoxData>.Node? BuildSvgElement(BrowserDocument.Node node)
        {
            var name = node.Name?.ToLowerInvariant() ?? "";
            // Never-rendered SVG containers and their subtrees make
            // no boxes (a browser reports no geometry for them; a
            // <use> still resolves its target through the provider).
            if (name is "defs" or "title" or "desc" or "metadata" or "style" or "script"
                or "clippath" or "mask" or "pattern" or "marker" or "symbol" or "filter") return null;
            if (DisplayOf(node) == "none") return null;
            bool container = name is "g" or "a" or "switch" or "svg"
                || node.Children.Any(c => c.Kind == BrowserNodeKind.Element);
            var childBoxes = new List<TreeDocument<BoxData>.Node>();
            if (container)
            {
                foreach (var child in node.Children)
                {
                    if (child.Kind != BrowserNodeKind.Element) continue;
                    if (BuildSvgElement(child) is { } childBox) childBoxes.Add(childBox);
                }
            }
            Rect? bounds = null;
            if (childBoxes.Count == 0)
            {
                // A leaf (or a container whose subtree evaluated to
                // nothing): the provider's own bounds decide. A
                // container WITH child boxes takes the union in
                // layout instead -- the provider's union would
                // duplicate it.
                bounds = svgGeometry!.GetLocalBounds(document, node, styles);
                if (bounds is null) return null;
            }
            var svgBox = tree.Add(NewId(), new(node.Id, BoxKind.Inline,
                SvgBounds: bounds,
                SvgTransform: ParseSvgTransform(node),
                SvgViewport: name == "svg" ? SvgViewportOf(node) : null));
            all.Add(svgBox);
            foreach (var childBox in childBoxes) tree.Move(childBox, svgBox);
            return svgBox;
        }

        // text-transform (CSS Text 3): the case mapping applies where
        // text boxes materialise, so measurement, line breaking and
        // paint all consume the transformed text while the DOM keeps
        // the author's characters. The computed value is inherited
        // (the cascade carries it), so the nearest ancestor element
        // that carries one decides; the walk also covers styles maps
        // built before the property joined the inherited set.
        string? EffectiveTextTransform(BrowserDocument.Node? node)
        {
            for (var n = node; n is not null; n = n.Parent)
            {
                if (n.Kind != BrowserNodeKind.Element) continue;
                if (styles.TryGetValue(n.Id, out var st) && st.Get("text-transform") is { } v) return v == "none" ? null : v;
            }
            return null;
        }

        static string ApplyTextTransform(string text, string? transform) => transform switch
        {
            "uppercase" => text.ToUpperInvariant(),
            "lowercase" => text.ToLowerInvariant(),
            "capitalize" => CapitalizeWords(text),
            _ => text,
        };

        // capitalize: the first letter of each word is titlecased,
        // the rest of the word is left as authored (CSS Text 3 lets
        // the UA define word boundaries; letters/digits runs are the
        // working definition here).
        static string CapitalizeWords(string text)
        {
            var chars = text.ToCharArray();
            bool wordStart = true;
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (char.IsLetter(c))
                {
                    if (wordStart) chars[i] = char.ToUpperInvariant(c);
                    wordStart = false;
                }
                else if (char.IsDigit(c)) wordStart = false;
                else wordStart = true;
            }
            return new string(chars);
        }

        // A ::before/::after generated box: created when the pseudo's
        // computed style carries a content value other than none /
        // normal and its display is not none. The box (and its text)
        // carry the pseudo's style key (origin id + "::before") as
        // their source id, so layout resolves the pseudo's style and
        // fragments attribute to the pseudo of the origin element.
        void BuildPseudo(BrowserDocument.Node origin, TreeDocument<BoxData>.Node parentBox, string pseudo)
        {
            if (pseudoStyles is null) return;
            // Generated content belongs to the origin's subtree:
            // a content-visibility:hidden origin produces none.
            if (SubtreeHidden(origin)) return;
            var key = origin.Id + "::" + pseudo;
            if (!pseudoStyles.TryGetValue(key, out var pStyle)) return;
            var content = pStyle.Get("content");
            if (content is null) return;
            var pDisplay = pStyle.Get("display") ?? "inline";
            if (pDisplay == "none" || pStyle.Get("content-visibility") == "hidden") return;
            var text = CssContent.ResolveText(content, name => origin.GetAttribute(name), out var unsupported);
            if (text is null) return;
            if (unsupported)
            {
                diagnostics.Add($"content on <{origin.Name}>::{pseudo} uses components that are not generated yet (counters, quotes, url images); its text parts were kept.");
                scopedDiagnosticSources.Add(origin.Id);
            }
            text = ApplyTextTransform(text, pStyle.Get("text-transform") ?? EffectiveTextTransform(origin));
            if (pDisplay == "contents")
            {
                // A contents pseudo generates no box of its own:
                // its text joins the parent's stream directly
                // (section 277).
                if (text.Length > 0)
                {
                    var contentsText = tree.Add(NewId(), new(key, BoxKind.Inline, false, text));
                    all.Add(contentsText);
                    tree.Move(contentsText, parentBox);
                }
                return;
            }
            var pBox = tree.Add(NewId(), new(key, KindFor(pDisplay, pseudo)));
            all.Add(pBox);
            tree.Move(pBox, parentBox);
            if (text.Length > 0)
            {
                var textBox = tree.Add(NewId(), new(key, BoxKind.Inline, false, text));
                all.Add(textBox);
                tree.Move(textBox, pBox);
            }
        }

        TreeDocument<BoxData>.Node? Build(BrowserDocument.Node source, BoxKind? parentKind = null, string? inheritedDir = null, double inheritedFontSize = 16, bool straddledLegend = false, IReadOnlyList<string>? splitAncestors = null)
        {
            if (source.Kind == BrowserNodeKind.Comment) return null;
            if (source.Kind == BrowserNodeKind.Text)
            {
                var textBox = tree.Add(NewId(), new(source.Id, BoxKind.Inline, false, ApplyTextTransform(source.Text, EffectiveTextTransform(source.Parent))));
                all.Add(textBox); return textBox;
            }
            if (source.Kind != BrowserNodeKind.Element) return null;
            // The dir attribute, resolved through ancestors here (layout
            // never sees the DOM): "rtl"/"ltr" set the direction, anything
            // else (including "auto") inherits.
            var dirAttr = source.GetAttribute("dir");
            var dir = dirAttr is not null && (dirAttr.Equals("rtl", StringComparison.OrdinalIgnoreCase) || dirAttr.Equals("ltr", StringComparison.OrdinalIgnoreCase)) ? dirAttr.ToLowerInvariant() : inheritedDir;
            var display = DisplayOf(source);
            if (display == "none") return null;
            var kind = EffectiveKind(source);
            // Flex and grid items are blockified: an inline-level child of a flex or
            // grid container becomes a block-level item box. Table-internal
            // items blockify the same way (CSS Flexbox section 4: the
            // table-internal display values compute to block on flex and
            // grid items) -- a table-cell child of a flex container is a
            // plain block item in a browser, not a cell (section 277).
            if (parentKind is BoxKind.Flex or BoxKind.Grid && kind is BoxKind.Inline or BoxKind.InlineBlock
                or BoxKind.TableCell or BoxKind.TableRow or BoxKind.TableRowGroup or BoxKind.TableColumn or BoxKind.TableColumnGroup or BoxKind.TableCaption) kind = BoxKind.Block;
            int columnSpan = 1, rowSpan = 1;
            if (kind == BoxKind.TableCell)
            {
                if (source.GetAttribute("colspan") is { } cs && int.TryParse(cs, out var csv) && csv >= 1) columnSpan = csv;
                if (source.GetAttribute("rowspan") is { } rs && int.TryParse(rs, out var rsv) && rsv >= 1) rowSpan = rsv;
            }
            // A column's span attribute is the number of grid columns it
            // covers; it rides the same field cells use for colspan.
            if (kind == BoxKind.TableColumn && source.GetAttribute("span") is { } spn && int.TryParse(spn, out var spv) && spv >= 1) columnSpan = spv;
            double? replacedWidth = null, replacedHeight = null;
            bool replacedRatioOnly = false;
            bool isSvg = string.Equals(source.Name, "svg", StringComparison.OrdinalIgnoreCase);
            // Canvas and iframe are replaced leaves like svg: their
            // content (a bitmap, a nested document) is painted by
            // the host, never walked as layout boxes, and they size
            // from their width/height attributes with the 300x150
            // default object size.
            bool isCanvas = string.Equals(source.Name, "canvas", StringComparison.OrdinalIgnoreCase);
            bool isIframe = string.Equals(source.Name, "iframe", StringComparison.OrdinalIgnoreCase);
            bool replacedLeaf = isSvg || isCanvas || isIframe;
            if (isCanvas || isIframe)
            {
                if (display == "inline") kind = BoxKind.InlineBlock;
                if (source.GetAttribute("width") is { } ew && double.TryParse(ew, out var ewv) && ewv > 0) replacedWidth = ewv;
                if (source.GetAttribute("height") is { } eh && double.TryParse(eh, out var ehv) && ehv > 0) replacedHeight = ehv;
                replacedWidth ??= 300; replacedHeight ??= 150;
            }
            bool svgViewportWidth = false;
            if (isSvg)
            {
                // An inline <svg> is a replaced element sized by its width and
                // height attributes (300x150 default object size when neither
                // is given). Its subtree is vector content: it generates
                // geometry boxes through the host's geometry provider when
                // one is supplied (see BuildSvgElement), never CSS boxes;
                // painting it remains the SVG slice's work.
                if (display == "inline") kind = BoxKind.InlineBlock;
                if (source.GetAttribute("width") is { } sw && double.TryParse(sw, out var swv) && swv > 0) replacedWidth = swv;
                if (source.GetAttribute("height") is { } sh && double.TryParse(sh, out var shv) && shv > 0) replacedHeight = shv;
                // A viewBox supplies an aspect ratio. With no dimension
                // attributes, retain its dimensions for that ratio and let
                // layout resolve the viewport width from the containing block.
                // One dimension attribute fixes the other by the ratio.
                double? vbW = null, vbH = null;
                if (source.GetAttribute("viewBox") is { } vb)
                {
                    var parts = vb.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 4
                        && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var pvw) && pvw > 0
                        && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var pvh) && pvh > 0)
                    { vbW = pvw; vbH = pvh; }
                }
                if (vbW is { } bw && vbH is { } bh)
                {
                    if (replacedWidth is null && replacedHeight is null) { replacedWidth = bw; replacedHeight = bh; svgViewportWidth = true; }
                    else if (replacedWidth is { } rwOnly && replacedHeight is null) replacedHeight = rwOnly * bh / bw;
                    else if (replacedHeight is { } rhOnly && replacedWidth is null) replacedWidth = rhOnly * bw / bh;
                }
                replacedWidth ??= 300; replacedHeight ??= 150;
            }
            if (string.Equals(source.Name, "img", StringComparison.OrdinalIgnoreCase))
            {
                // A replaced element: default inline-level unless display says
                // otherwise; intrinsic size from the host provider, falling back
                // to the width/height attributes (the HTML dimension hints).
                if (display == "inline") kind = BoxKind.InlineBlock;
                if (images?.GetIntrinsicSize(source.Id) is { } intrinsic) { replacedWidth = intrinsic.Width; replacedHeight = intrinsic.Height; replacedRatioOnly = images!.IsRatioOnly(source.Id); }
                else
                {
                    if (source.GetAttribute("width") is { } aw && double.TryParse(aw, out var awv) && awv > 0) replacedWidth = awv;
                    if (source.GetAttribute("height") is { } ah && double.TryParse(ah, out var ahv) && ahv > 0) replacedHeight = ahv;
                }
            }
            // Form controls: classified by tag + type, sized by the host
            // through the control contract, laid out as replaced boxes.
            // Their content makes no child boxes -- except a button's:
            // in a browser a <button>'s children are real flow content
            // (they generate boxes, are hit-tested, wrap, and size the
            // button), so the child walk below runs for buttons, layout
            // sizes a button with child boxes by that content, and the
            // host paints the button's chrome only, not its label. The
            // host metrics remain the size of the CHILDLESS button.
            var control = ClassifyControl(source);
            double? controlBaseline = null;
            bool controlMetricsBorderBox = false;
            if (control is { } controlKind)
            {
                if (display == "inline") kind = BoxKind.InlineBlock;
                var controlFontSize = ResolveFontSize(source, inheritedFontSize);
                if (controls!.GetControlMetrics(source.Id, controlKind, controlFontSize, FaceOf(source), ResolveLineHeightPx(source, controlFontSize)) is { } metrics)
                { replacedWidth = metrics.Width; replacedHeight = metrics.Height; controlBaseline = metrics.Baseline; controlMetricsBorderBox = metrics.BorderBox; }
            }
            // The replaced-leaf branches above re-assign InlineBlock
            // for display:inline AFTER the flex/grid blockification
            // at the top of this method has already run -- so a
            // display:inline image inside a flex container kept an
            // inline-level kind, joined the container's inline run
            // as a run member instead of becoming an item, and
            // stacked with the run's text (the OpenStreetMap title:
            // an img + text in an inline-flex anchor at 63 tall
            // against Chrome's 35; section 209). Blockify the
            // replaced leaves again here, just before the box is
            // added. Form controls are NOT re-blockified: their
            // run-entry path in flex layout is established
            // (section 188).
            if (parentKind is BoxKind.Flex or BoxKind.Grid && kind == BoxKind.InlineBlock
                && (replacedLeaf || string.Equals(source.Name, "img", StringComparison.OrdinalIgnoreCase)))
                kind = BoxKind.Block;
            var box = tree.Add(NewId(), new(source.Id, kind, ColumnSpan: columnSpan, RowSpan: rowSpan, ReplacedWidth: replacedWidth, ReplacedHeight: replacedHeight, Direction: dir, ForcedBreak: string.Equals(source.Name, "br", StringComparison.OrdinalIgnoreCase), Control: control, ControlBaseline: controlBaseline, StraddledLegend: straddledLegend, SvgViewportWidth: svgViewportWidth, SvgViewport: isSvg ? SvgViewportOf(source) : null, ReplacedRatioOnly: replacedRatioOnly, SplitAncestors: splitAncestors, ControlMetricsBorderBox: controlMetricsBorderBox));
            all.Add(box);
            var children = ExpandSlots(EffectiveChildren(source));
            bool hasBlockSibling = children.Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none"
                && (IsBlockLevel(EffectiveKind(c)) || (DisplayOf(c) == "contents" && ChildIsBlockLevel(c))));
            // Whether the sibling in one direction from a child is
            // inline-level content (skipping other whitespace-only
            // text and display:none elements): a whitespace-only text
            // node flanked by inline content on BOTH sides is the
            // collapsible space inside an inline run and must keep
            // its box even in a mixed container; any other
            // whitespace-only node in a mixed container generates
            // none (it would sit at a run edge or between blocks,
            // where CSS trims it).
            bool InlineSide(int index, int step) => InlineSideOf(children, index, step);
            if (isSvg && svgGeometry is not null)
            {
                // The svg subtree generates geometry boxes (see
                // BuildSvgElement), not CSS boxes; without a
                // geometry provider the subtree stays a leaf, as
                // before -- the engine does not evaluate SVG
                // geometry itself.
                foreach (var child in EffectiveChildren(source))
                {
                    if (child.Kind != BrowserNodeKind.Element) continue;
                    if (BuildSvgElement(child) is { } svgChildBox) tree.Move(svgChildBox, box);
                }
            }
            else if (!replacedLeaf && (control is null || control == ControlKind.Button))
            {
                BuildPseudo(source, box, "before");
                // A fieldset's first legend element child straddles its
                // top border (Chrome takes it out of its flow position
                // wherever it sits among the children); layout seats it
                // from this flag. Only a legend that actually generates
                // a box claims the seat.
                bool isFieldset = string.Equals(source.Name, "fieldset", StringComparison.OrdinalIgnoreCase);
                bool legendClaimed = false;
                // A closed <details> renders only its first summary
                // element child; everything else generates no box
                // until the open attribute appears (box generation
                // re-runs per layout, so toggling the attribute is
                // enough — no state lives here).
                bool detailsClosed = string.Equals(source.Name, "details", StringComparison.OrdinalIgnoreCase)
                    && source.GetAttribute("open") is null;
                bool summaryKept = false;
                for (int ci = 0; ci < children.Count; ci++)
                {
                    var child = children[ci];
                    if (detailsClosed)
                    {
                        bool isFirstSummary = !summaryKept && child.Kind == BrowserNodeKind.Element
                            && string.Equals(child.Name, "summary", StringComparison.OrdinalIgnoreCase);
                        if (!isFirstSummary) continue;
                        summaryKept = true;
                    }
                    // Whitespace-only text inside a table, row group or
                    // row generates no box at all (CSS 2.1 §17.2.1) —
                    // the general mixed-container rule below would keep
                    // it, since a row group is not a "block-level
                    // sibling", and table layout then had to drop it.
                    if (child.Kind == BrowserNodeKind.Text && kind is BoxKind.Table or BoxKind.TableRowGroup or BoxKind.TableRow
                        && string.IsNullOrWhiteSpace(child.Text)) continue;
                    if (child.Kind == BrowserNodeKind.Text && hasBlockSibling && string.IsNullOrWhiteSpace(child.Text)
                        && !(InlineSide(ci, -1) && InlineSide(ci, +1))) continue;
                    bool straddle = isFieldset && !legendClaimed
                        && child.Kind == BrowserNodeKind.Element
                        && string.Equals(child.Name, "legend", StringComparison.OrdinalIgnoreCase)
                        && DisplayOf(child) != "none";
                    // display:contents promotion (CSS Display 3,
                    // section 277): the element generates no box --
                    // its children and its ::before/::after splice
                    // into this container's child list in order,
                    // built with this container's kind as their
                    // parent kind, so the container's own fixups
                    // (flex/grid item blockification, the table
                    // fixup, inline-run wrapping) consume them
                    // exactly as if they were direct children.
                    if (!straddle && child.Kind == BrowserNodeKind.Element && DisplayOf(child) == "contents")
                    {
                        BuildPromoted(child, box, kind, dir, ResolveFontSize(source, inheritedFontSize));
                        continue;
                    }
                    // In-flow block-in-inline splitting (CSS 2.1
                    // 9.2.1.1): in a block-container context, an
                    // inline element holding an in-flow block-level
                    // child is not built as one box -- its segment
                    // pieces and its hoisted block children splice
                    // into this container's child list in order.
                    // Flex and grid containers are excluded: their
                    // inline child is an item, blockified, and the
                    // split then happens inside the item's own block
                    // flow. An inline parent is excluded too (and
                    // unreachable: a split child would make the
                    // parent itself a split candidate).
                    if (!straddle && child.Kind == BrowserNodeKind.Element && NeedsSplit(child)
                        && kind is BoxKind.Block or BoxKind.InlineBlock or BoxKind.TableCell or BoxKind.TableCaption
                            or BoxKind.Table or BoxKind.TableRowGroup or BoxKind.TableRow)
                    {
                        foreach (var seqBox in BuildSplitSequence(child, kind, [], dir, ResolveFontSize(source, inheritedFontSize)))
                            tree.Move(seqBox, box);
                        continue;
                    }
                    var childBox = Build(child, kind, dir, ResolveFontSize(source, inheritedFontSize), straddle);
                    if (childBox is not null)
                    {
                        tree.Move(childBox, box);
                        if (straddle) legendClaimed = true;
                    }
                }
                BuildPseudo(source, box, "after");
            }
            if (kind is BoxKind.Block or BoxKind.InlineBlock or BoxKind.TableCell or BoxKind.TableCaption) WrapNestedTableInternals(box);
            if (kind is BoxKind.Block or BoxKind.InlineBlock) WrapInlineRuns(box);
            if (kind is BoxKind.Table) FixupTableChildren(box, [BoxKind.TableRowGroup, BoxKind.TableRow, BoxKind.TableColumnGroup, BoxKind.TableColumn, BoxKind.TableCaption]);
            else if (kind is BoxKind.TableRowGroup) FixupTableChildren(box, [BoxKind.TableRow]);
            else if (kind is BoxKind.TableRow) WrapMisplacedInRow(box);
            return box;
        }

        // The stream of boxes a child list generates in a split
        // context, in document order: a segment (a list of
        // inline-level boxes) or a hoisted block box. ownerId is
        // the element whose id the hoisted blocks carry in their
        // split-ancestor chain -- a display:contents child
        // promotes its own children into the stream WITHOUT
        // joining the chain (it has no box for a reported union
        // to fold into, section 277).
        List<object> BuildStream(IReadOnlyList<BrowserDocument.Node> children, BoxKind containerKind, IReadOnlyList<string> ancestors, string ownerId, string? dir, double fontSize)
        {
            children = ExpandSlots(children);
            var stream = new List<object>();
            var segment = new List<TreeDocument<BoxData>.Node>();
            void FlushSegment()
            {
                if (segment.Count == 0) return;
                stream.Add(new List<TreeDocument<BoxData>.Node>(segment));
                segment.Clear();
            }
            void AddStream(List<object> nested)
            {
                foreach (var item in nested)
                {
                    if (item is List<TreeDocument<BoxData>.Node> seg) segment.AddRange(seg);
                    else { FlushSegment(); stream.Add(item); }
                }
            }
            for (int ci = 0; ci < children.Count; ci++)
            {
                var child = children[ci];
                if (child.Kind == BrowserNodeKind.Comment) continue;
                if (child.Kind == BrowserNodeKind.Text)
                {
                    // The mixed-container whitespace rule, over this
                    // list itself (its owner has block-level
                    // children by construction).
                    if (string.IsNullOrWhiteSpace(child.Text)
                        && !(InlineSideOf(children, ci, -1) && InlineSideOf(children, ci, +1))) continue;
                    if (Build(child, BoxKind.Inline, dir, fontSize) is { } textBox) segment.Add(textBox);
                    continue;
                }
                if (child.Kind != BrowserNodeKind.Element || DisplayOf(child) == "none") continue;
                if (DisplayOf(child) == "contents")
                {
                    var childDirAttr = child.GetAttribute("dir");
                    var childDir = childDirAttr is not null && (childDirAttr.Equals("rtl", StringComparison.OrdinalIgnoreCase) || childDirAttr.Equals("ltr", StringComparison.OrdinalIgnoreCase)) ? childDirAttr.ToLowerInvariant() : dir;
                    AddStream(BuildStream(EffectiveChildren(child), containerKind, ancestors, ownerId, childDir, ResolveFontSize(child, fontSize)));
                    continue;
                }
                if (NeedsSplit(child))
                {
                    // A nested split element splices its own stream:
                    // its pieces join the current segment, its blocks
                    // break it.
                    foreach (var seqBox in BuildSplitSequence(child, containerKind, [.. ancestors, ownerId], dir, fontSize))
                    {
                        if (seqBox.Value.Kind == BoxKind.Inline) segment.Add(seqBox);
                        else { FlushSegment(); stream.Add(seqBox); }
                    }
                    continue;
                }
                if (ChildIsBlockLevel(child))
                {
                    FlushSegment();
                    if (Build(child, containerKind, dir, fontSize, false, [.. ancestors, ownerId]) is { } blockBox) stream.Add(blockBox);
                    continue;
                }
                if (Build(child, BoxKind.Inline, dir, fontSize) is { } inlineBox) segment.Add(inlineBox);
            }
            FlushSegment();
            return stream;
        }

        // The promoted children of a display:contents element,
        // spliced into its parent's box (parentBox) in order: the
        // element's ::before, its children (nested contents
        // elements promote recursively; a split child splices its
        // split sequence), and its ::after. The children build
        // with the parent container's kind as their parent kind.
        // The whitespace rules run over the contents element's own
        // child list -- the sibling context its text sits in --
        // while the table-context whitespace drop keys on the
        // container kind, the parent the text is promoted into
        // (section 277).
        void BuildPromoted(BrowserDocument.Node source, TreeDocument<BoxData>.Node parentBox, BoxKind containerKind, string? inheritedDir, double inheritedFontSize)
        {
            var dirAttr = source.GetAttribute("dir");
            var dir = dirAttr is not null && (dirAttr.Equals("rtl", StringComparison.OrdinalIgnoreCase) || dirAttr.Equals("ltr", StringComparison.OrdinalIgnoreCase)) ? dirAttr.ToLowerInvariant() : inheritedDir;
            double childFontSize = ResolveFontSize(source, inheritedFontSize);
            var children = ExpandSlots(EffectiveChildren(source));
            bool hasBlock = children.Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none"
                && (IsBlockLevel(EffectiveKind(c)) || (DisplayOf(c) == "contents" && ChildIsBlockLevel(c))));
            BuildPseudo(source, parentBox, "before");
            for (int ci = 0; ci < children.Count; ci++)
            {
                var child = children[ci];
                if (child.Kind == BrowserNodeKind.Text && containerKind is BoxKind.Table or BoxKind.TableRowGroup or BoxKind.TableRow
                    && string.IsNullOrWhiteSpace(child.Text)) continue;
                if (child.Kind == BrowserNodeKind.Text && hasBlock && string.IsNullOrWhiteSpace(child.Text)
                    && !(InlineSideOf(children, ci, -1) && InlineSideOf(children, ci, +1))) continue;
                if (child.Kind == BrowserNodeKind.Element && DisplayOf(child) == "contents")
                {
                    BuildPromoted(child, parentBox, containerKind, dir, childFontSize);
                    continue;
                }
                if (child.Kind == BrowserNodeKind.Element && NeedsSplit(child)
                    && containerKind is BoxKind.Block or BoxKind.InlineBlock or BoxKind.TableCell or BoxKind.TableCaption
                        or BoxKind.Table or BoxKind.TableRowGroup or BoxKind.TableRow)
                {
                    foreach (var seqBox in BuildSplitSequence(child, containerKind, [], dir, childFontSize))
                        tree.Move(seqBox, parentBox);
                    continue;
                }
                var childBox = Build(child, containerKind, dir, childFontSize);
                if (childBox is not null) tree.Move(childBox, parentBox);
            }
            BuildPseudo(source, parentBox, "after");
        }

        // The box sequence for a split inline element (CSS 2.1
        // 9.2.1.1): one inline piece box per in-flow segment, in
        // document order, with the in-flow block-level children
        // hoisted between the pieces as siblings in the eventual
        // parent container. Each hoisted block is built with the
        // split ancestors' source ids (outermost first, this
        // element last) so its layout fragment can carry them: the
        // geometry consumers fold the block's rect into every split
        // ancestor's reported union, as a browser's
        // getBoundingClientRect does for the broken inline.
        // Out-of-flow and floated children stay inside the segments
        // (section 231). Empty segments generate no piece (empty-part
        // elision); ::before rides the first piece and ::after the
        // last, or form pieces of their own when the element has no
        // in-flow segment at all. A piece that is not the element's
        // first carries SplitContinuation and one that is not its
        // last carries SplitContinued, so layout applies the
        // element's horizontal edges (margin, border, padding) only
        // at its true start and end -- the box-decoration-break:
        // slice model.
        List<TreeDocument<BoxData>.Node> BuildSplitSequence(BrowserDocument.Node source, BoxKind containerKind, IReadOnlyList<string> ancestors, string? inheritedDir, double inheritedFontSize)
        {
            var dirAttr = source.GetAttribute("dir");
            var dir = dirAttr is not null && (dirAttr.Equals("rtl", StringComparison.OrdinalIgnoreCase) || dirAttr.Equals("ltr", StringComparison.OrdinalIgnoreCase)) ? dirAttr.ToLowerInvariant() : inheritedDir;
            double ownFontSize = ResolveFontSize(source, inheritedFontSize);
            var stream = BuildStream(EffectiveChildren(source), containerKind, ancestors, source.Id, dir, ownFontSize);
            bool PseudoHasContent(string pseudo)
            {
                if (pseudoStyles is null) return false;
                var key = source.Id + "::" + pseudo;
                if (!pseudoStyles.TryGetValue(key, out var pStyle)) return false;
                var content = pStyle.Get("content");
                if (content is null) return false;
                if ((pStyle.Get("display") ?? "inline") == "none") return false;
                return CssContent.ResolveText(content, name => source.GetAttribute(name), out _) is not null;
            }
            int segmentCount = stream.Count(item => item is List<TreeDocument<BoxData>.Node>);
            var result = new List<TreeDocument<BoxData>.Node>();
            TreeDocument<BoxData>.Node NewPiece(bool continuation, bool continued)
            {
                var piece = tree.Add(NewId(), new(source.Id, BoxKind.Inline, Direction: dir, SplitContinuation: continuation, SplitContinued: continued));
                all.Add(piece);
                return piece;
            }
            if (segmentCount == 0)
            {
                // No in-flow segment: generated content still needs
                // its pieces -- ::before ahead of the first block,
                // ::after behind the last -- when it exists.
                bool beforeHas = PseudoHasContent("before"), afterHas = PseudoHasContent("after");
                TreeDocument<BoxData>.Node? beforePiece = null, afterPiece = null;
                if (beforeHas) { beforePiece = NewPiece(false, afterHas); BuildPseudo(source, beforePiece, "before"); }
                if (afterHas) { afterPiece = NewPiece(beforeHas, false); BuildPseudo(source, afterPiece, "after"); }
                bool beforePlaced = false;
                foreach (var item in stream)
                {
                    if (!beforePlaced && beforePiece is not null) { result.Add(beforePiece); beforePlaced = true; }
                    result.Add((TreeDocument<BoxData>.Node)item);
                }
                if (!beforePlaced && beforePiece is not null) result.Add(beforePiece);
                if (afterPiece is not null) result.Add(afterPiece);
                return result;
            }
            int pieceIndex = 0;
            foreach (var item in stream)
            {
                if (item is List<TreeDocument<BoxData>.Node> seg)
                {
                    var piece = NewPiece(pieceIndex > 0, pieceIndex < segmentCount - 1);
                    if (pieceIndex == 0) BuildPseudo(source, piece, "before");
                    foreach (var segBox in seg) tree.Move(segBox, piece);
                    if (pieceIndex == segmentCount - 1) BuildPseudo(source, piece, "after");
                    result.Add(piece);
                    pieceIndex++;
                }
                else result.Add((TreeDocument<BoxData>.Node)item);
            }
            return result;
        }

        // Table fixup: a run of consecutive children that are not
        // table-internal boxes for this parent (a misplaced element,
        // a text run, a nested block) is wrapped in an anonymous row
        // holding one anonymous cell, as CSS 2.1 §17.2.1 requires —
        // the content renders inside the table instead of being
        // dropped by table layout. Form semantics survive: a form
        // element wrapped this way keeps its box and its controls.
        // The unified table fixup (CSS 2.1 section 17.2.1,
        // section 277): the children of a table or row group are
        // reorganised so the container holds only proper
        // children. A proper child CLOSES the open anonymous row;
        // a table-cell child JOINS the open anonymous row (created
        // lazily); any other child is misplaced content and joins
        // the row inside ONE shared anonymous cell. The single
        // pass is what puts a misplaced block and a following
        // proper cell side by side in one row (the gov.uk search
        // form shape); the previous two passes (orphan cells
        // wrapped first, misplaced content wrapped separately)
        // stacked them in two rows.
        void FixupTableChildren(TreeDocument<BoxData>.Node box, BoxKind[] allowed)
        {
            var snapshot = box.Children.ToList();
            var result = new List<TreeDocument<BoxData>.Node>();
            TreeDocument<BoxData>.Node? anonRow = null;
            TreeDocument<BoxData>.Node? anonCell = null;
            foreach (var child in snapshot)
            {
                if (allowed.Contains(child.Value.Kind))
                {
                    result.Add(child); anonRow = null; anonCell = null;
                    continue;
                }
                if (child.Value.Kind == BoxKind.TableCell)
                {
                    if (anonRow is null)
                    {
                        anonRow = tree.Add(NewId(), new(null, BoxKind.TableRow, true));
                        all.Add(anonRow); result.Add(anonRow);
                    }
                    tree.Move(child, anonRow);
                    anonCell = null;
                    continue;
                }
                if (anonRow is null)
                {
                    anonRow = tree.Add(NewId(), new(null, BoxKind.TableRow, true));
                    all.Add(anonRow); result.Add(anonRow);
                }
                if (anonCell is null)
                {
                    anonCell = tree.Add(NewId(), new(null, BoxKind.TableCell, true), anonRow, anonRow.Children.Count);
                    all.Add(anonCell);
                }
                tree.Move(child, anonCell);
            }
            for (int k = 0; k < result.Count; k++) tree.Move(result[k], box, k);
        }

        // Table-internal boxes nested inside a non-table
        // container (CSS 2.1 section 17.2.1, section 277): a run
        // of consecutive table-internal children is wrapped in an
        // anonymous table box in place, and the unified fixup
        // then organises the run's interior (cells join one
        // anonymous row; a misplaced sibling inside the run
        // shares that row in an anonymous cell). Runs BEFORE the
        // container's inline-run wrapping, so the wrapper
        // participates as one block-level box.
        static bool IsTableInternal(BoxKind kind) => kind is BoxKind.TableCell or BoxKind.TableRow or BoxKind.TableRowGroup
            or BoxKind.TableColumn or BoxKind.TableColumnGroup or BoxKind.TableCaption;

        void WrapNestedTableInternals(TreeDocument<BoxData>.Node box)
        {
            static bool IsWhitespaceText(TreeDocument<BoxData>.Node node) =>
                node.Value.Text is { } text && string.IsNullOrWhiteSpace(text);
            var snapshot = box.Children.ToList();
            int i = 0;
            while (i < snapshot.Count)
            {
                if (!IsTableInternal(snapshot[i].Value.Kind)) { i++; continue; }
                // The run extends over whitespace-only text boxes
                // between table-internal members: inside generated
                // table structure CSS 2.1 treats whitespace-only
                // content as if it were not there, so those boxes
                // are detached rather than wrapped (a wrapped one
                // would become a spurious anonymous cell).
                int j = i;
                int lastInternal = i;
                while (j < snapshot.Count && (IsTableInternal(snapshot[j].Value.Kind) || IsWhitespaceText(snapshot[j])))
                {
                    if (IsTableInternal(snapshot[j].Value.Kind)) lastInternal = j;
                    j++;
                }
                j = lastInternal + 1;
                var anonTable = tree.Add(NewId(), new(null, BoxKind.Table, true), box, i);
                all.Add(anonTable);
                for (int k = i; k < j; k++)
                {
                    if (IsWhitespaceText(snapshot[k])) { tree.Detach(snapshot[k]); continue; }
                    tree.Move(snapshot[k], anonTable);
                }
                FixupTableChildren(anonTable, [BoxKind.TableRowGroup, BoxKind.TableRow, BoxKind.TableColumnGroup, BoxKind.TableColumn, BoxKind.TableCaption]);
                snapshot.Insert(i, anonTable); snapshot.RemoveRange(i + 1, j - i); i++;
            }
        }

        // Table fixup inside a row: anything that is not a cell is
        // wrapped in an anonymous cell.
        void WrapMisplacedInRow(TreeDocument<BoxData>.Node box)
        {
            var snapshot = box.Children.ToList();
            int i = 0;
            while (i < snapshot.Count)
            {
                if (snapshot[i].Value.Kind == BoxKind.TableCell) { i++; continue; }
                int j = i; while (j < snapshot.Count && snapshot[j].Value.Kind != BoxKind.TableCell) j++;
                var anonCell = tree.Add(NewId(), new(null, BoxKind.TableCell, true), box, i);
                all.Add(anonCell);
                for (int k = i; k < j; k++) tree.Move(snapshot[k], anonCell);
                snapshot.Insert(i, anonCell); snapshot.RemoveRange(i + 1, j - i); i++;
            }
        }

        void WrapInlineRuns(TreeDocument<BoxData>.Node box)
        {
            // A floated box joins the inline run it sits in, even
            // when its own kind is block-level: it is wrapped with
            // the run so layout's run collection can place it at
            // its line's position (section 214). An out-of-flow
            // positioned box never joins -- it registers with the
            // outer context, not the run's.
            bool JoinsRun(TreeDocument<BoxData>.Node c)
            {
                if (!IsBlockLevel(c.Value.Kind)) return true;
                return c.Value.SourceNodeId is { } sid
                    && styles.TryGetValue(sid, out var st)
                    && st.Get("float") is "left" or "right"
                    && st.Get("position") is not ("absolute" or "fixed");
            }
            var snapshot = box.Children.ToList();
            if (!snapshot.Any(c => IsBlockLevel(c.Value.Kind)) || !snapshot.Any(c => !IsBlockLevel(c.Value.Kind))) return;
            int i = 0;
            while (i < snapshot.Count)
            {
                if (!JoinsRun(snapshot[i])) { i++; continue; }
                int j = i; while (j < snapshot.Count && JoinsRun(snapshot[j])) j++;
                var anon = tree.Add(NewId(), new(null, BoxKind.Block, true), box, i);
                all.Add(anon);
                for (int k = i; k < j; k++) tree.Move(snapshot[k], anon);
                snapshot.Insert(i, anon); snapshot.RemoveRange(i + 1, j - i); i++;
            }
        }

        // List markers (leads backlog block B item 2): a box whose
        // element computes to display:list-item gains its marker
        // here, where the DOM (for the ordinal) and the computed
        // style (for the type) are both at hand; layout places
        // the marker fragment and the painter draws it. A flex or
        // grid item is blockified and shows no marker (CSS Flexbox:
        // list-item computes to block on flex/grid items). A
        // list-style-image url() is not painted in this pass --
        // the type marker stands in (recorded with the section).
        static bool IsListItemNode(BrowserDocument.Node node, IReadOnlyDictionary<string, ComputedStyle> styles) =>
            node.Kind == BrowserNodeKind.Element
            && styles.TryGetValue(node.Id, out var s) && s.Get("display") == "list-item";
        void AssignListMarkers()
        {
            // The ordinals, computed per sibling group with a
            // running counter: the counter starts at the nearest
            // list ancestor's start (ol@start, default 1; a
            // reversed list without a start counts down from the
            // group's item count), steps by one per item, and an
            // li@value reseeds it for that item and the ones after
            // it. The counter is scoped per parent group, which
            // covers the flat and nested list shapes; items
            // scattered through intermediate wrappers count within
            // their own group (recorded approximation).
            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            var groups = new Dictionary<string, List<BrowserDocument.Node>>(StringComparer.Ordinal);
            foreach (var box in all)
            {
                if (box.Value.SourceNodeId is not { } sid) continue;
                var src = document.GetById(sid);
                if (src is null || src.Parent is not { } parent || !IsListItemNode(src, styles)) continue;
                if (!groups.TryGetValue(parent.Id, out var group)) groups[parent.Id] = group = new();
                if (!group.Any(n => n.Id == src.Id)) group.Add(src);
            }
            foreach (var (parentId, group) in groups)
            {
                var parent = document.GetById(parentId);
                BrowserDocument.Node? list = parent;
                while (list is not null && !(list.Kind == BrowserNodeKind.Element && list.Name is "ul" or "ol" or "menu" or "dir"))
                    list = list.Parent;
                bool reversed = list is not null && list.Name == "ol" && list.GetAttribute("reversed") is not null;
                int start = 1;
                if (list is not null && list.Name == "ol")
                {
                    if (int.TryParse(list.GetAttribute("start"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedStart)) start = parsedStart;
                    else if (reversed) start = group.Count;
                }
                int counter = reversed ? start + 1 : start - 1;
                foreach (var item in group)
                {
                    if (int.TryParse(item.GetAttribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemValue)) counter = itemValue;
                    else counter += reversed ? -1 : 1;
                    ordinals[item.Id] = counter;
                }
            }
            foreach (var box in all)
            {
                if (box.Value.SourceNodeId is not { } sourceId) continue;
                if (box.Parent is { } parentBox && parentBox.Value.Kind is BoxKind.Flex or BoxKind.Grid) continue;
                var source = document.GetById(sourceId);
                if (source is null || !IsListItemNode(source, styles)) continue;
                var style = styles[source.Id];
                var type = (style.Get("list-style-type") ?? "disc").Trim();
                if (type.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                int ordinal = ordinals.TryGetValue(source.Id, out var computedOrdinal) ? computedOrdinal : 1;
                ListMarkerGlyph glyph = ListMarkerGlyph.None;
                string? text = null;
                var typeLower = type.ToLowerInvariant();
                switch (typeLower)
                {
                    case "disc": glyph = ListMarkerGlyph.Disc; break;
                    case "circle": glyph = ListMarkerGlyph.Circle; break;
                    case "square": glyph = ListMarkerGlyph.Square; break;
                    default:
                        if (type.Length >= 2 && (type[0] == '"' || type[0] == '\''))
                            text = type[1..^1];
                        else text = ListCounterFormat.Format(ordinal, typeLower) + ".";
                        break;
                }
                box.Value = box.Value with
                {
                    MarkerText = text,
                    MarkerGlyph = glyph,
                    MarkerInside = (style.Get("list-style-position") ?? "outside").Trim().Equals("inside", StringComparison.OrdinalIgnoreCase),
                };
            }
        }

        var documentElement = document.DocumentNode.Children.FirstOrDefault(c => c.Kind == BrowserNodeKind.Element);
        if (documentElement is null) { diagnostics.Add("Document has no document element; no box tree was generated."); return new(tree, null, all, diagnostics, scopedDiagnosticSources); }
        var root = Build(documentElement);
        if (root is null) diagnostics.Add("The document element generates no box (display:none).");
        AssignListMarkers();
        return new(tree, root?.Id, all, diagnostics, scopedDiagnosticSources);
    }
}
