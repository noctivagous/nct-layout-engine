namespace Nct.Layout.Browser;

public enum GridTrackKind { Fixed, Percent, Fraction, Auto }
public readonly record struct GridTrack(GridTrackKind Kind, double Value = 0);

/// <summary>
/// Grid track sizing for explicit templates: fixed, percentage, auto (sized by the
/// caller's per-track content measure) and fr tracks sharing what remains.
/// Template parsing covers single track sizes only — repeat(), minmax() and named
/// lines are not implemented and raise FormatException.
/// </summary>
public static class GridFormatting
{
    public static IReadOnlyList<GridTrack> ParseTemplate(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new List<GridTrack>();
        foreach (var token in source.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "auto") { result.Add(new(GridTrackKind.Auto)); continue; }
            if (token.EndsWith("fr", StringComparison.OrdinalIgnoreCase))
            {
                var value = CssLength.Parse(token[..^2] + "px").Value;
                result.Add(new(GridTrackKind.Fraction, value)); continue;
            }
            var length = CssLength.Parse(token);
            result.Add(length.Unit == CssLengthUnit.Percent ? new(GridTrackKind.Percent, length.Value) : new(GridTrackKind.Fixed, length.Resolve(new(16, 16, null, 0, 0)) ?? 0));
        }
        if (result.Count == 0) throw new FormatException("Empty grid template.");
        return result;
    }

    public static double[] ResolveTracks(IReadOnlyList<GridTrack> tracks, double available, double gap, Func<int, double> autoSize)
    {
        ArgumentNullException.ThrowIfNull(tracks); ArgumentNullException.ThrowIfNull(autoSize);
        var sizes = new double[tracks.Count];
        double used = gap * Math.Max(0, tracks.Count - 1), fractions = 0;
        for (int i = 0; i < tracks.Count; i++)
        {
            switch (tracks[i].Kind)
            {
                case GridTrackKind.Fixed: sizes[i] = tracks[i].Value; used += sizes[i]; break;
                case GridTrackKind.Percent: sizes[i] = tracks[i].Value / 100 * available; used += sizes[i]; break;
                case GridTrackKind.Auto: sizes[i] = Math.Max(0, autoSize(i)); used += sizes[i]; break;
                case GridTrackKind.Fraction: fractions += tracks[i].Value; break;
            }
        }
        double remaining = Math.Max(0, available - used);
        for (int i = 0; i < tracks.Count; i++)
            if (tracks[i].Kind == GridTrackKind.Fraction) sizes[i] = fractions > 0 ? remaining * tracks[i].Value / fractions : 0;
        return sizes;
    }
}
