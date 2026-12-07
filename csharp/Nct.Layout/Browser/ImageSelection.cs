using System.Globalization;

namespace Nct.Layout.Browser;

/// <summary>
/// The single authority for image source selection: which
/// &lt;source&gt; of a &lt;picture&gt; (if any) supplies an
/// &lt;img&gt;'s image, and which srcset candidate within it loads
/// (HTML's "update the image data" in the shape this engine
/// needs). The cascade consults SelectSource for the img's
/// dimension hints and the host consults SelectImageUrl for the
/// file to fetch -- one selection, two consumers. Before this
/// consolidation the cascade mirrored selection on the two inputs
/// it could see (the media condition and srcset presence) while
/// the host additionally weighed the source's type and candidate
/// validity, so for a source the host would pass over -- an
/// unsupported type, a srcset with no valid candidate -- the
/// hints still came from that source: the box was sized for an
/// image that never loads (simple-first geometry stage, block
/// step 7 item 4; Checks section 217).
///
/// The rules: the first &lt;source&gt; in a &lt;picture&gt; whose
/// media matches, whose type is a supported image type, and whose
/// srcset yields at least one valid candidate wins; otherwise the
/// img's own srcset; otherwise its src. Within a srcset, width
/// candidates are chosen against the sizes-derived source size
/// and density candidates against the target density -- in both
/// cases the smallest candidate that meets the need, else the
/// largest available. A source whose srcset yields no valid
/// candidate is passed over (the next source, or the img itself,
/// gets its turn).
/// </summary>
public static class ImageSelection
{
    /// <summary>The density the selection aims at. The app renders
    /// 1:1 today (every capture this programme made is DSF 1); a
    /// future device-scale factor belongs here.</summary>
    private const double TargetDensity = 1.0;

    private static readonly HashSet<string> SupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/gif", "image/webp", "image/avif",
        "image/svg+xml", "image/bmp", "image/x-icon", "image/vnd.microsoft.icon", "image/apng"
    };

    /// <summary>The &lt;source&gt; element that supplies the img's
    /// image, or null when no source wins (the img's own srcset or
    /// src supplies it). This is the selection the dimension hints
    /// follow: a winning source carrying either dimension attribute
    /// displaces the img's pair wholesale (section 179).</summary>
    public static BrowserDocument.Node? SelectSource(BrowserDocument.Node img, CssMediaContext media)
    {
        if (img.Parent is { } parent && string.Equals(parent.Name, "picture", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var child in parent.Children)
            {
                if (child.Id == img.Id) break;
                if (child.Kind != BrowserNodeKind.Element || !string.Equals(child.Name, "source", StringComparison.OrdinalIgnoreCase)) continue;
                if (child.GetAttribute("media") is { Length: > 0 } mediaAttr && !MediaMatches(mediaAttr, media)) continue;
                if (child.GetAttribute("type") is { Length: > 0 } type && !SupportedTypes.Contains(type.Split(';')[0].Trim())) continue;
                if (child.GetAttribute("srcset") is { Length: > 0 } sourceSrcset
                    && SelectFromSrcset(sourceSrcset, child.GetAttribute("sizes") ?? img.GetAttribute("sizes"), media) is not null)
                    return child;
            }
        }
        return null;
    }

    /// <summary>The URL the img loads: the winning source's chosen
    /// candidate, else the img's own srcset's chosen candidate,
    /// else its src.</summary>
    public static string? SelectImageUrl(BrowserDocument.Node img, CssMediaContext media)
    {
        if (SelectSource(img, media) is { } source
            && source.GetAttribute("srcset") is { Length: > 0 } winningSrcset
            && SelectFromSrcset(winningSrcset, source.GetAttribute("sizes") ?? img.GetAttribute("sizes"), media) is { } fromSource)
            return fromSource;
        if (img.GetAttribute("srcset") is { Length: > 0 } srcset
            && SelectFromSrcset(srcset, img.GetAttribute("sizes"), media) is { } own)
            return own;
        return img.GetAttribute("src") is { Length: > 0 } src ? src : null;
    }

    private static bool MediaMatches(string mediaAttr, CssMediaContext media) =>
        CssStylesheetParser.TryParseMediaCondition(mediaAttr) is { } condition
        && media.Matches(condition);

    private static string? SelectFromSrcset(string srcset, string? sizes, CssMediaContext media)
    {
        var candidates = ParseSrcset(srcset);
        if (candidates.Count == 0) return null;
        if (candidates[0].Width is not null)
        {
            double needed = SourceSizePx(sizes, media) * TargetDensity;
            var ordered = candidates.OrderBy(c => c.Width!.Value).ToList();
            return (ordered.FirstOrDefault(c => c.Width!.Value >= needed) ?? ordered[^1]).Url;
        }
        var byDensity = candidates.Select(c => (Candidate: c, Density: c.Density ?? 1.0)).OrderBy(x => x.Density).ToList();
        foreach (var entry in byDensity)
            if (entry.Density >= TargetDensity) return entry.Candidate.Url;
        return byDensity[^1].Candidate.Url;
    }

    /// <summary>The layout size a width-descriptor srcset is chosen
    /// against: the sizes list's first matching item's length, its
    /// bare default length, or 100vw when there is no usable sizes.</summary>
    private static double SourceSizePx(string? sizes, CssMediaContext media)
    {
        if (!string.IsNullOrWhiteSpace(sizes))
        {
            foreach (var rawItem in sizes.Split(','))
            {
                var item = rawItem.Trim();
                if (item.Length == 0) continue;
                int lastSpace = item.LastIndexOf(' ');
                if (lastSpace < 0)
                {
                    // A bare length: the default (valid only as the
                    // last item, but an early one ends the list in
                    // practice -- use it).
                    if (TrySizeLength(item, media) is { } bare) return bare;
                    continue;
                }
                var condition = item[..lastSpace].Trim();
                var lengthToken = item[(lastSpace + 1)..].Trim();
                if (MediaMatches(condition, media)
                    && TrySizeLength(lengthToken, media) is { } matched)
                    return matched;
            }
        }
        return media.ViewportWidth;
    }

    private static double? TrySizeLength(string token, CssMediaContext media) =>
        CssCalc.TryParse(token, out var calc)
            ? calc.ResolveLength(new CssLengthContext(16, 16, media.ViewportWidth, media.ViewportWidth, media.ViewportHeight))
            : null;

    private sealed record Candidate(string Url, int? Width, double? Density);

    /// <summary>Parses a srcset attribute into candidates. Follows
    /// the standard's tokenizer shape: a URL runs to the next
    /// whitespace (so data: URLs keep their commas), a URL token
    /// ending in commas has no descriptors, and descriptors run to
    /// the next comma. A candidate with an unknown or repeated
    /// descriptor, a non-positive width/density, or an h descriptor
    /// without a w is dropped; when any surviving candidate carries
    /// a width, candidates without one are dropped with it (a
    /// srcset does not mix descriptor kinds).</summary>
    private static List<Candidate> ParseSrcset(string srcset)
    {
        var result = new List<Candidate>();
        int i = 0, n = srcset.Length;
        while (true)
        {
            while (i < n && (char.IsWhiteSpace(srcset[i]) || srcset[i] == ',')) i++;
            if (i >= n) break;
            int urlStart = i;
            while (i < n && !char.IsWhiteSpace(srcset[i])) i++;
            var rawUrl = srcset[urlStart..i];
            bool urlEndedWithComma = rawUrl.EndsWith(',');
            var url = rawUrl.TrimEnd(',');
            if (url.Length == 0) continue;
            int? width = null;
            double? density = null;
            bool hasHeight = false, valid = true;
            if (!urlEndedWithComma)
            {
                while (true)
                {
                    while (i < n && char.IsWhiteSpace(srcset[i])) i++;
                    if (i >= n || srcset[i] == ',') break;
                    int dStart = i;
                    while (i < n && !char.IsWhiteSpace(srcset[i]) && srcset[i] != ',') i++;
                    var d = srcset[dStart..i];
                    if (d.Length < 2) { valid = false; continue; }
                    var numberPart = d[..^1];
                    switch (d[^1])
                    {
                        case 'w':
                            if (width is null && int.TryParse(numberPart, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w > 0) width = w;
                            else valid = false;
                            break;
                        case 'x':
                            if (density is null && double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x > 0) density = x;
                            else valid = false;
                            break;
                        case 'h':
                            if (int.TryParse(numberPart, NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h > 0) hasHeight = true;
                            else valid = false;
                            break;
                        default: valid = false; break;
                    }
                }
            }
            if (i < n && srcset[i] == ',') i++;
            if (!valid || hasHeight && width is null) continue;
            result.Add(new(url, width, density));
        }
        if (result.Any(c => c.Width is not null)) result.RemoveAll(c => c.Width is null);
        return result;
    }
}
