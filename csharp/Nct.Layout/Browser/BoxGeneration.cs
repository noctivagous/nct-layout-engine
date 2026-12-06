using System.Globalization;
using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

public enum BoxKind { Block, Inline, InlineBlock, Flex, Grid, Table, TableRowGroup, TableRow, TableCell, TableColumnGroup, TableColumn, TableCaption }

/// <summary>One box in the generated box tree. SourceNodeId is null for anonymous boxes; Text carries text-box content.
/// ReplacedWidth/ReplacedHeight carry a replaced element's intrinsic size (images), when known.</summary>
public sealed record BoxData(string? SourceNodeId, BoxKind Kind, bool Anonymous = false, string? Text = null, int ColumnSpan = 1, int RowSpan = 1, double? ReplacedWidth = null, double? ReplacedHeight = null, string? Direction = null, bool ForcedBreak = false, ControlKind? Control = null, double? ControlBaseline = null, bool StraddledLegend = false, bool SvgViewportWidth = false);

/// <summary>The form-control families the control host contract covers.
/// The list grows by family; every kind travels the one host path —
/// classification here, intrinsic measurement by the host, then layout
/// box, painting, hit testing, focus and accessibility on the host
/// side, keyed by source node id.</summary>
public enum ControlKind { TextInput, Button, Checkbox, Radio, TextArea, Select, Range, Color, File, ImageButton, Hidden, Progress, Meter }

/// <summary>Host-measured intrinsic size of a form control, with the
/// same semantics as a replaced element's intrinsic size: it is the
/// content-box size CSS sizing starts from (padding and border add
/// on top, as they do for images). Baseline, when the control has
/// one, is the offset of its text baseline from its content-box top
/// (a button aligns on its label's baseline, not its bottom edge);
/// null means the bottom-edge fallback, as for replaced elements.</summary>
public readonly record struct ControlMetrics(double Width, double Height, double? Baseline = null);

/// <summary>The control host contract, engine side: box generation
/// classifies control elements (tag + type attribute) and asks the
/// host for their intrinsic size at the element's resolved font. The
/// host owns everything stateful about controls — current value,
/// focus, painting, editing, activation, accessibility records.</summary>
public interface IControlInfoProvider
{
    ControlMetrics? GetControlMetrics(string sourceNodeId, ControlKind kind, double fontSize, FontFace face);
}

/// <summary>Host-supplied intrinsic sizes for replaced elements, keyed by source node id.
/// The engine never fetches anything; the host resolves and decodes.</summary>
public interface IImageInfoProvider
{
    (double Width, double Height)? GetIntrinsicSize(string sourceNodeId);
}

public sealed record GeneratedBoxes(TreeDocument<BoxData> Document, string? RootId, IReadOnlyList<TreeDocument<BoxData>.Node> All, IReadOnlyList<string> Diagnostics);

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
/// Not implemented: splitting inline boxes around block-level descendants,
/// and display:contents promotion (approximated as inline with a diagnostic).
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

    public static GeneratedBoxes Generate(BrowserDocument document, IReadOnlyDictionary<string, ComputedStyle> styles, IImageInfoProvider? images = null, IControlInfoProvider? controls = null, IReadOnlyDictionary<string, ComputedStyle>? pseudoStyles = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(styles);
        var tree = new TreeDocument<BoxData>();
        var all = new List<TreeDocument<BoxData>.Node>();
        var diagnostics = new List<string>();
        int counter = 0;
        string NewId() => $"box{++counter}";
        string DisplayOf(BrowserDocument.Node node) => styles.TryGetValue(node.Id, out var style) ? style.Get("display") ?? "inline" : "inline";
        // Shadow DOM (slice 109): an element with a shadow root
        // renders the shadow root's children instead of its light
        // children. No slot assignment: a <slot> element renders
        // its own fallback children like any other element, and
        // light children without a slot produce no boxes.
        IReadOnlyList<BrowserDocument.Node> EffectiveChildren(BrowserDocument.Node node) =>
            document.ShadowRootOf(node) is { } shadow ? shadow.Children : node.Children;
        BoxKind KindFor(string display, string tag)
        {
            switch (display)
            {
                case "block": case "list-item": return BoxKind.Block;
                case "inline": return BoxKind.Inline;
                case "inline-block": return BoxKind.InlineBlock;
                case "flex": case "inline-flex": return BoxKind.Flex;
                case "grid": case "inline-grid": return BoxKind.Grid;
                case "table": return BoxKind.Table;
                case "table-row": return BoxKind.TableRow;
                case "table-cell": return BoxKind.TableCell;
                case "table-row-group": case "table-header-group": case "table-footer-group": return BoxKind.TableRowGroup;
                case "table-column": return BoxKind.TableColumn;
                case "table-column-group": return BoxKind.TableColumnGroup;
                case "table-caption": return BoxKind.TableCaption;
                case "contents": diagnostics.Add($"display:contents on <{tag}> approximated as inline; child promotion is not implemented."); return BoxKind.Inline;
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

        // The element's resolved font for the control provider: font-size
        // resolves like layout's (em and % against the parent, rem
        // against 16; vw/vh resolve against 0 — box generation has no
        // viewport, and control metrics tolerate the approximation),
        // the face comes from the element's computed style directly
        // (font properties are inherited by the cascade).
        double ResolveFontSize(BrowserDocument.Node node, double parent)
        {
            if (!styles.TryGetValue(node.Id, out var style) || style.Get("font-size") is not { } raw) return parent;
            try { return CssCalc.Parse(raw).ResolveLength(new(parent, 16, parent, 0, 0)) ?? parent; }
            catch (FormatException) { return parent; }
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
            return new FontFace(style.Get("font-family"), weight, italic);
        }
        ControlKind? ClassifyControl(BrowserDocument.Node source) =>
            controls is null ? null : ClassifyControlNode(source);

        // A ::before/::after generated box: created when the pseudo's
        // computed style carries a content value other than none /
        // normal and its display is not none. The box (and its text)
        // carry the pseudo's style key (origin id + "::before") as
        // their source id, so layout resolves the pseudo's style and
        // fragments attribute to the pseudo of the origin element.
        void BuildPseudo(BrowserDocument.Node origin, TreeDocument<BoxData>.Node parentBox, string pseudo)
        {
            if (pseudoStyles is null) return;
            var key = origin.Id + "::" + pseudo;
            if (!pseudoStyles.TryGetValue(key, out var pStyle)) return;
            var content = pStyle.Get("content");
            if (content is null) return;
            var pDisplay = pStyle.Get("display") ?? "inline";
            if (pDisplay == "none") return;
            var text = CssContent.ResolveText(content, name => origin.GetAttribute(name), out var unsupported);
            if (text is null) return;
            if (unsupported) diagnostics.Add($"content on <{origin.Name}>::{pseudo} uses components that are not generated yet (counters, quotes, url images); its text parts were kept.");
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

        TreeDocument<BoxData>.Node? Build(BrowserDocument.Node source, BoxKind? parentKind = null, string? inheritedDir = null, double inheritedFontSize = 16, bool straddledLegend = false)
        {
            if (source.Kind == BrowserNodeKind.Comment) return null;
            if (source.Kind == BrowserNodeKind.Text)
            {
                var textBox = tree.Add(NewId(), new(source.Id, BoxKind.Inline, false, source.Text));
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
            // grid container becomes a block-level item box.
            if (parentKind is BoxKind.Flex or BoxKind.Grid && kind is BoxKind.Inline or BoxKind.InlineBlock) kind = BoxKind.Block;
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
                // is given). Its subtree is vector content, not layout boxes:
                // it is not walked (painting it is the SVG slice's work).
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
                if (images?.GetIntrinsicSize(source.Id) is { } intrinsic) { replacedWidth = intrinsic.Width; replacedHeight = intrinsic.Height; }
                else
                {
                    if (source.GetAttribute("width") is { } aw && double.TryParse(aw, out var awv) && awv > 0) replacedWidth = awv;
                    if (source.GetAttribute("height") is { } ah && double.TryParse(ah, out var ahv) && ahv > 0) replacedHeight = ahv;
                }
            }
            // Form controls: classified by tag + type, sized by the host
            // through the control contract, laid out as replaced boxes.
            // Their content (a button's label) makes no child boxes — the
            // host paints it from the DOM, as with <svg>.
            var control = ClassifyControl(source);
            double? controlBaseline = null;
            if (control is { } controlKind)
            {
                if (display == "inline") kind = BoxKind.InlineBlock;
                if (controls!.GetControlMetrics(source.Id, controlKind, ResolveFontSize(source, inheritedFontSize), FaceOf(source)) is { } metrics)
                { replacedWidth = metrics.Width; replacedHeight = metrics.Height; controlBaseline = metrics.Baseline; }
            }
            var box = tree.Add(NewId(), new(source.Id, kind, ColumnSpan: columnSpan, RowSpan: rowSpan, ReplacedWidth: replacedWidth, ReplacedHeight: replacedHeight, Direction: dir, ForcedBreak: string.Equals(source.Name, "br", StringComparison.OrdinalIgnoreCase), Control: control, ControlBaseline: controlBaseline, StraddledLegend: straddledLegend, SvgViewportWidth: svgViewportWidth));
            all.Add(box);
            var children = EffectiveChildren(source);
            bool hasBlockSibling = children.Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none" && IsBlockLevel(EffectiveKind(c)));
            // Whether the sibling in one direction from a child is
            // inline-level content (skipping other whitespace-only
            // text and display:none elements): a whitespace-only text
            // node flanked by inline content on BOTH sides is the
            // collapsible space inside an inline run and must keep
            // its box even in a mixed container; any other
            // whitespace-only node in a mixed container generates
            // none (it would sit at a run edge or between blocks,
            // where CSS trims it).
            bool InlineSide(int index, int step)
            {
                for (int k = index + step; k >= 0 && k < children.Count; k += step)
                {
                    var sib = children[k];
                    if (sib.Kind == BrowserNodeKind.Text)
                    {
                        if (string.IsNullOrWhiteSpace(sib.Text)) continue;
                        return true;
                    }
                    if (sib.Kind != BrowserNodeKind.Element || DisplayOf(sib) == "none") continue;
                    return EffectiveKind(sib) is BoxKind.Inline or BoxKind.InlineBlock;
                }
                return false;
            }
            if (!replacedLeaf && control is null)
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
                    var childBox = Build(child, kind, dir, ResolveFontSize(source, inheritedFontSize), straddle);
                    if (childBox is not null)
                    {
                        tree.Move(childBox, box);
                        if (straddle) legendClaimed = true;
                    }
                }
                BuildPseudo(source, box, "after");
            }
            if (kind is BoxKind.Block or BoxKind.InlineBlock) WrapInlineRuns(box);
            if (kind is BoxKind.Table) { WrapOrphanCells(box); WrapMisplaced(box, [BoxKind.TableRowGroup, BoxKind.TableRow, BoxKind.TableColumnGroup, BoxKind.TableColumn, BoxKind.TableCaption]); }
            else if (kind is BoxKind.TableRowGroup) { WrapOrphanCells(box); WrapMisplaced(box, [BoxKind.TableRow]); }
            else if (kind is BoxKind.TableRow) WrapMisplacedInRow(box);
            return box;
        }

        // Table fixup: a run of consecutive children that are not
        // table-internal boxes for this parent (a misplaced element,
        // a text run, a nested block) is wrapped in an anonymous row
        // holding one anonymous cell, as CSS 2.1 §17.2.1 requires —
        // the content renders inside the table instead of being
        // dropped by table layout. Form semantics survive: a form
        // element wrapped this way keeps its box and its controls.
        void WrapMisplaced(TreeDocument<BoxData>.Node box, BoxKind[] allowed)
        {
            var snapshot = box.Children.ToList();
            int i = 0;
            while (i < snapshot.Count)
            {
                if (allowed.Contains(snapshot[i].Value.Kind)) { i++; continue; }
                int j = i; while (j < snapshot.Count && !allowed.Contains(snapshot[j].Value.Kind)) j++;
                var anonRow = tree.Add(NewId(), new(null, BoxKind.TableRow, true), box, i);
                var anonCell = tree.Add(NewId(), new(null, BoxKind.TableCell, true), anonRow, 0);
                all.Add(anonRow); all.Add(anonCell);
                for (int k = i; k < j; k++) tree.Move(snapshot[k], anonCell);
                snapshot.Insert(i, anonRow); snapshot.RemoveRange(i + 1, j - i); i++;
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

        // Table fixup: cells that are direct children of a table or row group are
        // wrapped in an anonymous row, as CSS requires.
        void WrapOrphanCells(TreeDocument<BoxData>.Node box)
        {
            var snapshot = box.Children.ToList();
            int i = 0;
            while (i < snapshot.Count)
            {
                if (snapshot[i].Value.Kind != BoxKind.TableCell) { i++; continue; }
                int j = i; while (j < snapshot.Count && snapshot[j].Value.Kind == BoxKind.TableCell) j++;
                var anon = tree.Add(NewId(), new(null, BoxKind.TableRow, true), box, i);
                all.Add(anon);
                for (int k = i; k < j; k++) tree.Move(snapshot[k], anon);
                snapshot.Insert(i, anon); snapshot.RemoveRange(i + 1, j - i); i++;
            }
        }

        void WrapInlineRuns(TreeDocument<BoxData>.Node box)
        {
            var snapshot = box.Children.ToList();
            if (!snapshot.Any(c => IsBlockLevel(c.Value.Kind)) || !snapshot.Any(c => !IsBlockLevel(c.Value.Kind))) return;
            int i = 0;
            while (i < snapshot.Count)
            {
                if (IsBlockLevel(snapshot[i].Value.Kind)) { i++; continue; }
                int j = i; while (j < snapshot.Count && !IsBlockLevel(snapshot[j].Value.Kind)) j++;
                var anon = tree.Add(NewId(), new(null, BoxKind.Block, true), box, i);
                all.Add(anon);
                for (int k = i; k < j; k++) tree.Move(snapshot[k], anon);
                snapshot.Insert(i, anon); snapshot.RemoveRange(i + 1, j - i); i++;
            }
        }

        var documentElement = document.DocumentNode.Children.FirstOrDefault(c => c.Kind == BrowserNodeKind.Element);
        if (documentElement is null) { diagnostics.Add("Document has no document element; no box tree was generated."); return new(tree, null, all, diagnostics); }
        var root = Build(documentElement);
        if (root is null) diagnostics.Add("The document element generates no box (display:none).");
        return new(tree, root?.Id, all, diagnostics);
    }
}
