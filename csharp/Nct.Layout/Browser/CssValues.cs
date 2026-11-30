using System.Globalization;

namespace Nct.Layout.Browser;

public enum CssLengthUnit { Px, Em, Rem, Percent, Vw, Vh }

/// <summary>Font and viewport context a CSS length resolves against. PercentBase is null when percentages are unresolvable.</summary>
public readonly record struct CssLengthContext(double FontSize, double RootFontSize, double? PercentBase, double ViewportWidth, double ViewportHeight);

/// <summary>A CSS length in one of the prototype units. Unitless zero is accepted; other unitless values are rejected.</summary>
public readonly record struct CssLength(double Value, CssLengthUnit Unit)
{
    public static CssLength Zero => new(0, CssLengthUnit.Px);
    public static CssLength Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
        (string suffix, CssLengthUnit unit)[] units = [("%", CssLengthUnit.Percent), ("px", CssLengthUnit.Px), ("rem", CssLengthUnit.Rem), ("em", CssLengthUnit.Em), ("vw", CssLengthUnit.Vw), ("vh", CssLengthUnit.Vh)];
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
        _ => null
    };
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
}

/// <summary>An sRGB color with channels in 0..1. Supports #rgb, #rrggbb, #rrggbbaa, rgb()/rgba() and a small named set.</summary>
public readonly record struct CssColor(double R, double G, double B, double A = 1)
{
    public static CssColor Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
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
