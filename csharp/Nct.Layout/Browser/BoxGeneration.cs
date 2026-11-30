using Nct.Layout.Tree;

namespace Nct.Layout.Browser;

public enum BoxKind { Block, Inline, InlineBlock, Flex, Grid, Table }

/// <summary>One box in the generated box tree. SourceNodeId is null for anonymous boxes; Text carries text-box content.</summary>
public sealed record BoxData(string? SourceNodeId, BoxKind Kind, bool Anonymous = false, string? Text = null);

public sealed record GeneratedBoxes(TreeDocument<BoxData> Document, string? RootId, IReadOnlyList<TreeDocument<BoxData>.Node> All, IReadOnlyList<string> Diagnostics);

/// <summary>
/// DOM + computed style -> box tree, riding the generic TreeDocument with box payloads.
/// Implemented: display:none pruning, whitespace-only text dropped when a block-level
/// sibling exists, anonymous block boxes wrapping inline runs inside block containers,
/// and blockification of flex/grid items.
/// Not implemented: splitting inline boxes around block-level descendants, table-internal
/// fixup (table-row/cell displays are approximated as block with a diagnostic), and
/// display:contents promotion (approximated as inline with a diagnostic).
/// </summary>
public static class BoxGeneration
{
    public static GeneratedBoxes Generate(BrowserDocument document, IReadOnlyDictionary<string, ComputedStyle> styles)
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
                case "contents": diagnostics.Add($"display:contents on <{tag}> approximated as inline; child promotion is not implemented."); return BoxKind.Inline;
                default:
                    if (display.StartsWith("table-", StringComparison.Ordinal)) { diagnostics.Add($"display:{display} on <{tag}> approximated as block; table-internal box fixup is not implemented."); return BoxKind.Block; }
                    return BoxKind.Inline;
            }
        }
        static bool IsBlockLevel(BoxKind kind) => kind is BoxKind.Block or BoxKind.Flex or BoxKind.Grid or BoxKind.Table;

        TreeDocument<BoxData>.Node? Build(BrowserDocument.Node source, BoxKind? parentKind = null)
        {
            if (source.Kind == BrowserNodeKind.Comment) return null;
            if (source.Kind == BrowserNodeKind.Text)
            {
                var textBox = tree.Add(NewId(), new(null, BoxKind.Inline, false, source.Text));
                all.Add(textBox); return textBox;
            }
            if (source.Kind != BrowserNodeKind.Element) return null;
            var display = DisplayOf(source);
            if (display == "none") return null;
            var kind = KindFor(display, source.Name ?? "?");
            // Flex and grid items are blockified: an inline-level child of a flex or
            // grid container becomes a block-level item box.
            if (parentKind is BoxKind.Flex or BoxKind.Grid && kind is BoxKind.Inline or BoxKind.InlineBlock) kind = BoxKind.Block;
            var box = tree.Add(NewId(), new(source.Id, kind));
            all.Add(box);
            var children = source.Children;
            bool hasBlockSibling = children.Any(c => c.Kind == BrowserNodeKind.Element && DisplayOf(c) != "none" && IsBlockLevel(KindFor(DisplayOf(c), c.Name ?? "?")));
            foreach (var child in children)
            {
                if (child.Kind == BrowserNodeKind.Text && hasBlockSibling && string.IsNullOrWhiteSpace(child.Text)) continue;
                var childBox = Build(child, kind);
                if (childBox is not null) tree.Move(childBox, box);
            }
            if (kind is BoxKind.Block or BoxKind.InlineBlock) WrapInlineRuns(box);
            return box;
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
