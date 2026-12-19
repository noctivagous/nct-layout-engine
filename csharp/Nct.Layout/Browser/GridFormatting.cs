namespace Nct.Layout.Browser;

public enum GridTrackKind { Fixed, Percent, Fraction, Auto, MinContent, MaxContent, MinMax }

/// <summary>One track of a grid template. For a MinMax track, Kind
/// is MinMax and the two ends live in MinKind/MinValue and
/// MaxKind/MaxValue; for every other kind, Value carries the
/// track's own measure (a length, a percentage number, or a
/// fraction factor).</summary>
public readonly record struct GridTrack(GridTrackKind Kind, double Value = 0, GridTrackKind MinKind = GridTrackKind.Fixed, double MinValue = 0, GridTrackKind MaxKind = GridTrackKind.Fixed, double MaxValue = 0);

/// <summary>
/// Grid track sizing for explicit templates: fixed, percentage,
/// auto and content-sized tracks, fr tracks sharing what
/// remains, and minmax() tracks that fit their content between
/// their two ends and then grow toward their growth limit with
/// the free space; when the caller allows it, the free space
/// the fraction step leaves is then stretched equally into the
/// tracks whose growth limit is automatic (the algorithm's
/// stretch-auto-tracks step). Template parsing is parenthesis-aware and
/// covers repeat() with a numeric count, minmax(), min-content
/// and max-content; named lines are collected alongside the tracks
/// (ParseTemplateLines) and line-name placement resolves against
/// them; repeat(auto-fill / auto-fit) resolves its repetition
/// count from the available size the caller passes (T4 usa-gov:
/// repeat(auto-fit,minmax(275px,1fr)) fell back to one column and
/// stacked every card vertically, +2126px). Two bounds keep untrusted CSS from forcing
/// unbounded work: repeat() cannot nest (the grammar admits no
/// repeat() inside a repeat() body, and Chrome drops such a
/// declaration), and a template may expand to at most
/// MaxExpandedTracks tracks in total -- a larger expansion
/// raises FormatException and the caller falls back as it does
/// for any unreadable template. Chrome sizes repeated tracks
/// lazily and honours counts far beyond the bound, so past it
/// NCT diverges by design: the bound is a robustness limit, not
/// a behaviour match (measured: Chrome exact at 10,000,000
/// tracks and at a 2,147,483,647 count; NCT exact through the
/// bound).
/// </summary>
public static class GridFormatting
{
    /// <summary>The most tracks a single template (one axis of
    /// one grid) may expand to. At 48 bytes a track the list
    /// stays under ~50 MB, and the sizing arrays stay of the
    /// same order; a hostile repeat count can no longer force
    /// an allocation past it.</summary>
    internal const int MaxExpandedTracks = 1_000_000;

    public static IReadOnlyList<GridTrack> ParseTemplate(string source) =>
        ParseTemplate(source, new CssLengthContext(16, 16, null, 0, 0));

    /// <summary>Parses a template resolving font- and
    /// viewport-relative lengths against the given context
    /// (section 200): the context-free overload above resolves
    /// them against a hard-coded 16px font and a zero viewport,
    /// which read a 10em track at 160px whatever the grid's
    /// font size; layout passes the grid container's own
    /// context.</summary>
    public static IReadOnlyList<GridTrack> ParseTemplate(string source, CssLengthContext context)
        => ParseTemplateLines(source, context).Tracks;

    /// <summary>Parses a template and also returns its named lines:
    /// LineNames[k] holds the names of line k (0-based; there is one
    /// more line than there are tracks). A bracket group attaches its
    /// names to the line at its position; a repeat() body's first
    /// line names merge into the junction line on every iteration,
    /// as the spec's repetition of the name lists reads. Named-line
    /// placement (grid-column: content-start and friends) resolves
    /// against this table (render-fixes batch 2, clusters I5/J4 --
    /// before this, bracket groups were skipped and items naming
    /// lines could only auto-place). HasAutoFit reports whether any
    /// repeat() used the auto-fit keyword, so the caller can
    /// collapse the tracks no item occupies (auto-fill keeps them);
    /// autoAvailable/autoGap size the repetition count (below), and
    /// an indefinite axis resolves every auto repetition to one
    /// track.</summary>
    public static (IReadOnlyList<GridTrack> Tracks, IReadOnlyList<IReadOnlyList<string>> LineNames, bool HasAutoFit) ParseTemplateLines(string source, CssLengthContext context, double autoAvailable = double.PositiveInfinity, double autoGap = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        var builder = new TemplateBuilder();
        bool hasAutoFit = false;
        foreach (var token in CssShorthand.Tokenize(source))
            ExpandToken(token, builder, insideRepeat: false, context, autoAvailable, autoGap, ref hasAutoFit);
        if (builder.Tracks.Count == 0) throw new FormatException("Empty grid template.");
        return (builder.Tracks, builder.Lines, hasAutoFit);
    }

    /// <summary>Accumulates tracks and the line-name lists around
    /// them: Lines always holds one more entry than Tracks, and a
    /// bracket group appends its names to the current last line.</summary>
    private sealed class TemplateBuilder
    {
        public List<GridTrack> Tracks { get; } = [];
        public List<IReadOnlyList<string>> Lines { get; } = [new List<string>()];
        public void AddNames(IEnumerable<string> names)
        {
            var current = (List<string>)Lines[^1];
            current.AddRange(names);
        }
        public void AddTrack(GridTrack track)
        {
            Tracks.Add(track);
            Lines.Add(new List<string>());
        }
    }

    private static void ExpandToken(string token, TemplateBuilder builder, bool insideRepeat, CssLengthContext context, double autoAvailable, double autoGap, ref bool hasAutoFit)
    {
        if (token.StartsWith('[') && token.EndsWith(']'))
        {
            builder.AddNames(token[1..^1].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
            return;
        }
        if (token == "none") return;
        if (token.StartsWith("repeat(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(')'))
        {
            if (insideRepeat)
                throw new FormatException($"repeat() cannot be nested in a grid template: '{token}'.");
            var inner = token[7..^1];
            int comma = TopLevelComma(inner);
            if (comma < 0)
                throw new FormatException($"Unsupported repeat() in grid template: '{token}'.");
            var countRaw = inner[..comma].Trim();
            bool autoFit = countRaw.Equals("auto-fit", StringComparison.OrdinalIgnoreCase);
            bool autoFill = !autoFit && countRaw.Equals("auto-fill", StringComparison.OrdinalIgnoreCase);
            int count = 0;
            if (!autoFit && !autoFill && (!int.TryParse(countRaw, out count) || count < 1))
                throw new FormatException($"Unsupported repeat() in grid template: '{token}'.");
            var body = new TemplateBuilder();
            foreach (var bodyToken in CssShorthand.Tokenize(inner[(comma + 1)..].Trim())) ExpandToken(bodyToken, body, insideRepeat: true, context, autoAvailable, autoGap, ref hasAutoFit);
            if (autoFit || autoFill)
            {
                count = AutoRepeatCount(body.Tracks, context, autoAvailable, autoGap, token);
                if (autoFit) hasAutoFit = true;
            }
            if ((long)body.Tracks.Count * count > MaxExpandedTracks - builder.Tracks.Count)
                throw new FormatException($"repeat() would expand a grid template past {MaxExpandedTracks} tracks: '{token}'.");
            for (int i = 0; i < count; i++)
            {
                builder.AddNames(body.Lines[0]);
                for (int t = 0; t < body.Tracks.Count; t++)
                {
                    builder.AddTrack(body.Tracks[t]);
                    builder.AddNames(body.Lines[t + 1]);
                }
            }
            return;
        }
        if (builder.Tracks.Count >= MaxExpandedTracks)
            throw new FormatException($"A grid template may expand to at most {MaxExpandedTracks} tracks.");
        builder.AddTrack(ParseSingle(token, context));
    }

    /// <summary>Resolves an auto-fill/auto-fit repetition count
    /// from the axis's available size (CSS Grid 7.2.3.2): the
    /// largest count whose minima plus gaps still fit, at least
    /// one; an indefinite axis resolves to one track. Only
    /// definite minima count (fixed, percentage with a base, a
    /// minmax() with a definite min end): an auto, content-sized
    /// or fraction minimum, or a zero total minimum, throws, and
    /// the caller falls back exactly as it does for any other
    /// unreadable template -- the old single-column fallback is
    /// preserved for those shapes. A multi-track body sums its
    /// minima (over-counting against sibling fixed tracks is
    /// self-correcting: auto-fit collapses the surplus empties,
    /// auto-fill keeps them at their fr share).</summary>
    private static int AutoRepeatCount(IReadOnlyList<GridTrack> body, CssLengthContext context, double available, double gap, string token)
    {
        double minSum = 0;
        foreach (var track in body) minSum += TrackMinimum(track, context, token);
        if (!double.IsFinite(available)) return 1;
        double unit = minSum + gap;
        if (!(unit > 0))
            throw new FormatException($"repeat(auto-fill/auto-fit, ...) needs a positive track minimum in this slice (got {minSum}px): '{token}'.");
        long raw = (long)Math.Floor((available + gap) / unit);
        if (raw > MaxExpandedTracks) return MaxExpandedTracks + 1;
        return (int)Math.Max(1, raw);
    }

    private static double TrackMinimum(GridTrack track, CssLengthContext context, string token) => track.Kind switch
    {
        GridTrackKind.Fixed => track.Value,
        GridTrackKind.Percent => context.PercentBase is { } basis ? track.Value / 100 * basis
            : throw new FormatException($"repeat(auto-fill/auto-fit, ...) cannot resolve a percentage minimum without a base: '{token}'."),
        GridTrackKind.MinMax => TrackEndMinimum(track.MinKind, track.MinValue, context, token),
        _ => throw new FormatException($"repeat(auto-fill/auto-fit, ...) needs definite track minimums in this slice: '{token}'."),
    };

    private static double TrackEndMinimum(GridTrackKind kind, double value, CssLengthContext context, string token) => kind switch
    {
        GridTrackKind.Fixed => value,
        GridTrackKind.Percent => context.PercentBase is { } basis ? value / 100 * basis
            : throw new FormatException($"repeat(auto-fill/auto-fit, ...) cannot resolve a percentage minimum without a base: '{token}'."),
        _ => throw new FormatException($"repeat(auto-fill/auto-fit, ...) needs a definite minimum end in this slice: '{token}'."),
    };

    private static int TopLevelComma(string value)
    {
        int depth = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '(') depth++;
            else if (value[i] == ')') depth--;
            else if (value[i] == ',' && depth == 0) return i;
        }
        return -1;
    }

    private static GridTrack ParseSingle(string token, CssLengthContext context)
    {
        if (token == "auto") return new(GridTrackKind.Auto);
        if (token == "min-content") return new(GridTrackKind.MinContent);
        if (token == "max-content") return new(GridTrackKind.MaxContent);
        if (token.StartsWith("minmax(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(')'))
        {
            var inner = token[7..^1];
            int comma = TopLevelComma(inner);
            if (comma < 0) throw new FormatException($"minmax() needs two ends: '{token}'.");
            var (minKind, minValue) = ParseEnd(inner[..comma].Trim(), isMin: true, context);
            var (maxKind, maxValue) = ParseEnd(inner[(comma + 1)..].Trim(), isMin: false, context);
            return new(GridTrackKind.MinMax, 0, minKind, minValue, maxKind, maxValue);
        }
        if (token.EndsWith("fr", StringComparison.OrdinalIgnoreCase))
            return new(GridTrackKind.Fraction, CssLength.Parse(token[..^2] + "px").Value);
        if (IsMathFunction(token))
            return new(GridTrackKind.Fixed, ResolveMathTrack(token, context));
        var length = CssLength.Parse(token);
        return length.Unit == CssLengthUnit.Percent
            ? new(GridTrackKind.Percent, length.Value)
            : new(GridTrackKind.Fixed, length.Resolve(context) ?? 0);
    }

    /// <summary>True for a calc()/min()/max()/round()/clamp() track
    /// size. CssCalc already evaluates all five (including nesting, e.g.
    /// MDN's `max(1rem, calc(50vw - 720px + 1rem))` first track,
    /// which plain CssLength.Parse rejects -- and one rejected
    /// track drops the whole template to the fallback).</summary>
    private static bool IsMathFunction(string token) =>
        token.StartsWith("calc(", StringComparison.OrdinalIgnoreCase)
        || token.StartsWith("min(", StringComparison.OrdinalIgnoreCase)
        || token.StartsWith("max(", StringComparison.OrdinalIgnoreCase)
        || token.StartsWith("round(", StringComparison.OrdinalIgnoreCase)
        || token.StartsWith("clamp(", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolves a math-function track size to a fixed
    /// length. A value that cannot resolve without a percentage
    /// basis the track model cannot carry (a calc() mixing % with
    /// lengths has no GridTrackKind) throws, preserving the
    /// caller's template-fallback behaviour for that shape.</summary>
    private static double ResolveMathTrack(string token, CssLengthContext context) =>
        CssCalc.Parse(token).ResolveLength(context)
        ?? throw new FormatException($"Grid track size '{token}' does not resolve to a fixed length.");

    private static (GridTrackKind Kind, double Value) ParseEnd(string token, bool isMin, CssLengthContext context)
    {
        if (token == "auto") return (GridTrackKind.Auto, 0);
        if (token == "min-content") return (GridTrackKind.MinContent, 0);
        if (token == "max-content") return (GridTrackKind.MaxContent, 0);
        if (token.EndsWith("fr", StringComparison.OrdinalIgnoreCase))
        {
            // A fraction is a valid MAX end only: the min end's
            // grammar (section 200) admits no <flex>, so
            // minmax(1fr, ...) is invalid grammar and the whole
            // template is rejected -- the caller falls back as
            // for any unreadable template (Chrome drops the
            // declaration; the items stack in one column). The
            // earlier reading silently mapped the fr min to 0.
            if (isMin) throw new FormatException($"A minmax() minimum cannot be a fraction: '{token}'.");
            return (GridTrackKind.Fraction, CssLength.Parse(token[..^2] + "px").Value);
        }
        if (IsMathFunction(token))
            return (GridTrackKind.Fixed, ResolveMathTrack(token, context));
        var length = CssLength.Parse(token);
        return length.Unit == CssLengthUnit.Percent
            ? (GridTrackKind.Percent, length.Value)
            : (GridTrackKind.Fixed, length.Resolve(context) ?? 0);
    }

    /// <summary>The original single-measure resolver, kept for
    /// existing callers: the auto measure serves both content
    /// ends.</summary>
    public static double[] ResolveTracks(IReadOnlyList<GridTrack> tracks, double available, double gap, Func<int, double> autoSize)
        => ResolveTracks(tracks, available, gap, i => (autoSize(i), autoSize(i)));

    public static double[] ResolveTracks(IReadOnlyList<GridTrack> tracks, double available, double gap, Func<int, double> autoSize, bool stretchAuto)
        => ResolveTracks(tracks, available, gap, i => (autoSize(i), autoSize(i)), stretchAuto);

    /// <summary>Resolve track sizes against an available size
    /// (pass PositiveInfinity for an indefinite axis: fraction
    /// and percentage tracks then size to their content). Each
    /// track first takes its base size -- fixed and percentage
    /// tracks their value, content tracks their measure, a
    /// minmax track its content fitted between its ends -- then
    /// minmax tracks grow toward their growth limits with the
    /// free space, and fraction tracks share what remains,
    /// floored at their minmax min end.</summary>
    public static double[] ResolveTracks(IReadOnlyList<GridTrack> tracks, double available, double gap, Func<int, (double Min, double Max)> measure)
        => ResolveTracks(tracks, available, gap, measure, stretchAuto: true);

    /// <summary>As above, with the stretch-auto-tracks step
    /// gated by the caller: the step runs only when the grid
    /// container's content alignment for the axis is normal (the
    /// initial value) or stretch -- any other value takes the
    /// free space for alignment instead, and the auto tracks
    /// stay at their content size (Chrome-measured, section
    /// 249).</summary>
    public static double[] ResolveTracks(IReadOnlyList<GridTrack> tracks, double available, double gap, Func<int, (double Min, double Max)> measure, bool stretchAuto)
    {
        ArgumentNullException.ThrowIfNull(tracks); ArgumentNullException.ThrowIfNull(measure);
        int n = tracks.Count;
        var sizes = new double[n];
        var limits = new double[n];
        var fractionBase = new double[n];
        var isFraction = new bool[n];
        bool indefinite = !double.IsFinite(available);
        double End(GridTrackKind kind, double value, int i, bool isMin) => kind switch
        {
            GridTrackKind.Fixed => value,
            GridTrackKind.Percent => indefinite ? measure(i).Max : value / 100 * available,
            GridTrackKind.MinContent => measure(i).Min,
            GridTrackKind.MaxContent => measure(i).Max,
            GridTrackKind.Auto => isMin ? measure(i).Min : measure(i).Max,
            _ => 0,
        };
        double used = gap * Math.Max(0, n - 1);
        for (int i = 0; i < n; i++)
        {
            var t = tracks[i];
            if (t.Kind == GridTrackKind.Fraction) { isFraction[i] = true; limits[i] = double.PositiveInfinity; continue; }
            if (t.Kind == GridTrackKind.MinMax)
            {
                double minR = End(t.MinKind, t.MinValue, i, true);
                if (t.MaxKind == GridTrackKind.Fraction)
                {
                    fractionBase[i] = minR; sizes[i] = minR; isFraction[i] = true; limits[i] = double.PositiveInfinity; used += minR; continue;
                }
                double maxR = End(t.MaxKind, t.MaxValue, i, false);
                double limit = Math.Max(minR, maxR);
                sizes[i] = Math.Clamp(measure(i).Max, minR, limit);
                limits[i] = limit;
                used += sizes[i];
                continue;
            }
            double v = End(t.Kind, t.Value, i, false);
            sizes[i] = v; limits[i] = v; used += v;
        }
        if (!indefinite)
        {
            // Maximize: grow the tracks that have a growth limit
            // above their size toward those limits with the free
            // space, shared equally, before fractions divide what
            // remains. Fraction tracks take no part: they are
            // sized by the fraction step alone, so growing one
            // here would consume the very space that step then
            // divides out from under it.
            double free = available - used;
            while (free > 0.01)
            {
                int growable = 0;
                for (int i = 0; i < n; i++) if (!isFraction[i] && sizes[i] < limits[i] - 0.001) growable++;
                if (growable == 0) break;
                double share = free / growable;
                bool progressed = false;
                for (int i = 0; i < n; i++)
                {
                    if (isFraction[i] || sizes[i] >= limits[i] - 0.001) continue;
                    double grow = Math.Min(share, limits[i] - sizes[i]);
                    if (grow > 0) { sizes[i] += grow; free -= grow; progressed = true; }
                }
                if (!progressed) break;
            }
            // Find the size of an fr (section 200): the space
            // the flexible tracks share is what remains after
            // the NON-flexible tracks and the gaps -- a flexible
            // track's own base does not subtract from it (the
            // earlier step subtracted the bases, reading
            // minmax(100px,1fr) 1fr in 300px as 100/100 where
            // Chrome reads 150/150). Each flexible track takes
            // the larger of its base and factor x the fr size;
            // a track whose base exceeds its share freezes at
            // its base, leaves the pool, and the fr size is
            // recomputed over what remains (freezing:
            // minmax(200px,1fr) 1fr in 300px is 200/100).
            double Factor(int i) => tracks[i].Kind == GridTrackKind.Fraction ? tracks[i].Value : tracks[i].MaxValue;
            double leftover = available - gap * Math.Max(0, n - 1);
            for (int i = 0; i < n; i++) if (!isFraction[i]) leftover -= sizes[i];
            var frozen = new bool[n];
            while (true)
            {
                double totalFr = 0;
                for (int i = 0; i < n; i++) if (isFraction[i] && !frozen[i]) totalFr += Factor(i);
                if (totalFr <= 0) break;
                if (leftover <= 0)
                {
                    for (int i = 0; i < n; i++) if (isFraction[i] && !frozen[i]) { sizes[i] = fractionBase[i]; frozen[i] = true; }
                    break;
                }
                double frSize = leftover / totalFr;
                bool frozeAny = false;
                for (int i = 0; i < n; i++)
                {
                    if (!isFraction[i] || frozen[i]) continue;
                    if (fractionBase[i] > frSize * Factor(i) + 1e-9)
                    {
                        sizes[i] = fractionBase[i];
                        leftover -= fractionBase[i];
                        frozen[i] = true;
                        frozeAny = true;
                    }
                }
                if (!frozeAny)
                {
                    for (int i = 0; i < n; i++) if (isFraction[i] && !frozen[i]) sizes[i] = Math.Max(fractionBase[i], frSize * Factor(i));
                    break;
                }
            }
            // Stretch auto tracks (the algorithm's final step):
            // the free space the steps above leave -- fractions
            // consume what they are owed first, so with a
            // fraction track present nothing is left -- is
            // distributed equally among the tracks whose growth
            // limit is automatic: a plain auto track, or a
            // minmax() whose max end is auto. A max-content
            // track's limit is its content and does not stretch
            // (Chrome-measured, section 249: 100px auto auto in
            // 600px reads 100/250/250; max-content auto reads
            // 50/550).
            if (stretchAuto)
            {
                double remaining = available - gap * Math.Max(0, n - 1);
                for (int i = 0; i < n; i++) remaining -= sizes[i];
                if (remaining > 0.01)
                {
                    int stretchable = 0;
                    for (int i = 0; i < n; i++)
                        if (tracks[i].Kind == GridTrackKind.Auto || (tracks[i].Kind == GridTrackKind.MinMax && tracks[i].MaxKind == GridTrackKind.Auto))
                            stretchable++;
                    if (stretchable > 0)
                    {
                        double share = remaining / stretchable;
                        for (int i = 0; i < n; i++)
                            if (tracks[i].Kind == GridTrackKind.Auto || (tracks[i].Kind == GridTrackKind.MinMax && tracks[i].MaxKind == GridTrackKind.Auto))
                                sizes[i] += share;
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                if (tracks[i].Kind == GridTrackKind.Fraction) sizes[i] = measure(i).Max;
                else if (tracks[i].Kind == GridTrackKind.MinMax && tracks[i].MaxKind == GridTrackKind.Fraction)
                    sizes[i] = Math.Max(fractionBase[i], measure(i).Max);
            }
        }
        return sizes;
    }
}
