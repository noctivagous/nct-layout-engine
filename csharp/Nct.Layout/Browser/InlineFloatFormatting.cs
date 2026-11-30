using Nct.Layout;

namespace Nct.Layout.Browser;

public abstract record InlineFlowItem;
public sealed record InlineTextItem(InlineFragment Fragment) : InlineFlowItem;
public sealed record InlineFloatItem(string Id, FloatSide Side, Size Size, ClearSide Clear = ClearSide.None) : InlineFlowItem;
public sealed record InlineFloatLayout(InlineLayout Inline, IReadOnlyList<PlacedFloat> Floats, Scaffold Guidelines, double ContentHeight);

/// <summary>Places measured inline runs and float margin boxes in source order.</summary>
public static class InlineFloatFormatting
{
    public static InlineFloatLayout Layout(Rect bounds, IReadOnlyList<InlineFlowItem> items, double gap = 0, double lineGap = 0)
    {
        ArgumentNullException.ThrowIfNull(items);
        // Validate the containing block and spacing, even for an empty input.
        InlineFormatting.Layout(bounds, [], gap, lineGap);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var id = item switch { InlineTextItem t when t.Fragment is not null => t.Fragment.Id, InlineFloatItem f => f.Id, _ => throw new ArgumentException("Invalid inline flow item.") };
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id)) throw new ArgumentException("Inline and float IDs must be unique and nonempty.");
        }
        // Validate all fragments before producing output.
        InlineFormatting.Layout(bounds, items.OfType<InlineTextItem>().Select(t => t.Fragment).ToArray(), gap, lineGap);
        var floats = new FloatFormatting(bounds); var pending = new List<InlineFragment>();
        var boxes = new Dictionary<string, Rect>(StringComparer.Ordinal); var lines = new List<InlineLine>();
        var registry = new ElementRegistry(); var scaffold = new Scaffold("BrowserInlineFloatFlow");
        double top = bounds.Y; bool hasLines = false;
        void Flush()
        {
            if (pending.Count == 0) return;
            var segment = InlineFormatting.LayoutAroundFloats(new Rect(bounds.X, top, bounds.Width, bounds.Height), pending, floats, gap, lineGap);
            foreach (var f in pending) { var rect = segment.Fragments[f.Id]; boxes.Add(f.Id, rect); registry.RegisterBox(f.Id, rect, baselineOffset: f.Baseline); }
            foreach (var line in segment.Lines)
            {
                int i = lines.Count; lines.Add(line with { Index = i }); var rect = line.Bounds;
                scaffold.AddVertical($"line{i}.left", new(GuidelineUnit.Points, rect.X - bounds.X)).AddVertical($"line{i}.right", new(GuidelineUnit.Points, rect.X + rect.Width - bounds.X))
                    .AddHorizontal($"line{i}.top", new(GuidelineUnit.Points, rect.Y - bounds.Y)).AddHorizontal($"line{i}.bottom", new(GuidelineUnit.Points, rect.Y + rect.Height - bounds.Y))
                    .AddHorizontal($"line{i}.baseline", new(GuidelineUnit.Points, line.Baseline - bounds.Y));
            }
            top += segment.ContentHeight; hasLines = true; pending.Clear();
        }
        foreach (var item in items)
        {
            if (item is InlineTextItem text) { if (pending.Count == 0 && hasLines) { top += lineGap; hasLines = false; } pending.Add(text.Fragment); }
            else if (item is InlineFloatItem f)
            {
                // Keep the current line open when the float and all preceding fragments
                // still fit at its original top. Otherwise defer it until that run ends.
                var sameLine = false;
                if (pending.Count > 0)
                {
                    var before = InlineFormatting.LayoutAroundFloats(new Rect(bounds.X, top, bounds.Width, bounds.Height), pending, floats, gap, lineGap);
                    if (before.Lines.Count == 1 && before.Lines[0].Bounds.Y == top)
                    {
                        var candidate = floats.Copy(); var placed = candidate.Place(f.Id, f.Side, f.Size, top, f.Clear);
                        var after = InlineFormatting.LayoutAroundFloats(new Rect(bounds.X, top, bounds.Width, bounds.Height), pending, candidate, gap, lineGap);
                        if (placed.Bounds.Y == top && after.Lines.Count == 1 && after.Lines[0].Bounds.Y == top && after.Lines[0].Bounds.Width <= Math.Max(0, Math.Min(bounds.X + bounds.Width, candidate.AvailableAt(top, after.Lines[0].Bounds.Height).Right) - Math.Max(bounds.X, candidate.AvailableAt(top, after.Lines[0].Bounds.Height).Left)))
                        {
                            floats = candidate; registry.RegisterBox(f.Id, placed.Bounds); sameLine = true;
                        }
                    }
                }
                if (!sameLine) { Flush(); var placed = floats.Place(f.Id, f.Side, f.Size, top, f.Clear); registry.RegisterBox(f.Id, placed.Bounds); }
            }
        }
        Flush(); registry.EmitInto(scaffold, new Point(bounds.X, bounds.Y));
        double inlineHeight = Math.Max(0, top - bounds.Y);
        double contentHeight = Math.Max(inlineHeight, floats.Floats.Count == 0 ? 0 : floats.Floats.Max(f => f.Bounds.Y + f.Bounds.Height) - bounds.Y);
        var inline = new InlineLayout(boxes, lines, scaffold, inlineHeight);
        return new(inline, floats.Floats, scaffold, contentHeight);
    }
}
