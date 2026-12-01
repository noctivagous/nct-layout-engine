using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

public enum BoxKind { Block, Inline, InlineBlock, Flex, Grid, Table, TableRowGroup, TableRow, TableCell }

/// <summary>One box in the generated box tree. SourceNodeId is null for anonymous boxes; Text carries text-box content.
/// ReplacedWidth/ReplacedHeight carry a replaced element's intrinsic size (images), when known.</summary>
public sealed record BoxData(string? SourceNodeId, BoxKind Kind, bool Anonymous = false, string? Text = null, int ColumnSpan = 1, int RowSpan = 1, double? ReplacedWidth = null, double? ReplacedHeight = null, string? Direction = null);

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
/// Not implemented: splitting inline boxes around block-level descendants,
/// display:contents promotion (approximated as inline with a diagnostic), and the
/// remaining table-internal displays (caption, column, column-group), which are
/// approximated as block with a diagnostic.
/// </summary>
public static class BoxGeneration
{
    public static GeneratedBoxes Generate(BrowserDocument document, IReadOnlyDictionary<string, ComputedStyle> styles, IImageInfoProvider? images = null)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(styles);
        var tree = new TreeDocument<BoxData>();
        var all = new List<TreeDocument<BoxData>.Node>();
        var diagnostics = new List<string>();
        int counter = 0;
        string NewId() => $"box{++counter}";
        string DisplayOf(BrowserDocument.Node node) => styles.TryGetValue(node.Id, out var style) ? style.Get("display") ?? "inline" : "inline";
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
                case "contents": diagnostics.Add($"display:contents on <{tag}> approximated as inline; child promotion is not implemented."); return BoxKind.Inline;
                default:
                    if (display.StartsWith("table-", StringComparison.Ordinal)) { diagnostics.Add($"display:{display} on <{tag}> approximated as block; this table-internal display is not implemented."); return BoxKind.Block; }
                    return BoxKind.Inline;
            }
        }
        static bool IsBlockLevel(BoxKind kind) => kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table;

        TreeDocument<BoxData>.Node? Build(BrowserDocument.Node source, BoxKind? parentKind = null, string? inheritedDir = null)
        {
            if (source.Kind == BrowserNodeKind.Comment) return null;
            if (source.Kind == BrowserNodeKind.Text)
            {
                var textBox = tree.Add(NewId(), new(null, BoxKind.Inline, false, source.Text));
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
            var kind = KindFor(display, source.Name ?? "?");
            // Flex and grid items are blockified: an inline-level child of a flex or
            // grid container becomes a block-level item box.
            if (parentKind is BoxKind.Flex or BoxKind.Grid && kind is BoxKind.Inline or BoxKind.InlineBlock) kind = BoxKind.Block;
            int columnSpan = 1, rowSpan = 1;
            if (kind == BoxKind.TableCell)
            {
                if (source.GetAttribute("colspan") is { } cs && int.TryParse(cs, out var csv) && csv >= 1) columnSpan = csv;
                if (source.GetAttribute("rowspan") is { } rs && int.TryParse(rs, out var rsv) && rsv >= 1) rowSpan = rsv;
            }
            double? replacedWidth = null, replacedHeight = null;
            bool isSvg = string.Equals(source.Name, "svg", StringComparison.OrdinalIgnoreCase);
            if (isSvg)
            {
                // An inline <svg> is a replaced element sized by its width and
                // height attributes (300x150 default object size when neither
                // is given). Its subtree is vector content, not layout boxes:
                // it is not walked (painting it is the SVG slice's work).
                if (display == "inline") kind = BoxKind.InlineBlock;
                if (source.GetAttribute("width") is { } sw && double.TryParse(sw, out var swv) && swv > 0) replacedWidth = swv;
                if (source.GetAttribute("height") is { } sh && double.TryParse(sh, out var shv) && shv > 0) replacedHeight = shv;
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
            var box = tree.Add(NewId(), new(source.Id, kind, ColumnSpan: columnSpan, RowSpan: rowSpan, ReplacedWidth: replacedWidth, ReplacedHeight: replacedHeight, Direction: dir));
            all.Add(box);
            var children = source.Children;
            bool hasBlockSibling = children.Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none" && IsBlockLevel(KindFor(DisplayOf(c), c.Name ?? "?")));
            if (!isSvg)
            foreach (var child in children)
            {
                if (child.Kind == BrowserNodeKind.Text && hasBlockSibling && string.IsNullOrWhiteSpace(child.Text)) continue;
                var childBox = Build(child, kind, dir);
                if (childBox is not null) tree.Move(childBox, box);
            }
            if (kind is BoxKind.Block or BoxKind.InlineBlock) WrapInlineRuns(box);
            if (kind is BoxKind.Table or BoxKind.TableRowGroup) WrapOrphanCells(box);
            return box;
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
