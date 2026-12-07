namespace Nct.Layout.Browser;

/// <summary>A flex item's main-axis inputs. HypotheticalMain is the clamped flex base size (border box).</summary>
public sealed record FlexItem(string Id, double HypotheticalMain, double Grow = 0, double Shrink = 1, double MinMain = 0, double MaxMain = double.PositiveInfinity, double MarginMainStart = 0, double MarginMainEnd = 0, bool MarginMainStartAuto = false, bool MarginMainEndAuto = false, double AutoMinMain = 0);
public sealed record FlexPlacement(string Id, int Line, double MainOffset, double MainSize);
public sealed record FlexMainLayout(IReadOnlyList<FlexPlacement> Placements, int LineCount);

/// <summary>
/// Main-axis flex resolution: line breaking by hypothetical outer size, grow/shrink
/// distribution with min/max freezing, and justify-content spacing. Cross-axis sizing
/// and alignment belong to the caller, which knows each item's laid-out cross size.
/// </summary>
public static class FlexFormatting
{
    /// <summary>Clamps a main size between an item's min and max.
    /// When the min exceeds the max, the max is ignored and the
    /// min wins (CSS Sizing's clamp rule) — the case Math.Clamp
    /// throws on, reached once real utility CSS applies both a
    /// fixed min-width and a smaller percentage max-width to one
    /// item (Tom's Hardware, 2026-12-02: min 595 over max 391.6,
    /// and every paint threw).</summary>
    private static double ClampMain(double value, double min, double max) =>
        Math.Max(min, Math.Min(value, Math.Max(min, max)));

    public static FlexMainLayout ResolveMain(IReadOnlyList<FlexItem> items, double containerMain, bool wrap, double gap, string justifyContent = "flex-start")
    {
        // Line breaking uses the HYPOTHETICAL main size -- the flex
        // base size clamped by the item's min/max (flexbox section
        // 9.3) -- not the raw base: the Wikipedia sister-projects
        // list (flex: 1 0 25% with min-width: 20em in a 954px
        // container) broke on the unclamped 238.5 base, packing
        // three 320px items per row and overflowing, where Chrome
        // breaks on the clamped 320 and lays two per row (section
        // 207). The size array below already started clamped; the
        // breaking now clamps the same way.
        static double HypotheticalOuter(FlexItem item) =>
            ClampMain(item.HypotheticalMain, item.MinMain, item.MaxMain) + item.MarginMainStart + item.MarginMainEnd;
        var lines = new List<List<FlexItem>>();
        foreach (var item in items)
        {
            var outer = HypotheticalOuter(item);
            if (lines.Count == 0) lines.Add([]);
            else if (wrap)
            {
                var current = lines[^1];
                double used = current.Sum(HypotheticalOuter) + gap * current.Count;
                if (current.Count > 0 && used + outer > containerMain) lines.Add([]);
            }
            lines[^1].Add(item);
        }
        var placements = new List<FlexPlacement>();
        for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            var line = lines[lineIndex];
            // Sizes start at the base clamped by the SPECIFIED
            // min/max only: the automatic minimum (AutoMinMain)
            // floors the resolved target in the loop below but
            // does not inflate the starting size -- two flex:1
            // items with basis 0 and different min-contents
            // split the container equally in Chrome (561/561),
            // where starting from the min-clamped size handed
            // the larger-minimum item a head start the free
            // space then preserved (586.79/535.21, the
            // Gutenberg info boxes, section 228).
            var sizes = line.Select(i => ClampMain(i.HypotheticalMain, i.MinMain, i.MaxMain)).ToArray();
            var frozen = new bool[line.Count];
            // An indefinite container main size (an auto-height column
            // container, or a row container measured under an indefinite
            // width) has no free space to distribute: items keep their
            // clamped base sizes and justify-content adds nothing. The
            // distribution loop below would otherwise hand flex-grow
            // items an infinite main size (free = infinity), which
            // poisons every downstream height with infinity/NaN.
            for (int pass = 0; pass <= line.Count && double.IsFinite(containerMain); pass++)
            {
                double occupied = line.Select((item, i) => sizes[i] + item.MarginMainStart + item.MarginMainEnd).Sum() + gap * Math.Max(0, line.Count - 1);
                double free = containerMain - occupied;
                if (Math.Abs(free) < 1e-9) break;
                bool changed = false;
                if (free > 0)
                {
                    double totalGrow = line.Select((item, i) => frozen[i] ? 0 : item.Grow).Sum();
                    if (totalGrow <= 0) break;
                    double distributable = free * Math.Min(1, totalGrow);
                    for (int i = 0; i < line.Count; i++)
                    {
                        if (frozen[i] || line[i].Grow <= 0) continue;
                        double target = sizes[i] + distributable * line[i].Grow / totalGrow;
                        double clamped = ClampMain(target, Math.Max(line[i].MinMain, line[i].AutoMinMain), line[i].MaxMain);
                        if (clamped != target) frozen[i] = true;
                        if (clamped != sizes[i]) { sizes[i] = clamped; changed = true; }
                    }
                }
                else
                {
                    double totalScaled = line.Select((item, i) => frozen[i] ? 0 : item.Shrink * item.HypotheticalMain).Sum();
                    if (totalScaled <= 0) break;
                    for (int i = 0; i < line.Count; i++)
                    {
                        if (frozen[i] || line[i].Shrink <= 0) continue;
                        double target = sizes[i] + free * (line[i].Shrink * line[i].HypotheticalMain) / totalScaled;
                        double clamped = ClampMain(target, Math.Max(line[i].MinMain, line[i].AutoMinMain), line[i].MaxMain);
                        if (clamped != target) frozen[i] = true;
                        if (clamped != sizes[i]) { sizes[i] = clamped; changed = true; }
                    }
                }
                if (!changed) break;
            }
            // The automatic minimum also floors the final size
            // when nothing distributed (flex-grow: 0 items keep
            // their content floor, overflowing if they must).
            for (int i = 0; i < line.Count; i++)
                sizes[i] = ClampMain(sizes[i], Math.Max(line[i].MinMain, line[i].AutoMinMain), line[i].MaxMain);
            double totalOuter = line.Select((item, i) => sizes[i] + item.MarginMainStart + item.MarginMainEnd).Sum() + gap * Math.Max(0, line.Count - 1);
            double remaining = double.IsFinite(containerMain) ? Math.Max(0, containerMain - totalOuter) : 0;
            // Auto margins absorb the line's free space before
            // justify-content sees any of it (flexbox section 9.7):
            // the space is shared equally among the line's auto
            // margins and justification then has nothing left to
            // distribute. With no positive free space the auto
            // margins are zero. (The arXiv nav's margin-right: auto
            // absorbed nothing and the items packed at the start;
            // section 208.)
            var effMarginStart = line.Select(item => item.MarginMainStart).ToArray();
            var effMarginEnd = line.Select(item => item.MarginMainEnd).ToArray();
            int autoMargins = line.Sum(item => (item.MarginMainStartAuto ? 1 : 0) + (item.MarginMainEndAuto ? 1 : 0));
            if (remaining > 0 && autoMargins > 0)
            {
                double share = remaining / autoMargins;
                for (int i = 0; i < line.Count; i++)
                {
                    if (line[i].MarginMainStartAuto) effMarginStart[i] += share;
                    if (line[i].MarginMainEndAuto) effMarginEnd[i] += share;
                }
                remaining = 0;
            }
            (double start, double extraGap) = justifyContent switch
            {
                "center" => (remaining / 2, 0.0),
                "flex-end" or "end" => (remaining, 0.0),
                "space-between" => line.Count > 1 ? (0.0, remaining / (line.Count - 1)) : (0.0, 0.0),
                "space-around" => line.Count > 0 ? (remaining / line.Count / 2, remaining / line.Count) : (0.0, 0.0),
                "space-evenly" => (remaining / (line.Count + 1), remaining / (line.Count + 1)),
                _ => (0.0, 0.0)
            };
            double cursor = start;
            for (int i = 0; i < line.Count; i++)
            {
                cursor += effMarginStart[i];
                placements.Add(new(line[i].Id, lineIndex, cursor, sizes[i]));
                cursor += sizes[i] + effMarginEnd[i] + gap + extraGap;
            }
        }
        return new(placements, lines.Count);
    }

    /// <summary>Parses the flex shorthand: "1", "1 0", "0 0 100px", "1 1 auto". Basis is returned as a raw string (auto when absent).</summary>
    public static (double Grow, double Shrink, string Basis) ParseShorthand(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var parts = source.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) throw new FormatException("Empty flex shorthand.");
        if (parts[0] == "none") return (0, 0, "auto");
        if (parts[0] == "auto") return (1, 1, "auto");
        if (parts[0] == "initial") return (0, 1, "auto");
        double grow = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        double shrink = 1; string basis = "0%";
        if (parts.Length >= 2)
        {
            if (double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var second)) { shrink = second; if (parts.Length >= 3) basis = parts[2]; }
            else basis = parts[1];
        }
        return (grow, shrink, basis);
    }
}
