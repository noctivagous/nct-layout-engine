using System.Globalization;

namespace Nct.Layout.Browser;

public enum CssLengthUnit { Px, Em, Rem, Percent, Vw, Vh, Ch, Pt, Pc }

/// <summary>Font and viewport context a CSS length resolves against. PercentBase is null when percentages are unresolvable.</summary>
/// <summary>The bases a length resolves against. ChSize is the advance
/// of "0" in the element's font (the ch unit); contexts built without
/// font measurement carry 0, and a ch length then resolves to null —
/// the property is treated as unset rather than mis-sized.</summary>
public readonly record struct CssLengthContext(double FontSize, double RootFontSize, double? PercentBase, double ViewportWidth, double ViewportHeight, double ChSize = 0);

/// <summary>A CSS length in one of the prototype units. Unitless zero is accepted; other unitless values are rejected.</summary>
public readonly record struct CssLength(double Value, CssLengthUnit Unit)
{
    public static CssLength Zero => new(0, CssLengthUnit.Px);
    public static CssLength Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
        (string suffix, CssLengthUnit unit)[] units = [("%", CssLengthUnit.Percent), ("px", CssLengthUnit.Px), ("rem", CssLengthUnit.Rem), ("em", CssLengthUnit.Em), ("vw", CssLengthUnit.Vw), ("vh", CssLengthUnit.Vh), ("ch", CssLengthUnit.Ch), ("pt", CssLengthUnit.Pt), ("pc", CssLengthUnit.Pc)];
        foreach (var (suffix, unit) in units)
            if (source.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(source[..^suffix.Length], NumberStyles.Float, CultureInfo.InvariantCulture, out var suffixed)) return new(suffixed, unit);
                throw new FormatException($"Invalid CSS length '{source}'.");
            }
        if (double.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out var bare) && bare == 0) return Zero;
        throw new FormatException($"Invalid or unsupported CSS length '{source}'.");
    }
    public static bool TryParse(string source, out CssLength length)
    {
        try { length = Parse(source); return true; }
        catch (FormatException) { length = Zero; return false; }
    }
    public double? Resolve(CssLengthContext context) => Unit switch
    {
        CssLengthUnit.Px => Value,
        CssLengthUnit.Em => Value * context.FontSize,
        CssLengthUnit.Rem => Value * context.RootFontSize,
        CssLengthUnit.Percent => context.PercentBase is { } basis ? Value / 100 * basis : null,
        CssLengthUnit.Vw => Value / 100 * context.ViewportWidth,
        CssLengthUnit.Vh => Value / 100 * context.ViewportHeight,
        CssLengthUnit.Ch => context.ChSize > 0 ? Value * context.ChSize : null,
        CssLengthUnit.Pt => Value * 96.0 / 72.0,
        CssLengthUnit.Pc => Value * 16.0,
        _ => null
    };
}

/// <summary>Resolves a font-size value to pixels: a length (em/% against
/// the parent size, root 16) or a keyword. The absolute keywords use the
/// browser table anchored at medium = 16px; smaller/larger step relative
/// to the parent by the 1.2 factor browsers apply off the table. Returns
/// null for a value that does not resolve, leaving the caller to inherit.</summary>
public static class CssFontSize
{
    public static double? Resolve(string raw, double parentPx, double viewportWidth, double viewportHeight)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "xx-small": return 9;
            case "x-small": return 10;
            case "small": return 13;
            case "medium": return 16;
            case "large": return 18;
            case "x-large": return 24;
            case "xx-large": return 32;
            case "xxx-large": return 48;
            case "smaller": return parentPx / 1.2;
            case "larger": return parentPx * 1.2;
        }
        try { return CssLength.Parse(raw).Resolve(new(parentPx, 16, parentPx, viewportWidth, viewportHeight)); }
        catch (FormatException) { return null; }
    }
}

/// <summary>Four edge values in CSS order: top, right, bottom, left.</summary>
public readonly record struct CssEdges<T>(T Top, T Right, T Bottom, T Left)
{
    public static CssEdges<T> All(T value) => new(value, value, value, value);
}

/// <summary>CSS shorthand expansion for margin/padding-style edge lists.</summary>
public static class CssShorthand
{
    public static CssEdges<CssLength> ExpandEdges(IReadOnlyList<CssLength> values) => values.Count switch
    {
        1 => CssEdges<CssLength>.All(values[0]),
        2 => new(values[0], values[1], values[0], values[1]),
        3 => new(values[0], values[1], values[2], values[1]),
        4 => new(values[0], values[1], values[2], values[3]),
        _ => throw new FormatException("Edge shorthand takes one to four values.")
    };
    public static CssEdges<CssLength> ParseEdges(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ExpandEdges(source.Split([' ', '\t', '\r', '\n', '\f'], StringSplitOptions.RemoveEmptyEntries).Select(CssLength.Parse).ToArray());
    }

    /// <summary>Expands an edge shorthand (margin, padding) into its
    /// four longhands as strings, in the same 1-to-4-value pattern as
    /// ExpandEdges. An invalid token count expands to nothing.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandEdgeShorthand(string property, string source)
    {
        var tokens = Tokenize(source);
        if (tokens.Count is < 1 or > 4) return [];
        var (top, right, bottom, left) = tokens.Count switch
        {
            1 => (tokens[0], tokens[0], tokens[0], tokens[0]),
            2 => (tokens[0], tokens[1], tokens[0], tokens[1]),
            3 => (tokens[0], tokens[1], tokens[2], tokens[1]),
            _ => (tokens[0], tokens[1], tokens[2], tokens[3]),
        };
        return [(property + "-top", top), (property + "-right", right), (property + "-bottom", bottom), (property + "-left", left)];
    }

    /// <summary>Splits a declaration value into top-level tokens: whitespace
    /// inside parentheses or quotes does not split, so functional values
    /// (rgb(...), light-dark(...)) and quoted family names stay whole.</summary>
    public static IReadOnlyList<string> Tokenize(string source)
    {
        var tokens = new List<string>();
        int depth = 0, start = -1;
        char quote = '\0';
        for (int i = 0; i <= source.Length; i++)
        {
            bool atEnd = i == source.Length;
            char c = atEnd ? ' ' : source[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            bool boundary = atEnd || (depth == 0 && quote == '\0' && char.IsWhiteSpace(c));
            if (boundary)
            {
                if (start >= 0 && i > start) tokens.Add(source[start..i]);
                start = -1;
            }
            else if (start < 0) start = i;
        }
        return tokens;
    }

    /// <summary>The color component of a background shorthand: the first
    /// top-level token that parses as a color, or null when the shorthand
    /// carries no color (the shorthand then resets background-color to
    /// transparent).</summary>
    public static string? ExtractColor(string source)
    {
        foreach (var token in Tokenize(source))
            if (CssColor.TryParse(token, out _)) return token;
        return null;
    }

    /// <summary>Expands the font shorthand into the longhands it sets:
    /// [style/variant/weight]* size[/line-height] family. A shorthand with
    /// no size token is invalid and expands to nothing.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandFont(string source)
    {
        var tokens = Tokenize(source);
        int sizeIndex = -1;
        string? size = null, lineHeight = null;
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var slash = token.IndexOf('/');
            var head = slash >= 0 ? token[..slash] : token;
            if (CssLength.TryParse(head, out _)) { sizeIndex = i; size = head; if (slash >= 0) lineHeight = token[(slash + 1)..]; break; }
        }
        if (sizeIndex < 0 || size is null) return [];
        var result = new List<(string, string)>();
        for (int i = 0; i < sizeIndex; i++)
        {
            switch (tokens[i].ToLowerInvariant())
            {
                case "italic": case "oblique": result.Add(("font-style", tokens[i])); break;
                case "small-caps": result.Add(("font-variant", tokens[i])); break;
                case "bold": case "bolder": case "lighter":
                case "100": case "200": case "300": case "400": case "500": case "600": case "700": case "800": case "900":
                    result.Add(("font-weight", tokens[i])); break;
                // "normal" may set any of the pre-size longhands; it changes nothing.
            }
        }
        result.Add(("font-size", size));
        if (lineHeight is null && sizeIndex + 2 < tokens.Count && tokens[sizeIndex + 1] == "/") lineHeight = tokens[sizeIndex + 2];
        if (lineHeight is not null) result.Add(("line-height", lineHeight));
        int familyStart = sizeIndex + 1 + (lineHeight is not null && sizeIndex + 2 < tokens.Count && tokens[sizeIndex + 1] == "/" ? 2 : 0);
        if (familyStart < tokens.Count) result.Add(("font-family", string.Join(" ", tokens.Skip(familyStart))));
        return result;
    }

    /// <summary>Expands the border shorthand into the longhands it sets:
    /// a width (a length or thin/medium/thick), a style keyword and a
    /// color, in any order. A none/hidden style zeroes the used width; a
    /// visible style without a width takes the initial medium (3px).</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandBorder(string source)
    {
        string? width = null, style = null, color = null;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            switch (lower)
            {
                case "none": case "hidden": case "dotted": case "dashed": case "solid": case "double": case "groove": case "ridge": case "inset": case "outset":
                    style = lower; break;
                case "thin": width = "1px"; break;
                case "medium": width = "3px"; break;
                case "thick": width = "5px"; break;
                default:
                    if (CssLength.TryParse(token, out _)) width = token;
                    else if (CssColor.TryParse(token, out _)) color = token;
                    break;
            }
        }
        var result = new List<(string, string)>();
        if (style is "none" or "hidden") { result.Add(("border-style", style)); result.Add(("border-width", "0px")); }
        else
        {
            if (width is not null) result.Add(("border-width", width));
            else if (style is not null) result.Add(("border-width", "3px"));
            if (style is not null) result.Add(("border-style", style));
        }
        if (color is not null) result.Add(("border-color", color));
        return result;
    }

    /// <summary>Expands a border side shorthand (border-top and its
    /// siblings) into that side's longhands: border-&lt;side&gt;-width,
    /// -style and -color, with the same token rules as the border
    /// shorthand itself.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandBorderSide(string side, string source)
        => ExpandBorder(source).Select(e => (Property: e.Property switch
        {
            "border-width" => $"border-{side}-width",
            "border-style" => $"border-{side}-style",
            "border-color" => $"border-{side}-color",
            _ => e.Property,
        }, e.Value)).ToArray();
}

/// <summary>Resolution of the content property for generated boxes.</summary>
public static class CssContent
{
    /// <summary>Resolves a content value to the text it generates:
    /// quoted strings (with CSS escapes) and attr() references,
    /// concatenated. Returns null when the value generates no box
    /// (none / normal). Counters, quote keywords and url() images are
    /// not generated yet: they contribute nothing and set
    /// <paramref name="unsupported"/> so the caller can note it. An
    /// empty result still generates a box (content: "").</summary>
    public static string? ResolveText(string source, Func<string, string?> attr, out bool unsupported)
    {
        unsupported = false;
        var trimmed = source.Trim();
        if (trimmed is "none" or "normal") return null;
        var result = new System.Text.StringBuilder();
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c is '"' or '\'')
            {
                char quote = c; i++;
                while (i < source.Length && source[i] != quote)
                {
                    if (source[i] == '\\' && i + 1 < source.Length)
                    {
                        i++;
                        // A hexadecimal escape: up to 6 digits, one
                        // following whitespace char is part of it.
                        int hex = 0, digits = 0;
                        while (i < source.Length && digits < 6 && Uri.IsHexDigit(source[i])) { hex = hex * 16 + (source[i] <= '9' ? source[i] - '0' : char.ToLowerInvariant(source[i]) - 'a' + 10); i++; digits++; }
                        if (digits > 0)
                        {
                            if (i < source.Length && char.IsWhiteSpace(source[i])) i++;
                            if (hex > 0 && hex <= 0x10FFFF) result.Append(char.ConvertFromUtf32(hex));
                            continue;
                        }
                        result.Append(source[i]); i++;
                        continue;
                    }
                    result.Append(source[i]); i++;
                }
                if (i < source.Length) i++; // closing quote
                continue;
            }
            if (char.IsLetter(c) || c is '-' or '_')
            {
                int start = i;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] is '-' or '_')) i++;
                var name = source[start..i];
                if (i < source.Length && source[i] == '(')
                {
                    int depth = 0, j = i;
                    while (j < source.Length)
                    {
                        if (source[j] == '(') depth++;
                        else if (source[j] == ')') { depth--; if (depth == 0) break; }
                        j++;
                    }
                    var inner = source[(i + 1)..Math.Min(j, source.Length)];
                    if (name.Equals("attr", StringComparison.OrdinalIgnoreCase))
                    {
                        var comma = inner.IndexOf(',');
                        var attrName = (comma >= 0 ? inner[..comma] : inner).Trim();
                        var value = attr(attrName);
                        if (value is null && comma >= 0)
                        {
                            var fallback = inner[(comma + 1)..].Trim();
                            if (fallback.Length > 0 && fallback[0] is '"' or '\'') value = ResolveText(fallback, attr, out _) ?? "";
                        }
                        result.Append(value ?? "");
                    }
                    else unsupported = true; // counter(), counters(), url(), …
                    i = j + 1;
                    continue;
                }
                // A bare keyword (open-quote, no-open-quote, …): quotes
                // are not generated; other keywords contribute nothing.
                if (name.EndsWith("quote", StringComparison.OrdinalIgnoreCase)) unsupported = true;
                continue;
            }
            i++; // anything else (e.g. a stray slash) contributes nothing
        }
        return result.ToString();
    }
}

/// <summary>An sRGB color with channels in 0..1. Supports #rgb, #rrggbb, #rrggbbaa, rgb()/rgba() and a small named set.</summary>
public readonly record struct CssColor(double R, double G, double B, double A = 1)
{
    public static bool TryParse(string source, out CssColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(source)) return false;
        try { color = Parse(source); return true; }
        catch (FormatException) { return false; }
    }

    public static CssColor Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
        if (source.StartsWith("light-dark(", StringComparison.OrdinalIgnoreCase) && source.EndsWith(')'))
        {
            // v1 resolves in the light color scheme: the first argument wins.
            var inner = source[11..^1];
            int depth = 0, comma = -1;
            for (int i = 0; i < inner.Length; i++)
            {
                var c = inner[i];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0) { comma = i; break; }
            }
            if (comma < 0) throw new FormatException($"Invalid CSS color '{source}'.");
            return Parse(inner[..comma]);
        }
        if (source.StartsWith('#'))
        {
            var hex = source[1..];
            try
            {
                if (hex.Length == 3) return new(Hex(hex[0]) / 15.0, Hex(hex[1]) / 15.0, Hex(hex[2]) / 15.0);
                if (hex.Length == 6 || hex.Length == 8)
                {
                    double Byte(int i) => Convert.ToInt32(hex.Substring(i, 2), 16) / 255.0;
                    return new(Byte(0), Byte(2), Byte(4), hex.Length == 8 ? Byte(6) : 1);
                }
            }
            catch (FormatException) { }
            throw new FormatException($"Invalid CSS color '{source}'.");
        }
        if (source.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            int open = source.IndexOf('('), close = source.IndexOf(')');
            if (open < 0 || close < open) throw new FormatException($"Invalid CSS color '{source}'.");
            var parts = source[(open + 1)..close].Split(',').Select(p => p.Trim()).ToArray();
            if ((parts.Length == 3 || parts.Length == 4) && parts.All(p => double.TryParse(p.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                double Channel(string p) => p.EndsWith('%') ? double.Parse(p[..^1], CultureInfo.InvariantCulture) / 100 : double.Parse(p, CultureInfo.InvariantCulture) / 255;
                return new(Channel(parts[0]), Channel(parts[1]), Channel(parts[2]), parts.Length == 4 ? double.Parse(parts[3], CultureInfo.InvariantCulture) : 1);
            }
            throw new FormatException($"Invalid CSS color '{source}'.");
        }
        return source.ToLowerInvariant() switch
        {
            "black" => new(0, 0, 0), "white" => new(1, 1, 1), "red" => new(1, 0, 0), "green" => new(0, 128 / 255.0, 0),
            "blue" => new(0, 0, 1), "yellow" => new(1, 1, 0), "gray" or "grey" => new(128 / 255.0, 128 / 255.0, 128 / 255.0),
            "silver" => new(192 / 255.0, 192 / 255.0, 192 / 255.0), "maroon" => new(128 / 255.0, 0, 0), "purple" => new(128 / 255.0, 0, 128 / 255.0),
            "orange" => new(1, 165 / 255.0, 0), "transparent" => new(0, 0, 0, 0),
            _ => throw new FormatException($"Unknown CSS color '{source}'.")
        };
        static int Hex(char c) => c switch { >= '0' and <= '9' => c - '0', >= 'a' and <= 'f' => c - 'a' + 10, >= 'A' and <= 'F' => c - 'A' + 10, _ => throw new FormatException("Bad hex digit.") };
    }
}
