using System.Globalization;
using System.Text;

namespace Nct.Layout.Browser;

public enum CssLengthUnit { Px, Em, Rem, Percent, Vw, Vh, Ch, Pt, Pc, Ex }

/// <summary>Font and viewport context a CSS length resolves against. PercentBase is null when percentages are unresolvable.</summary>
/// <summary>The bases a length resolves against. ChSize is the advance
/// of "0" in the element's font (the ch unit); ExSize is the font's
/// x-height (the ex unit). Contexts built without font measurement
/// carry 0, and a ch or ex length then resolves to null --
/// the property is treated as unset rather than mis-sized.</summary>
public readonly record struct CssLengthContext(double FontSize, double RootFontSize, double? PercentBase, double ViewportWidth, double ViewportHeight, double ChSize = 0, double ExSize = 0, bool OnGrid = true);

/// <summary>A CSS length in one of the prototype units. Unitless zero is accepted; other unitless values are rejected.</summary>
/// <summary>Chrome's layout geometry lives on a 1/64 px fixed-point
/// grid (LayoutUnit): a CSS length, once resolved against its context,
/// is rounded to the nearest 1/64 px before it takes part in layout.
/// Keeping full double precision instead lets individually correct
/// lengths drift off the grid -- six 16.6667% floats of a 1176 px
/// container measure 196.000392 px each unrounded but exactly 196 px
/// in Chrome, so the sixth float no longer fits its row and drops
/// (section 271).</summary>
internal static class LayoutGrid
{
    public static double Quantize(double value) =>
        Math.Round(value * 64, MidpointRounding.AwayFromZero) / 64;
}

public readonly record struct CssLength(double Value, CssLengthUnit Unit)
{
    public static CssLength Zero => new(0, CssLengthUnit.Px);
    public static CssLength Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
        (string suffix, CssLengthUnit unit)[] units = [("%", CssLengthUnit.Percent), ("px", CssLengthUnit.Px), ("rem", CssLengthUnit.Rem), ("em", CssLengthUnit.Em), ("vw", CssLengthUnit.Vw), ("vh", CssLengthUnit.Vh), ("ch", CssLengthUnit.Ch), ("pt", CssLengthUnit.Pt), ("pc", CssLengthUnit.Pc), ("ex", CssLengthUnit.Ex)];
        foreach (var (suffix, unit) in units)
            if (source.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(source[..^suffix.Length], NumberStyles.Float, CultureInfo.InvariantCulture, out var suffixed) && double.IsFinite(suffixed)) return new(suffixed, unit);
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
    public double? Resolve(CssLengthContext context)
    {
        double? resolved = Unit switch
        {
            CssLengthUnit.Px => Value,
            CssLengthUnit.Em => Value * context.FontSize,
            CssLengthUnit.Rem => Value * context.RootFontSize,
            CssLengthUnit.Percent => context.PercentBase is { } basis ? Value / 100 * basis : null,
            CssLengthUnit.Vw => Value / 100 * context.ViewportWidth,
            CssLengthUnit.Vh => Value / 100 * context.ViewportHeight,
            CssLengthUnit.Ch => context.ChSize > 0 ? Value * context.ChSize : null,
            CssLengthUnit.Ex => context.ExSize > 0 ? Value * context.ExSize : null,
            CssLengthUnit.Pt => Value * 96.0 / 72.0,
            CssLengthUnit.Pc => Value * 16.0,
            _ => null
        };
        // A non-finite result (overflow, or a percentage of a
        // non-finite base) is not a usable length: unresolvable.
        return resolved is { } value && double.IsFinite(value) ? (context.OnGrid ? LayoutGrid.Quantize(value) : value) : null;
    }
}

/// <summary>A CSS calc() value: a typed arithmetic sum over lengths,
/// percentages and numbers (CSS Values 4 §10). A value is either
/// NUMBER-typed (a pure number, no unit terms) or LENGTH-typed (a
/// coefficient per unit; lengths and percentages mix freely). The
/// type rules are enforced while parsing: a number cannot be added
/// to a length, two lengths cannot be multiplied, and the divisor
/// must be a non-zero number -- violations raise FormatException, so
/// an invalid calc behaves exactly like an invalid length at every
/// call site (the declaration is treated as unset). Nesting and
/// parentheses are supported; a nested calc() is a parenthesised
/// group. The math functions min(), max() and clamp() are part of
/// the type: a linear sum cannot order mixed units before a
/// resolution context exists, so a value carrying one keeps a small
/// node tree (Node) whose leaves are plain sums and numbers, and
/// the ordering happens in ResolveLength against the caller's
/// context -- percentages inside a function resolve against the same
/// base as the sum's own percentage terms, and an argument that
/// cannot resolve (a percentage with no base) makes the whole value
/// unresolvable, exactly like an unresolvable sum term. A function
/// whose arguments are all numbers folds to a plain number at parse
/// time (no context can change the ordering of numbers). Function
/// arguments must agree in type -- all numbers or all lengths /
/// percentages; a mix is a FormatException, as is a wrong argument
/// count (min()/max() take one or more, clamp() exactly three).
/// Parse also accepts a plain length, percentage or number, and a
/// bare min()/max()/clamp() as the whole value, so a call site can
/// route every value through it. Tokenisation follows CSS: a sign
/// directly attached to digits is part of the number token, which
/// is what makes "calc(100% -10px)" invalid (two operands, no
/// operator) while "calc(100% - 10px)" parses.</summary>
public readonly record struct CssCalc
{
    private readonly double[]? terms; // by (int)CssLengthUnit; null iff number-typed or function-typed
    private readonly Node? root; // non-null iff the value carries min()/max()/clamp() nodes
    public double Number { get; }
    public bool IsNumber => terms is null && root is null;

    private CssCalc(double number) { terms = null; root = null; Number = number; }
    private CssCalc(double[] terms) { this.terms = terms; root = null; Number = 0; }
    private CssCalc(Node root) { terms = null; this.root = root; Number = 0; }

    private bool HasNodes => root is not null;

    private static CssCalc FromLength(CssLength length)
    {
        var terms = new double[Enum.GetValues<CssLengthUnit>().Length];
        terms[(int)length.Unit] = length.Value;
        return new(terms);
    }

    public static CssCalc Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var trimmed = source.Trim();
        if (!trimmed.StartsWith("calc(", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("min(", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("max(", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("round(", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("clamp(", StringComparison.OrdinalIgnoreCase))
        {
            if (CssLength.TryParse(trimmed, out var length)) return FromLength(length);
            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)) return new(number);
            throw new FormatException($"Invalid CSS value '{source}'.");
        }
        var tokens = Tokenize(trimmed);
        var parser = new Parser(tokens);
        var result = parser.ParseExpression();
        if (!parser.AtEnd) throw new FormatException($"Trailing input in calc value '{source}'.");
        return result;
    }

    public static bool TryParse(string source, out CssCalc value)
    {
        try { value = Parse(source); return true; }
        catch (FormatException) { value = default; return false; }
    }

    /// <summary>The value as a length in pixels against the context.
    /// Null when the value is a non-zero pure number (not a length)
    /// or a term cannot resolve (a percentage with no base, a ch
    /// length with no measured ch size). A zero pure number is the
    /// length zero.</summary>
    public double? ResolveLength(CssLengthContext context)
    {
        if (root is { } node) return node.EvalLength(context) is { } nodeValue ? (context.OnGrid ? LayoutGrid.Quantize(nodeValue) : nodeValue) : null;
        if (IsNumber) return Number == 0 ? 0 : null;
        double total = 0;
        foreach (var unit in Enum.GetValues<CssLengthUnit>())
        {
            var coefficient = terms![(int)unit];
            if (coefficient == 0) continue;
            var resolved = new CssLength(coefficient, unit).Resolve(context);
            if (resolved is null) return null;
            total += resolved.Value;
        }
        return double.IsFinite(total) ? total : null;
    }

    private static CssCalc Add(CssCalc a, CssCalc b, bool subtract)
    {
        if (a.HasNodes || b.HasNodes)
        {
            if (a.IsNumber || b.IsNumber) throw new FormatException("calc(): a number cannot be added to a length or percentage.");
            return new(new BinaryNode(subtract ? '-' : '+', NodeOf(a), NodeOf(b)));
        }
        if (a.IsNumber && b.IsNumber) return new(a.Number + (subtract ? -b.Number : b.Number));
        if (a.IsNumber || b.IsNumber) throw new FormatException("calc(): a number cannot be added to a length or percentage.");
        var terms = new double[a.terms!.Length];
        for (int i = 0; i < terms.Length; i++) terms[i] = a.terms[i] + (subtract ? -b.terms![i] : b.terms![i]);
        return new(terms);
    }

    private static CssCalc Multiply(CssCalc a, CssCalc b)
    {
        if (a.HasNodes || b.HasNodes)
        {
            if (a.IsNumber) return new(new BinaryNode('*', NodeOf(a), NodeOf(b)));
            if (b.IsNumber) return new(new BinaryNode('*', NodeOf(a), NodeOf(b)));
            throw new FormatException("calc(): two lengths cannot be multiplied.");
        }
        if (a.IsNumber && b.IsNumber) return new(a.Number * b.Number);
        if (a.IsNumber) return Scale(b, a.Number);
        if (b.IsNumber) return Scale(a, b.Number);
        throw new FormatException("calc(): two lengths cannot be multiplied.");
    }

    private static CssCalc Divide(CssCalc a, CssCalc b)
    {
        if (!b.IsNumber) throw new FormatException("calc(): the divisor must be a number.");
        if (b.Number == 0) throw new FormatException("calc(): division by zero.");
        if (a.HasNodes) return new(new BinaryNode('/', NodeOf(a), NodeOf(b)));
        return a.IsNumber ? new(a.Number / b.Number) : Scale(a, 1 / b.Number);
    }

    /// <summary>The node form of a value: the tree itself for a
    /// function-typed value, a number leaf for a plain number, a sum
    /// leaf for a plain length sum.</summary>
    private static Node NodeOf(CssCalc value) =>
        value.root is { } node ? node : value.IsNumber ? new NumberNode(value.Number) : new SumNode(value);

    /// <summary>Builds a min()/max() value from its parsed arguments:
    /// all-number arguments fold to the plain number (no context can
    /// change the ordering of numbers); all-length arguments keep a
    /// node; a mix of the two types is invalid, as in CSS.</summary>
    private static CssCalc BuildMinMax(bool isMin, List<CssCalc> args)
    {
        if (args.All(arg => arg.IsNumber))
            return new(isMin ? args.Min(arg => arg.Number) : args.Max(arg => arg.Number));
        if (args.Any(arg => arg.IsNumber))
            throw new FormatException("min()/max(): the arguments must be all numbers or all lengths/percentages.");
        return new(new MinMaxNode(isMin, args.Select(NodeOf).ToArray()));
    }

    /// <summary>Builds a clamp() value from its three parsed
    /// arguments, with the same typing rule as min()/max(). The
    /// result is max(MIN, min(VAL, MAX)), so a MIN above MAX yields
    /// MIN, as CSS Values 4 defines.</summary>
    private static CssCalc BuildClamp(CssCalc min, CssCalc value, CssCalc max)
    {
        if (min.IsNumber && value.IsNumber && max.IsNumber)
            return new(Math.Max(min.Number, Math.Min(value.Number, max.Number)));
        if (min.IsNumber || value.IsNumber || max.IsNumber)
            throw new FormatException("clamp(): the arguments must be all numbers or all lengths/percentages.");
        return new(new ClampNode(NodeOf(min), NodeOf(value), NodeOf(max)));
    }

    private enum RoundStrategy { Nearest, Up, Down, ToZero }

    /// <summary>Builds a round() value from its strategy and two
    /// arguments, with the same typing rule as min()/max()/clamp():
    /// all numbers fold now, all lengths keep a node, a mix is
    /// invalid. A zero B cannot divide: like calc()'s division by
    /// zero it throws, so the declaration falls back.</summary>
    private static CssCalc BuildRound(RoundStrategy strategy, CssCalc a, CssCalc b)
    {
        if (a.IsNumber && b.IsNumber)
        {
            if (b.Number == 0) throw new FormatException("round(): the rounding interval must not be zero.");
            return new(RoundQuotient(strategy, a.Number / b.Number) * b.Number);
        }
        if (a.IsNumber || b.IsNumber)
            throw new FormatException("round(): the arguments must be both numbers or both lengths/percentages.");
        return new(new RoundNode(strategy, NodeOf(a), NodeOf(b)));
    }

    /// <summary>Rounds the quotient to a whole count of intervals:
    /// nearest breaks ties towards positive infinity, up and down
    /// go to the ceiling and floor, to-zero truncates.</summary>
    private static double RoundQuotient(RoundStrategy strategy, double quotient) => strategy switch
    {
        RoundStrategy.Up => Math.Ceiling(quotient),
        RoundStrategy.Down => Math.Floor(quotient),
        RoundStrategy.ToZero => Math.Truncate(quotient),
        _ => Math.Floor(quotient + 0.5),
    };

    /// <summary>A node in a function-typed value's tree. Evaluation
    /// happens against the resolution context at ResolveLength time:
    /// a node that cannot resolve (a percentage with no base in any
    /// leaf beneath it) makes the whole value unresolvable, the same
    /// contract as an unresolvable term in a plain sum.</summary>
    private abstract record Node
    {
        public abstract bool IsNumberTyped { get; }
        public abstract double EvalNumber();
        public abstract double? EvalLength(CssLengthContext context);
    }

    private sealed record NumberNode(double Value) : Node
    {
        public override bool IsNumberTyped => true;
        public override double EvalNumber() => Value;
        public override double? EvalLength(CssLengthContext context) => null;
    }

    private sealed record SumNode(CssCalc Sum) : Node
    {
        public override bool IsNumberTyped => false;
        public override double EvalNumber() => throw new InvalidOperationException("A length sum has no number value.");
        public override double? EvalLength(CssLengthContext context) => Sum.ResolveLength(context);
    }

    private sealed record MinMaxNode(bool IsMin, IReadOnlyList<Node> Args) : Node
    {
        public override bool IsNumberTyped => false;
        public override double EvalNumber() => throw new InvalidOperationException("A min()/max() of lengths has no number value.");
        public override double? EvalLength(CssLengthContext context)
        {
            double best = IsMin ? double.PositiveInfinity : double.NegativeInfinity;
            foreach (var arg in Args)
            {
                if (arg.EvalLength(context) is not { } value) return null;
                best = IsMin ? Math.Min(best, value) : Math.Max(best, value);
            }
            return double.IsFinite(best) ? best : null;
        }
    }

    private sealed record ClampNode(Node Min, Node Value, Node Max) : Node
    {
        public override bool IsNumberTyped => false;
        public override double EvalNumber() => throw new InvalidOperationException("A clamp() of lengths has no number value.");
        public override double? EvalLength(CssLengthContext context)
        {
            if (Min.EvalLength(context) is not { } min) return null;
            if (Value.EvalLength(context) is not { } value) return null;
            if (Max.EvalLength(context) is not { } max) return null;
            var result = Math.Max(min, Math.Min(value, max));
            return double.IsFinite(result) ? result : null;
        }
    }

    private sealed record RoundNode(RoundStrategy Strategy, Node A, Node B) : Node
    {
        public override bool IsNumberTyped => false;
        public override double EvalNumber() => throw new InvalidOperationException("A round() of lengths has no number value.");
        public override double? EvalLength(CssLengthContext context)
        {
            // A zero or unresolvable interval, or an unresolvable A,
            // makes the value unresolvable (the declaration falls
            // back), the same contract as a percentage with no base.
            if (A.EvalLength(context) is not { } a) return null;
            if (B.EvalLength(context) is not { } b || b == 0) return null;
            var quotient = a / b;
            if (!double.IsFinite(quotient)) return null;
            var result = RoundQuotient(Strategy, quotient) * b;
            return double.IsFinite(result) ? result : null;
        }
    }

    /// <summary>An arithmetic combination involving a function node.
    /// Addition and subtraction combine two length-typed sides;
    /// multiplication and division pair a number side (a NumberNode:
    /// divisors and factors are plain numbers by the parser's type
    /// rules, function-typed numbers having folded at parse time)
    /// with a length-typed side.</summary>
    private sealed record BinaryNode(char Op, Node Left, Node Right) : Node
    {
        public override bool IsNumberTyped => false;
        public override double EvalNumber() => throw new InvalidOperationException("An arithmetic node over lengths has no number value.");
        public override double? EvalLength(CssLengthContext context)
        {
            double? result;
            switch (Op)
            {
                case '+':
                case '-':
                    if (Left.EvalLength(context) is not { } l || Right.EvalLength(context) is not { } r) return null;
                    result = Op == '+' ? l + r : l - r;
                    break;
                case '*':
                    var factor = Left.IsNumberTyped ? Left.EvalNumber() : Right.EvalNumber();
                    var other = Left.IsNumberTyped ? Right : Left;
                    if (factor == 0) return 0; // a zero factor settles the product even if the other side cannot resolve, as scaling a plain sum to zero terms does
                    if (other.EvalLength(context) is not { } product) return null;
                    result = factor * product;
                    break;
                case '/':
                    if (Left.EvalLength(context) is not { } dividend) return null;
                    result = dividend / Right.EvalNumber();
                    break;
                default:
                    return null;
            }
            return result is { } value && double.IsFinite(value) ? value : null;
        }
    }

    private static CssCalc Scale(CssCalc value, double factor)
    {
        var terms = new double[value.terms!.Length];
        for (int i = 0; i < terms.Length; i++) terms[i] = value.terms[i] * factor;
        return new(terms);
    }

    private enum TokKind { Value, Plus, Minus, Star, Slash, LParen, RParen, Comma, FuncMin, FuncMax, FuncClamp, FuncRound, Ident }
    private readonly record struct Tok(TokKind Kind, CssCalc Leaf, string Text = "");

    private static List<Tok> Tokenize(string source)
    {
        var tokens = new List<Tok>();
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            switch (c)
            {
                case '(': tokens.Add(new(TokKind.LParen, default)); i++; continue;
                case ')': tokens.Add(new(TokKind.RParen, default)); i++; continue;
                case ',': tokens.Add(new(TokKind.Comma, default)); i++; continue;
                case '*': tokens.Add(new(TokKind.Star, default)); i++; continue;
                case '/': tokens.Add(new(TokKind.Slash, default)); i++; continue;
                case '+': case '-':
                    if (i + 1 < source.Length && (char.IsDigit(source[i + 1]) || source[i + 1] == '.' && i + 2 < source.Length && char.IsDigit(source[i + 2])))
                    { tokens.Add(new(TokKind.Value, ScanNumber(source, ref i))); continue; }
                    tokens.Add(new(c == '+' ? TokKind.Plus : TokKind.Minus, default)); i++; continue;
            }
            if (char.IsDigit(c) || c == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1]))
            { tokens.Add(new(TokKind.Value, ScanNumber(source, ref i))); continue; }
            if (char.IsLetter(c))
            {
                int start = i;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] is '-' or '_')) i++;
                var name = source[start..i];
                var funcKind = name.ToLowerInvariant() switch
                {
                    "calc" => (TokKind?)TokKind.LParen,
                    "min" => TokKind.FuncMin,
                    "max" => TokKind.FuncMax,
                    "clamp" => TokKind.FuncClamp,
                    "round" => TokKind.FuncRound,
                    _ => null
                };
                if (funcKind is { } kind)
                {
                    while (i < source.Length && char.IsWhiteSpace(source[i])) i++;
                    if (i < source.Length && source[i] == '(') { tokens.Add(new(kind, default)); i++; continue; }
                }
                // A bare word (a round() rounding strategy, or anything
                // else the value grammar does not place): carried as an
                // identifier token so the parser can accept the strategy
                // in position and still reject the token everywhere else
                // (the old blanket throw becomes a parse-time throw).
                tokens.Add(new(TokKind.Ident, default, name));
                continue;
            }
            throw new FormatException($"Unexpected character '{c}' in a calc value.");
        }
        return tokens;
    }

    /// <summary>Scans one number token (optional attached sign, optional
    /// exponent, optional unit or %) starting at i; advances i past it.</summary>
    private static CssCalc ScanNumber(string source, ref int i)
    {
        int start = i;
        if (source[i] is '+' or '-') i++;
        while (i < source.Length && (char.IsDigit(source[i]) || source[i] == '.')) i++;
        if (i < source.Length && source[i] is 'e' or 'E')
        {
            int j = i + 1;
            if (j < source.Length && source[j] is '+' or '-') j++;
            if (j < source.Length && char.IsDigit(source[j])) { i = j; while (i < source.Length && char.IsDigit(source[i])) i++; }
        }
        var numberText = source[start..i];
        if (!double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new FormatException($"Invalid number '{numberText}' in a calc value.");
        if (i < source.Length && source[i] == '%') { i++; return FromLength(new(value, CssLengthUnit.Percent)); }
        if (i < source.Length && char.IsLetter(source[i]))
        {
            int unitStart = i;
            while (i < source.Length && char.IsLetter(source[i])) i++;
            var unit = source[unitStart..i].ToLowerInvariant() switch
            {
                "px" => CssLengthUnit.Px, "em" => CssLengthUnit.Em, "rem" => CssLengthUnit.Rem,
                "vw" => CssLengthUnit.Vw, "vh" => CssLengthUnit.Vh, "ch" => CssLengthUnit.Ch,
                "pt" => CssLengthUnit.Pt, "pc" => CssLengthUnit.Pc, "ex" => CssLengthUnit.Ex,
                var other => throw new FormatException($"Unsupported unit '{other}' in a calc value.")
            };
            return FromLength(new(value, unit));
        }
        return new(value);
    }

    private sealed class Parser(List<Tok> tokens)
    {
        private int pos;
        public bool AtEnd => pos >= tokens.Count;
        private TokKind? Peek => AtEnd ? null : tokens[pos].Kind;

        public CssCalc ParseExpression()
        {
            var left = ParseTerm();
            while (Peek is TokKind.Plus or TokKind.Minus)
            {
                var subtract = tokens[pos++].Kind == TokKind.Minus;
                left = Add(left, ParseTerm(), subtract);
            }
            return left;
        }

        private CssCalc ParseTerm()
        {
            var left = ParseFactor();
            while (Peek is TokKind.Star or TokKind.Slash)
            {
                var divide = tokens[pos++].Kind == TokKind.Slash;
                left = divide ? Divide(left, ParseFactor()) : Multiply(left, ParseFactor());
            }
            return left;
        }

        private CssCalc ParseFactor()
        {
            if (AtEnd) throw new FormatException("Unexpected end of a calc value.");
            var token = tokens[pos++];
            return token.Kind switch
            {
                TokKind.Value => token.Leaf,
                TokKind.LParen => ParseGroup(),
                TokKind.FuncMin => ParseMinMax(isMin: true),
                TokKind.FuncMax => ParseMinMax(isMin: false),
                TokKind.FuncClamp => ParseClamp(),
                TokKind.FuncRound => ParseRound(),
                _ => throw new FormatException("Expected a value, a function or '(' in a calc value.")
            };
        }

        private CssCalc ParseGroup()
        {
            var inner = ParseExpression();
            if (Peek != TokKind.RParen) throw new FormatException("Unbalanced '(' in a calc value.");
            pos++;
            return inner;
        }

        /// <summary>Parses a min()/max() argument list (the opening
        /// parenthesis is already consumed): one or more calc-sum
        /// arguments separated by commas, closed by ')'.</summary>
        private CssCalc ParseMinMax(bool isMin)
        {
            var args = new List<CssCalc> { ParseExpression() };
            while (Peek == TokKind.Comma) { pos++; args.Add(ParseExpression()); }
            if (Peek != TokKind.RParen) throw new FormatException("Unbalanced '(' in a min()/max() value.");
            pos++;
            return BuildMinMax(isMin, args);
        }

        /// <summary>Parses a clamp() argument list: exactly three
        /// calc-sum arguments (minimum, preferred, maximum).</summary>
        private CssCalc ParseClamp()
        {
            var min = ParseExpression();
            if (Peek != TokKind.Comma) throw new FormatException("clamp() takes exactly three arguments.");
            pos++;
            var value = ParseExpression();
            if (Peek != TokKind.Comma) throw new FormatException("clamp() takes exactly three arguments.");
            pos++;
            var max = ParseExpression();
            if (Peek != TokKind.RParen) throw new FormatException("clamp() takes exactly three arguments.");
            pos++;
            return BuildClamp(min, value, max);
        }

        /// <summary>Parses a round() argument list: an optional
        /// rounding strategy (nearest, up, down or to-zero, default
        /// nearest) followed by two calc-sum arguments A and B.
        /// The strategy arrives as an identifier token, which the
        /// parser accepts only here and rejects everywhere else.</summary>
        private CssCalc ParseRound()
        {
            var strategy = RoundStrategy.Nearest;
            if (Peek == TokKind.Ident)
            {
                strategy = tokens[pos].Text.ToLowerInvariant() switch
                {
                    "nearest" => RoundStrategy.Nearest,
                    "up" => RoundStrategy.Up,
                    "down" => RoundStrategy.Down,
                    "to-zero" => RoundStrategy.ToZero,
                    var other => throw new FormatException($"round() takes nearest, up, down or to-zero as its strategy, not '{other}'."),
                };
                pos++;
                if (Peek != TokKind.Comma) throw new FormatException("round() takes an optional strategy, then two values.");
                pos++;
            }
            var a = ParseExpression();
            if (Peek != TokKind.Comma) throw new FormatException("round() takes two values, A and B.");
            pos++;
            var b = ParseExpression();
            if (Peek != TokKind.RParen) throw new FormatException("round() takes two values, A and B.");
            pos++;
            return BuildRound(strategy, a, b);
        }
    }
}

/// <summary>Resolves a font-size value to pixels: a length (em/% against
/// the parent size, root 16) or a keyword. The absolute keywords use the
/// browser table anchored at medium = 16px; smaller/larger step relative
/// to the parent by the 1.2 factor browsers apply off the table. Returns
/// null for a value that does not resolve, leaving the caller to inherit.</summary>
/// <summary>Font-size resolution. The rem unit resolves against
/// the ROOT element's computed font size (rootPx); a caller
/// resolving the root element's OWN font-size passes the initial
/// value 16, because rem in the root's font-size refers to the
/// property's initial value, not to itself (CSS Values 4).</summary>
public static class CssFontSize
{
    public static double? Resolve(string raw, double parentPx, double rootPx, double viewportWidth, double viewportHeight)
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
        try { return CssCalc.Parse(raw).ResolveLength(new(parentPx, rootPx, parentPx, viewportWidth, viewportHeight, OnGrid: false)); }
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
    public static CssEdges<T> ExpandEdges<T>(IReadOnlyList<T> values) => values.Count switch
    {
        1 => CssEdges<T>.All(values[0]),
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

    /// <summary>Expands the flex shorthand into flex-grow, flex-shrink
    /// and flex-basis: none is 0 0 auto, auto is 1 1 auto, initial is
    /// 0 1 auto; otherwise the numeric tokens are grow then shrink and
    /// the remaining token is the basis. Omitted components take the
    /// shorthand's own defaults (grow 1, shrink 1, basis 0%) -- a lone
    /// basis token (flex: 100px) therefore implies grow 1, and a third
    /// numeric token is the basis only when it is a unitless zero
    /// (flex: 1 1 0). Negative factors or surplus tokens expand to
    /// nothing: the declaration is invalid and sets no longhand.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandFlex(string source)
    {
        var tokens = Tokenize(source);
        if (tokens.Count == 1)
        {
            if (tokens[0] == "none") return [("flex-grow", "0"), ("flex-shrink", "0"), ("flex-basis", "auto")];
            if (tokens[0] == "auto") return [("flex-grow", "1"), ("flex-shrink", "1"), ("flex-basis", "auto")];
            if (tokens[0] == "initial") return [("flex-grow", "0"), ("flex-shrink", "1"), ("flex-basis", "auto")];
        }
        if (tokens.Count is < 1 or > 3) return [];
        string? grow = null, shrink = null, basis = null;
        foreach (var token in tokens)
        {
            if (double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
            {
                if (number < 0) return [];
                if (grow is null) grow = token;
                else if (shrink is null) shrink = token;
                else if (number == 0 && basis is null) basis = token;
                else return [];
            }
            else
            {
                if (basis is not null) return [];
                basis = token;
            }
        }
        if (grow is null && basis is null) return [];
        return [("flex-grow", grow ?? "1"), ("flex-shrink", shrink ?? "1"), ("flex-basis", basis ?? "0%")];
    }

    /// <summary>Expands the flex-flow shorthand into flex-direction
    /// and flex-wrap: the value is a flex-direction keyword and/or a
    /// flex-wrap keyword, in either order; a group the value omits
    /// resets to its initial value (row / nowrap), as a shorthand
    /// resets every longhand it owns. A token from neither group,
    /// or two tokens from one group, expands to nothing: the
    /// declaration is invalid and sets no longhand. (Group B
    /// correction block, section 251: USWDS's how-button list and
    /// card group switch direction through flex-flow alone, and
    /// the shorthand reached no expansion at all, so the switch
    /// never happened and the rows stacked.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandFlexFlow(string source)
    {
        var tokens = Tokenize(source);
        if (tokens.Count is < 1 or > 2) return [];
        string? direction = null, wrap = null;
        foreach (var token in tokens)
        {
            if (token is "row" or "row-reverse" or "column" or "column-reverse")
            {
                if (direction is not null) return [];
                direction = token;
            }
            else if (token is "nowrap" or "wrap" or "wrap-reverse")
            {
                if (wrap is not null) return [];
                wrap = token;
            }
            else return [];
        }
        return [("flex-direction", direction ?? "row"), ("flex-wrap", wrap ?? "nowrap")];
    }

    /// <summary>Expands the columns shorthand into column-width and
    /// column-count: the value is a column-width (a length or auto)
    /// and/or a column-count (an integer or auto), in either order;
    /// a group the value omits resets to its initial value (auto),
    /// as a shorthand resets every longhand it owns. A percentage is
    /// not a valid column-width (CSS Multicol 1 section 3: the
    /// width takes a length), so a percentage token invalidates the
    /// declaration, as do two tokens from one group or an unknown
    /// token. (Group 2 multicolumn tranche, section 265: the
    /// shorthand reached no expansion at all, so usa.gov's and
    /// loc.gov's 'columns' rules set nothing.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandColumns(string source)
    {
        var tokens = Tokenize(source);
        if (tokens.Count is < 1 or > 2) return [];
        string? width = null, count = null;
        foreach (var token in tokens)
        {
            if (token.Contains('%')) return [];
            if (token == "auto")
            {
                // An auto token fills whichever group is still
                // unset; with both groups unset it sets both (the
                // expansion below reports auto for either unset
                // group anyway).
                if (width is null) width = "auto";
                else if (count is null) count = "auto";
                else return [];
            }
            else if (int.TryParse(token, out _))
            {
                if (count is not null) return [];
                count = token;
            }
            else
            {
                if (width is not null) return [];
                width = token;
            }
        }
        return [("column-width", width ?? "auto"), ("column-count", count ?? "auto")];
    }

    /// <summary>Expands the grid-template shorthand into
    /// grid-template-rows, grid-template-columns and
    /// grid-template-areas: the value is a row track list --
    /// optionally with a quoted area string before each row's
    /// size -- then '/' and the column track list. A row whose
    /// area string carries no size is auto; a shorthand without
    /// area strings resets the areas to none, as the shorthand
    /// does; 'none' alone resets all three longhands.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandGridTemplate(string source)
    {
        var trimmed = source.Trim();
        if (trimmed == "none") return [("grid-template-rows", "none"), ("grid-template-columns", "none"), ("grid-template-areas", "none")];
        int depth = 0, slash = -1;
        char quote = '\0';
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == '/' && depth == 0) { slash = i; break; }
        }
        string rowsPart = slash >= 0 ? trimmed[..slash].Trim() : trimmed;
        string? columnsPart = slash >= 0 ? trimmed[(slash + 1)..].Trim() : null;
        var result = new List<(string, string)>();
        var rowTokens = Tokenize(rowsPart);
        static bool IsAreaString(string token) => token.Length >= 2 && (token[0] == '"' || token[0] == '\'');
        if (rowTokens.Any(IsAreaString))
        {
            var areaRows = new List<string>();
            var sizes = new List<string>();
            string pending = "auto";
            bool open = false;
            foreach (var token in rowTokens)
            {
                if (IsAreaString(token)) { if (open) sizes.Add(pending); areaRows.Add(token); open = true; pending = "auto"; }
                else pending = token;
            }
            if (open) sizes.Add(pending);
            result.Add(("grid-template-rows", string.Join(" ", sizes)));
            result.Add(("grid-template-areas", string.Join(" ", areaRows)));
        }
        else
        {
            if (rowsPart.Length > 0) result.Add(("grid-template-rows", rowsPart));
            result.Add(("grid-template-areas", "none"));
        }
        if (columnsPart is not null && columnsPart.Length > 0) result.Add(("grid-template-columns", columnsPart));
        return result;
    }

    /// <summary>Expands grid-area into grid-row-start,
    /// grid-column-start, grid-row-end and grid-column-end:
    /// missing trailing values copy across the diagonal, as the
    /// shorthand specifies -- column-start defaults to row-start,
    /// row-end to row-start, and column-end to column-start.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandGridArea(string source)
    {
        var parts = source.Split('/').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        if (parts.Length is < 1 or > 4) return [];
        string rowStart = parts[0];
        string columnStart = parts.Length > 1 ? parts[1] : rowStart;
        string rowEnd = parts.Length > 2 ? parts[2] : rowStart;
        string columnEnd = parts.Length > 3 ? parts[3] : columnStart;
        return [("grid-row-start", rowStart), ("grid-column-start", columnStart), ("grid-row-end", rowEnd), ("grid-column-end", columnEnd)];
    }

    /// <summary>Expands grid-row / grid-column into their start
    /// and end longhands; a single value sets the start and an
    /// auto end.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandGridLine(string property, string source)
    {
        var parts = source.Split('/').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        if (parts.Length is < 1 or > 2) return [];
        return [(property + "-start", parts[0]), (property + "-end", parts.Length > 1 ? parts[1] : "auto")];
    }

    /// <summary>Expands the inset shorthand into the four physical offsets
    /// (top, right, bottom, left) in the 1-to-4-value pattern. An invalid
    /// token count expands to nothing. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandInset(string source)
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
        return [("top", top), ("right", right), ("bottom", bottom), ("left", left)];
    }

    /// <summary>Splits a one-or-two-value axis shorthand (overflow,
    /// overscroll-behavior, gap, animation-delay, animation-range,
    /// contain-intrinsic-size, interest-delay) into its two longhands: one
    /// value sets both, two set first then second. A comma (a multi-entry
    /// list) or any other arity expands to nothing: the shorthand is
    /// stored but sets no longhand. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandAxisPair(string first, string second, string source)
    {
        if (source.Contains(',')) return [];
        var tokens = Tokenize(source);
        if (tokens.Count == 1) return [(first, tokens[0]), (second, tokens[0])];
        if (tokens.Count == 2) return [(first, tokens[0]), (second, tokens[1])];
        return [];
    }

    /// <summary>Expands a place-* shorthand into its align/justify longhands:
    /// one token sets both axes (place-content: center sets align-content
    /// and justify-content), two set the block axis then the inline axis.
    /// Each token must belong to its axis's keyword set. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandPlace(string alignLonghand, string justifyLonghand, IReadOnlySet<string> alignSet, IReadOnlySet<string> justifySet, string source)
    {
        if (source.Contains(',')) return [];
        var tokens = Tokenize(source).Select(t => t.ToLowerInvariant()).ToArray();
        if (tokens.Length == 1)
        {
            if (!alignSet.Contains(tokens[0]) || !justifySet.Contains(tokens[0])) return [];
            return [(alignLonghand, tokens[0]), (justifyLonghand, tokens[0])];
        }
        if (tokens.Length == 2)
        {
            if (!alignSet.Contains(tokens[0]) || !justifySet.Contains(tokens[1])) return [];
            return [(alignLonghand, tokens[0]), (justifyLonghand, tokens[1])];
        }
        return [];
    }

    /// <summary>Expands text-wrap into text-wrap-mode and text-wrap-style:
    /// each token belongs to one group (wrap/nowrap are the mode, the rest
    /// the style); a token from neither group, or two from one group,
    /// expands to nothing. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandTextWrap(string source)
    {
        if (source.Contains(',')) return [];
        string? mode = null, style = null;
        foreach (var token in Tokenize(source).Select(t => t.ToLowerInvariant()))
        {
            if (token is "wrap" or "nowrap")
            {
                if (mode is not null) return [];
                mode = token;
            }
            else if (token is "auto" or "balance" or "pretty" or "stable")
            {
                if (style is not null) return [];
                style = token;
            }
            else return [];
        }
        if (mode is null && style is null) return [];
        return [("text-wrap-mode", mode ?? "wrap"), ("text-wrap-style", style ?? "auto")];
    }

    /// <summary>Expands font-synthesis into its four longhands: none sets
    /// every longhand to none (the shorthand's reset), otherwise each
    /// named longhand turns on (auto) and every unnamed one turns off
    /// (none). Duplicates or unknown tokens expand to nothing.
    /// (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandFontSynthesis(string source)
    {
        if (source.Contains(',')) return [];
        var tokens = Tokenize(source).Select(t => t.ToLowerInvariant()).ToArray();
        if (tokens.Length == 1 && tokens[0] == "none")
            return [("font-synthesis-weight", "none"), ("font-synthesis-style", "none"), ("font-synthesis-small-caps", "none"), ("font-synthesis-position", "none")];
        bool weight = false, style = false, smallCaps = false, position = false;
        foreach (var token in tokens)
        {
            switch (token)
            {
                case "weight": if (weight) return []; weight = true; break;
                case "style": if (style) return []; style = true; break;
                case "small-caps": if (smallCaps) return []; smallCaps = true; break;
                case "position": if (position) return []; position = true; break;
                default: return [];
            }
        }
        if (!weight && !style && !smallCaps && !position) return [];
        return [("font-synthesis-weight", weight ? "auto" : "none"), ("font-synthesis-style", style ? "auto" : "none"), ("font-synthesis-small-caps", smallCaps ? "auto" : "none"), ("font-synthesis-position", position ? "auto" : "none")];
    }

    /// <summary>Expands text-emphasis into text-emphasis-style and
    /// text-emphasis-color: a style keyword and/or a color, in either
    /// order. A token that is neither expands to nothing. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandTextEmphasis(string source)
    {
        if (source.Contains(',')) return [];
        string? style = null, color = null;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            if (lower is "none" or "filled" or "open" or "dot" or "circle" or "double-circle" or "triangle" or "sesame")
            {
                if (style is not null) return [];
                style = lower;
            }
            else if (CssColor.TryParse(token, out _) || lower is "transparent" or "currentcolor")
            {
                if (color is not null) return [];
                color = token;
            }
            else return [];
        }
        if (style is null && color is null) return [];
        return [("text-emphasis-style", style ?? "none"), ("text-emphasis-color", color ?? "currentcolor")];
    }

    /// <summary>Expands the container shorthand into container-name and
    /// container-type: a type keyword (normal/size/inline-size) and/or a
    /// name, in either order. (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandContainer(string source)
    {
        if (source.Contains(',')) return [];
        string? name = null, type = null;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            if (lower is "normal" or "size" or "inline-size")
            {
                if (type is not null) return [];
                type = lower;
            }
            else
            {
                if (name is not null) return [];
                name = token;
            }
        }
        if (name is null && type is null) return [];
        return [("container-name", name ?? "none"), ("container-type", type ?? "normal")];
    }

    /// <summary>Expands the caret shorthand into caret-color and caret-shape:
    /// a color (or auto) and/or a shape keyword, in either order.
    /// (Section 284.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandCaret(string source)
    {
        if (source.Contains(',')) return [];
        string? color = null, shape = null;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            if (lower is "bar" or "block" or "underscore")
            {
                if (shape is not null) return [];
                shape = lower;
            }
            else if (lower == "auto" || CssColor.TryParse(token, out _) || lower is "transparent" or "currentcolor")
            {
                if (color is not null) return [];
                color = token;
            }
            else return [];
        }
        if (color is null && shape is null) return [];
        return [("caret-color", color ?? "auto"), ("caret-shape", shape ?? "auto")];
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

    /// <summary>The image component of a background shorthand's FIRST
    /// layer: the balanced function text of a gradient or url() in that
    /// layer, or null when the first layer carries no image. Kept for
    /// first-layer callers; the background shorthand's own expansion
    /// (ExpandBackground) carries every layer.</summary>
    public static string? ExtractImage(string source)
    {
        int depth = 0; char quote = '\0'; int layerEnd = source.Length;
        for (int i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == ',' && depth == 0) { layerEnd = i; break; }
        }
        var layer = source[..layerEnd];
        foreach (var fn in new[] { "linear-gradient(", "repeating-linear-gradient(", "radial-gradient(", "repeating-radial-gradient(", "url(" })
        {
            int at = layer.IndexOf(fn, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            int d = 0; char q = '\0';
            for (int i = at; i < layer.Length; i++)
            {
                var c = layer[i];
                if (q != '\0') { if (c == q) q = '\0'; continue; }
                if (c is '\'' or '"') { q = c; continue; }
                if (c == '(') d++;
                else if (c == ')' && --d == 0) return layer[at..(i + 1)];
            }
            return null; // unbalanced -- an invalid value carries no image
        }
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
            if (CssLength.TryParse(head, out _) || CssCalc.TryParse(head, out var headCalc) && !headCalc.IsNumber) { sizeIndex = i; size = head; if (slash >= 0) lineHeight = token[(slash + 1)..]; break; }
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
                    if (CssLength.TryParse(token, out _) || CssCalc.TryParse(token, out var widthCalc) && !widthCalc.IsNumber) width = token;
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

    /// <summary>Expands the border-radius shorthand into its four
    /// corner longhands (CSS Backgrounds 3 section 5.1): one to
    /// four horizontal radii in the corner pattern of ExpandEdges
    /// (top-left, top-right, bottom-right, bottom-left), then an
    /// optional slash and one to four vertical radii; without the
    /// slash the vertical radii copy the horizontal ones. Each
    /// longhand's value is the corner's "horizontal vertical" pair,
    /// the longhand's own grammar. A token that is not a length,
    /// percentage or calc, a negative token, or a value count
    /// outside one to four on either side of the slash expands to
    /// nothing: the declaration is invalid and sets no longhand.
    /// (Section 274: before this expansion the shorthand reached
    /// no consumer at all -- the cascade carried the four logical
    /// name mappings and nothing read a radius value back, so
    /// paint drew square corners everywhere.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandBorderRadius(string source)
    {
        // Split on the top-level slash; a slash inside calc()
        // stays with its token.
        var parts = new List<string>();
        int depth = 0, start = 0;
        char quote = '\0';
        for (int i = 0; i <= source.Length; i++)
        {
            bool atEnd = i == source.Length;
            char c = atEnd ? '\0' : source[i];
            if (!atEnd)
            {
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c is '\'' or '"') quote = c;
                else if (c == '(') depth++;
                else if (c == ')') depth = Math.Max(0, depth - 1);
            }
            if (atEnd || (c == '/' && depth == 0 && quote == '\0'))
            {
                parts.Add(source[start..i].Trim());
                start = i + 1;
            }
        }
        if (parts.Count is < 1 or > 2) return [];
        var horizontal = Tokenize(parts[0]);
        var vertical = parts.Count > 1 ? Tokenize(parts[1]) : horizontal;
        if (horizontal.Count is < 1 or > 4 || vertical.Count is < 1 or > 4) return [];
        foreach (var token in horizontal.Concat(vertical))
        {
            if (token.StartsWith('-')) return [];
            if (!CssLength.TryParse(token, out _) && !(CssCalc.TryParse(token, out var calc) && !calc.IsNumber)) return [];
        }
        static string[] CornerValues(IReadOnlyList<string> values) => values.Count switch
        {
            1 => [values[0], values[0], values[0], values[0]],
            2 => [values[0], values[1], values[0], values[1]],
            3 => [values[0], values[1], values[2], values[1]],
            _ => [values[0], values[1], values[2], values[3]],
        };
        var h = CornerValues(horizontal);
        var v = CornerValues(vertical);
        return [
            ("border-top-left-radius", h[0] + " " + v[0]),
            ("border-top-right-radius", h[1] + " " + v[1]),
            ("border-bottom-right-radius", h[2] + " " + v[2]),
            ("border-bottom-left-radius", h[3] + " " + v[3]),
        ];
    }

    /// <summary>Expands the text-decoration shorthand into the
    /// longhands it sets (CSS Text Decoration 4): the line keywords

    /// (underline / overline / line-through, space-joined, or none),
    /// the style (solid / double / dotted / dashed / wavy), the
    /// color, and the thickness (a length, or auto / from-font).
    /// Every longhand is always emitted -- with its initial value
    /// where the shorthand omits the component -- because the
    /// shorthand resets them all. An unparseable token invalidates
    /// the whole declaration (an empty expansion), as the other
    /// shorthand expansions treat surplus tokens. (Leads backlog
    /// block B item 1: the UA link rule and author resets alike
    /// write the shorthand.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandTextDecoration(string source)
    {
        var lines = new List<string>();
        string? style = null, color = null, thickness = null;
        bool none = false;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            switch (lower)
            {
                case "underline": case "overline": case "line-through": case "blink":
                    if (none) return [];
                    lines.Add(lower); break;
                case "none":
                    if (lines.Count > 0) return [];
                    none = true; break;
                case "solid": case "double": case "dotted": case "dashed": case "wavy":
                    if (style is not null) return [];
                    style = lower; break;
                case "auto": case "from-font":
                    if (thickness is not null) return [];
                    thickness = lower; break;
                default:
                    if (CssLength.TryParse(token, out _) || CssCalc.TryParse(token, out var calc) && !calc.IsNumber)
                    { if (thickness is not null) return []; thickness = token; }
                    else if (CssColor.TryParse(token, out _))
                    { if (color is not null) return []; color = token; }
                    else return [];
                    break;
            }
        }
        if (lines.Count == 0 && !none && style is null && color is null && thickness is null) return [];
        return [
            ("text-decoration-line", none || lines.Count == 0 ? "none" : string.Join(" ", lines)),
            ("text-decoration-style", style ?? "solid"),
            ("text-decoration-color", color ?? "currentcolor"),
            ("text-decoration-thickness", thickness ?? "auto"),
        ];
    }

    /// <summary>Splits a one- or two-value axis shorthand value
    /// (margin-inline, padding-block, inset-inline and kin): one
    /// value sets both ends, two set start then end. Null when the
    /// value count is neither.</summary>
    private static (string Start, string End)? SplitAxisValues(string source)
    {
        var parts = Tokenize(source);
        return parts.Count switch
        {
            1 => (parts[0], parts[0]),
            2 => (parts[0], parts[1]),
            _ => null,
        };
    }

    /// <summary>Expands a logical axis shorthand (margin-inline,
    /// margin-block, padding-inline, padding-block, inset-inline,
    /// inset-block) into its logical longhands
    /// (&lt;property&gt;-start / -end). The logical longhands are
    /// what the cascade carries; ResolveStyle translates them to
    /// physical properties once the element's direction is known.
    /// (Leads backlog block B item 4.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandLogicalAxis(string property, string source)
    {
        if (SplitAxisValues(source) is not { } axis) return [];
        return [(property + "-start", axis.Start), (property + "-end", axis.End)];
    }

    /// <summary>Expands a logical border axis shorthand
    /// (border-inline, border-block) into its logical longhands:
    /// the border shorthand's width / style / color, fanned out
    /// to the axis's start and end sides (border-inline-start-width
    /// and kin). (Leads backlog block B item 4.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandBorderAxis(string axis, string source)
    {
        var result = new List<(string, string)>();
        foreach (var (property, value) in ExpandBorder(source))
        {
            var component = property["border-".Length..];
            result.Add(($"border-{axis}-start-{component}", value));
            result.Add(($"border-{axis}-end-{component}", value));
        }
        return result;
    }

    /// <summary>Expands the list-style shorthand into the longhands
    /// it sets (CSS Lists 3): a type (a counter-style name, a string,
    /// or none), a position (inside / outside) and an image (a url()
    /// or none), in any order. Every longhand is always emitted --
    /// with its initial value where the shorthand omits the
    /// component -- because the shorthand resets them all. A lone
    /// none sets the type (the reading authors use to suppress
    /// markers); none given twice sets type and image both.
    /// (Leads backlog block B item 2.)</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandListStyle(string source)
    {
        string? type = null, position = null, image = null;
        foreach (var token in Tokenize(source))
        {
            var lower = token.ToLowerInvariant();
            switch (lower)
            {
                case "inside": case "outside":
                    if (position is not null) return [];
                    position = lower; break;
                case "none":
                    if (type is null) type = "none";
                    else if (image is null) image = "none";
                    else return [];
                    break;
                default:
                    if (lower.StartsWith("url(", StringComparison.Ordinal))
                    { if (image is not null) return []; image = token; }
                    else { if (type is not null) return []; type = token; }
                    break;
            }
        }
        if (type is null && position is null && image is null) return [];
        return [
            ("list-style-type", type ?? "disc"),
            ("list-style-position", position ?? "outside"),
            ("list-style-image", image ?? "none"),
        ];
    }

    /// <summary>Expands the background shorthand into the longhands it
    /// sets, layer by layer (CSS Backgrounds 3): each comma-separated
    /// layer contributes an image, a position, a size, a repeat, an
    /// origin, a clip and an attachment, joined into the per-layer
    /// comma lists the longhands carry, and the color comes from the
    /// shorthand as a whole (ExtractColor, as before). Every longhand
    /// is always emitted -- with its initial value where a layer omits
    /// the component -- because the shorthand resets them all.
    /// Position and size components are carried verbatim as token
    /// text; the paint layer parses them.</summary>
    public static IReadOnlyList<(string Property, string Value)> ExpandBackground(string source)
    {
        var images = new List<string>();
        var positions = new List<string>();
        var sizes = new List<string>();
        var repeats = new List<string>();
        var origins = new List<string>();
        var clips = new List<string>();
        var attachments = new List<string>();
        foreach (var layer in SplitBackgroundLayers(source))
        {
            string? image = null, attachment = null, box1 = null, box2 = null;
            var position = new List<string>();
            var size = new List<string>();
            var repeat = new List<string>();
            bool afterSlash = false;
            foreach (var token in TokenizeBackgroundLayer(layer))
            {
                var lower = token.ToLowerInvariant();
                if (token == "/") { afterSlash = true; continue; }
                if (image is null && (lower.StartsWith("url(", StringComparison.Ordinal)
                    || lower.Contains("gradient(", StringComparison.Ordinal)
                    || lower == "none"))
                { image = token; continue; }
                if (lower is "repeat-x" or "repeat-y") { repeat.Clear(); repeat.Add(lower); continue; }
                if (lower is "repeat" or "no-repeat" or "space" or "round") { if (repeat.Count < 2) repeat.Add(lower); continue; }
                if (lower is "scroll" or "fixed" or "local") { attachment = lower; continue; }
                if (lower is "border-box" or "padding-box" or "content-box")
                {
                    if (box1 is null) box1 = lower; else if (box2 is null) box2 = lower;
                    continue;
                }
                if (CssColor.TryParse(token, out _)) continue; // the color is carried whole-shorthand below
                if (afterSlash) size.Add(token); else position.Add(token);
            }
            images.Add(image ?? "none");
            positions.Add(position.Count == 0 ? "0% 0%" : string.Join(" ", position));
            sizes.Add(size.Count == 0 ? "auto" : string.Join(" ", size));
            repeats.Add(repeat.Count == 0 ? "repeat" : string.Join(" ", repeat));
            origins.Add(box1 ?? "padding-box");
            clips.Add(box2 ?? box1 ?? "border-box");
            attachments.Add(attachment ?? "scroll");
        }
        if (images.Count == 0) { images.Add("none"); positions.Add("0% 0%"); sizes.Add("auto"); repeats.Add("repeat"); origins.Add("padding-box"); clips.Add("border-box"); attachments.Add("scroll"); }
        return [
            ("background-color", ExtractColor(source) ?? "transparent"),
            ("background-image", string.Join(", ", images)),
            ("background-position", string.Join(", ", positions)),
            ("background-size", string.Join(", ", sizes)),
            ("background-repeat", string.Join(", ", repeats)),
            ("background-origin", string.Join(", ", origins)),
            ("background-clip", string.Join(", ", clips)),
            ("background-attachment", string.Join(", ", attachments)),
        ];
    }

    /// <summary>Splits a background shorthand value into its layers at
    /// top-level commas (parentheses and quotes do not split).</summary>
    private static List<string> SplitBackgroundLayers(string source)
    {
        var layers = new List<string>();
        int depth = 0, start = 0; char quote = '\0';
        for (int i = 0; i <= source.Length; i++)
        {
            if (i == source.Length) { layers.Add(source[start..]); break; }
            var c = source[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == ',' && depth == 0) { layers.Add(source[start..i]); start = i + 1; }
        }
        return layers.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
    }

    /// <summary>Tokenizes one background layer: whitespace splits at
    /// the top level, and a top-level '/' (the position/size
    /// separator) is a token of its own, glued or not.</summary>
    private static List<string> TokenizeBackgroundLayer(string layer)
    {
        var tokens = new List<string>();
        int depth = 0, start = -1; char quote = '\0';
        for (int i = 0; i <= layer.Length; i++)
        {
            bool atEnd = i == layer.Length;
            char c = atEnd ? ' ' : layer[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            bool slash = !atEnd && depth == 0 && quote == '\0' && c == '/';
            bool boundary = atEnd || slash || (depth == 0 && quote == '\0' && char.IsWhiteSpace(c));
            if (slash)
            {
                if (start >= 0 && i > start) tokens.Add(layer[start..i]);
                tokens.Add("/");
                start = -1;
                continue;
            }
            if (boundary)
            {
                if (start >= 0 && i > start) tokens.Add(layer[start..i]);
                start = -1;
            }
            else if (start < 0) start = i;
        }
        return tokens;
    }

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

/// <summary>An sRGB color with channels in 0..1. Supports #rgb, #rrggbb, #rrggbbaa, rgb()/rgba(), the full CSS Color 4 named set, and the HTML legacy colour rules.</summary>
public readonly record struct CssColor(double R, double G, double B, double A = 1)
{
    public static bool TryParse(string source, out CssColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(source)) return false;
        try { color = Parse(source); return true; }
        catch (FormatException) { return false; }
    }

    /// <summary>Rewrites every light-dark() occurrence in a value
    /// string, keeping the light argument (the dark one when
    /// <paramref name="dark"/> is set). Arguments may nest functions;
    /// the split is the first top-level comma and the match is the
    /// balancing close parenthesis. A malformed occurrence is copied
    /// through untouched.</summary>
    public static string ResolveLightDark(string value, bool dark)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        int i = 0;
        while (i < value.Length)
        {
            int at = value.IndexOf("light-dark(", i, StringComparison.OrdinalIgnoreCase);
            if (at < 0) { builder.Append(value, i, value.Length - i); break; }
            int depth = 0, comma = -1, close = -1;
            for (int j = at + 10; j < value.Length; j++)
            {
                var c = value[j];
                if (c == '(') depth++;
                else if (c == ')') { depth--; if (depth == 0) { close = j; break; } }
                else if (c == ',' && depth == 1 && comma < 0) comma = j;
            }
            if (close < 0 || comma < 0) { builder.Append(value, i, value.Length - i); break; }
            builder.Append(value, i, at);
            var chosen = dark ? value[(comma + 1)..close] : value[(at + 11)..comma];
            builder.Append(ResolveLightDark(chosen.Trim(), dark));
            i = close + 1;
        }
        return builder.ToString();
    }

    public static CssColor Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source); source = source.Trim();
        if (source.StartsWith("light-dark(", StringComparison.OrdinalIgnoreCase) && source.EndsWith(')'))
        {
            // Context-free fallback: the light argument wins. The
            // cascade resolves light-dark() at computed-value time
            // against the element's used color scheme (Cascade's
            // ResolveLightDark), so a computed value reaching this
            // parser no longer contains the function; this branch
            // serves direct parses with no element context.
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
                if (hex.Length == 4) return new(Hex(hex[0]) / 15.0, Hex(hex[1]) / 15.0, Hex(hex[2]) / 15.0, Hex(hex[3]) / 15.0);
                if (hex.Length == 6 || hex.Length == 8)
                {
                    double Byte(int i) => Convert.ToInt32(hex.Substring(i, 2), 16) / 255.0;
                    return new(Byte(0), Byte(2), Byte(4), hex.Length == 8 ? Byte(6) : 1);
                }
            }
            catch (FormatException) { }
            throw new FormatException($"Invalid CSS color '{source}'.");
        }
        if (source.Contains('(')) return ParseFunctionColor(source);
        var keyword = source.ToLowerInvariant();
        // transparent is a separate keyword, not a named color: keep its
        // existing handling (alpha zero) and keep it out of the table.
        if (keyword == "transparent") return new(0, 0, 0, 0);
        if (NamedColors.TryGetValue(keyword, out var named)) return named;
        throw new FormatException($"Unknown CSS color '{source}'.");
        static int Hex(char c) => c switch { >= '0' and <= '9' => c - '0', >= 'a' and <= 'f' => c - 'a' + 10, >= 'A' and <= 'F' => c - 'A' + 10, _ => throw new FormatException("Bad hex digit.") };
    }

    // The full CSS Color 4 section 6.1 named-color table (148 keywords), in
    // spec order. Alias pairs share one value (aqua/cyan,
    // fuchsia/magenta); each gray/grey spelling pair shares one value.
    // currentcolor is not a named color and stays out of this table.
    private static CssColor Packed(int hex) =>
        new(((hex >> 16) & 0xFF) / 255.0, ((hex >> 8) & 0xFF) / 255.0, (hex & 0xFF) / 255.0);

    private static readonly Dictionary<string, CssColor> NamedColors = new(StringComparer.Ordinal)
    {
        ["aliceblue"] = Packed(0xF0F8FF), ["antiquewhite"] = Packed(0xFAEBD7),
        ["aqua"] = Packed(0x00FFFF), ["aquamarine"] = Packed(0x7FFFD4),
        ["azure"] = Packed(0xF0FFFF), ["beige"] = Packed(0xF5F5DC),
        ["bisque"] = Packed(0xFFE4C4), ["black"] = Packed(0x000000),
        ["blanchedalmond"] = Packed(0xFFEBCD), ["blue"] = Packed(0x0000FF),
        ["blueviolet"] = Packed(0x8A2BE2), ["brown"] = Packed(0xA52A2A),
        ["burlywood"] = Packed(0xDEB887), ["cadetblue"] = Packed(0x5F9EA0),
        ["chartreuse"] = Packed(0x7FFF00), ["chocolate"] = Packed(0xD2691E),
        ["coral"] = Packed(0xFF7F50), ["cornflowerblue"] = Packed(0x6495ED),
        ["cornsilk"] = Packed(0xFFF8DC), ["crimson"] = Packed(0xDC143C),
        ["cyan"] = Packed(0x00FFFF), ["darkblue"] = Packed(0x00008B),
        ["darkcyan"] = Packed(0x008B8B), ["darkgoldenrod"] = Packed(0xB8860B),
        ["darkgray"] = Packed(0xA9A9A9), ["darkgreen"] = Packed(0x006400),
        ["darkgrey"] = Packed(0xA9A9A9), ["darkkhaki"] = Packed(0xBDB76B),
        ["darkmagenta"] = Packed(0x8B008B), ["darkolivegreen"] = Packed(0x556B2F),
        ["darkorange"] = Packed(0xFF8C00), ["darkorchid"] = Packed(0x9932CC),
        ["darkred"] = Packed(0x8B0000), ["darksalmon"] = Packed(0xE9967A),
        ["darkseagreen"] = Packed(0x8FBC8F), ["darkslateblue"] = Packed(0x483D8B),
        ["darkslategray"] = Packed(0x2F4F4F), ["darkslategrey"] = Packed(0x2F4F4F),
        ["darkturquoise"] = Packed(0x00CED1), ["darkviolet"] = Packed(0x9400D3),
        ["deeppink"] = Packed(0xFF1493), ["deepskyblue"] = Packed(0x00BFFF),
        ["dimgray"] = Packed(0x696969), ["dimgrey"] = Packed(0x696969),
        ["dodgerblue"] = Packed(0x1E90FF), ["firebrick"] = Packed(0xB22222),
        ["floralwhite"] = Packed(0xFFFAF0), ["forestgreen"] = Packed(0x228B22),
        ["fuchsia"] = Packed(0xFF00FF), ["gainsboro"] = Packed(0xDCDCDC),
        ["ghostwhite"] = Packed(0xF8F8FF), ["gold"] = Packed(0xFFD700),
        ["goldenrod"] = Packed(0xDAA520), ["gray"] = Packed(0x808080),
        ["green"] = Packed(0x008000), ["greenyellow"] = Packed(0xADFF2F),
        ["grey"] = Packed(0x808080), ["honeydew"] = Packed(0xF0FFF0),
        ["hotpink"] = Packed(0xFF69B4), ["indianred"] = Packed(0xCD5C5C),
        ["indigo"] = Packed(0x4B0082), ["ivory"] = Packed(0xFFFFF0),
        ["khaki"] = Packed(0xF0E68C), ["lavender"] = Packed(0xE6E6FA),
        ["lavenderblush"] = Packed(0xFFF0F5), ["lawngreen"] = Packed(0x7CFC00),
        ["lemonchiffon"] = Packed(0xFFFACD), ["lightblue"] = Packed(0xADD8E6),
        ["lightcoral"] = Packed(0xF08080), ["lightcyan"] = Packed(0xE0FFFF),
        ["lightgoldenrodyellow"] = Packed(0xFAFAD2), ["lightgray"] = Packed(0xD3D3D3),
        ["lightgreen"] = Packed(0x90EE90), ["lightgrey"] = Packed(0xD3D3D3),
        ["lightpink"] = Packed(0xFFB6C1), ["lightsalmon"] = Packed(0xFFA07A),
        ["lightseagreen"] = Packed(0x20B2AA), ["lightskyblue"] = Packed(0x87CEFA),
        ["lightslategray"] = Packed(0x778899), ["lightslategrey"] = Packed(0x778899),
        ["lightsteelblue"] = Packed(0xB0C4DE), ["lightyellow"] = Packed(0xFFFFE0),
        ["lime"] = Packed(0x00FF00), ["limegreen"] = Packed(0x32CD32),
        ["linen"] = Packed(0xFAF0E6), ["magenta"] = Packed(0xFF00FF),
        ["maroon"] = Packed(0x800000), ["mediumaquamarine"] = Packed(0x66CDAA),
        ["mediumblue"] = Packed(0x0000CD), ["mediumorchid"] = Packed(0xBA55D3),
        ["mediumpurple"] = Packed(0x9370DB), ["mediumseagreen"] = Packed(0x3CB371),
        ["mediumslateblue"] = Packed(0x7B68EE), ["mediumspringgreen"] = Packed(0x00FA9A),
        ["mediumturquoise"] = Packed(0x48D1CC), ["mediumvioletred"] = Packed(0xC71585),
        ["midnightblue"] = Packed(0x191970), ["mintcream"] = Packed(0xF5FFFA),
        ["mistyrose"] = Packed(0xFFE4E1), ["moccasin"] = Packed(0xFFE4B5),
        ["navajowhite"] = Packed(0xFFDEAD), ["navy"] = Packed(0x000080),
        ["oldlace"] = Packed(0xFDF5E6), ["olive"] = Packed(0x808000),
        ["olivedrab"] = Packed(0x6B8E23), ["orange"] = Packed(0xFFA500),
        ["orangered"] = Packed(0xFF4500), ["orchid"] = Packed(0xDA70D6),
        ["palegoldenrod"] = Packed(0xEEE8AA), ["palegreen"] = Packed(0x98FB98),
        ["paleturquoise"] = Packed(0xAFEEEE), ["palevioletred"] = Packed(0xDB7093),
        ["papayawhip"] = Packed(0xFFEFD5), ["peachpuff"] = Packed(0xFFDAB9),
        ["peru"] = Packed(0xCD853F), ["pink"] = Packed(0xFFC0CB),
        ["plum"] = Packed(0xDDA0DD), ["powderblue"] = Packed(0xB0E0E6),
        ["purple"] = Packed(0x800080), ["rebeccapurple"] = Packed(0x663399),
        ["red"] = Packed(0xFF0000), ["rosybrown"] = Packed(0xBC8F8F),
        ["royalblue"] = Packed(0x4169E1), ["saddlebrown"] = Packed(0x8B4513),
        ["salmon"] = Packed(0xFA8072), ["sandybrown"] = Packed(0xF4A460),
        ["seagreen"] = Packed(0x2E8B57), ["seashell"] = Packed(0xFFF5EE),
        ["sienna"] = Packed(0xA0522D), ["silver"] = Packed(0xC0C0C0),
        ["skyblue"] = Packed(0x87CEEB), ["slateblue"] = Packed(0x6A5ACD),
        ["slategray"] = Packed(0x708090), ["slategrey"] = Packed(0x708090),
        ["snow"] = Packed(0xFFFAFA), ["springgreen"] = Packed(0x00FF7F),
        ["steelblue"] = Packed(0x4682B4), ["tan"] = Packed(0xD2B48C),
        ["teal"] = Packed(0x008080), ["thistle"] = Packed(0xD8BFD8),
        ["tomato"] = Packed(0xFF6347), ["turquoise"] = Packed(0x40E0D0),
        ["violet"] = Packed(0xEE82EE), ["wheat"] = Packed(0xF5DEB3),
        ["white"] = Packed(0xFFFFFF), ["whitesmoke"] = Packed(0xF5F5F5),
        ["yellow"] = Packed(0xFFFF00), ["yellowgreen"] = Packed(0x9ACD32),
    };

    /// <summary>Tries the HTML Standard's "rules for parsing a legacy
    /// color value" (used by presentational hints such as bgcolor):
    /// returns false for the empty string and for transparent, and a
    /// color for every other input (other text is coerced to digits
    /// per the algorithm, so parsing cannot fail past those cases).</summary>
    public static bool TryParseLegacyColor(string? source, out CssColor color)
    {
        color = default;
        if (source is null) return false;
        try { color = ParseLegacyColor(source); return true; }
        catch (FormatException) { return false; }
    }

    /// <summary>Parses a legacy color value per the HTML Standard
    /// (section 2.3.6, rules for parsing a legacy color value): the empty
    /// input fails; ASCII whitespace is stripped; transparent fails;
    /// named colors resolve; #rgb resolves digit x 17; then non-BMP
    /// code points become "00", input truncates to 128 code points,
    /// one leading # drops, non-hex becomes "0", the digits pad to a
    /// multiple of three, split into three components, overlong
    /// components shed leading chars to length 8, then leading zeros
    /// while longer than two, then truncate to two.</summary>
    public static CssColor ParseLegacyColor(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length == 0) throw new FormatException("Empty legacy color.");
        static bool White(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';
        int start = 0, end = source.Length;
        while (start < end && White(source[start])) start++;
        while (end > start && White(source[end - 1])) end--;
        var runes = source[start..end].EnumerateRunes().ToList();
        static bool HexDigit(Rune r) =>
            (r.Value >= '0' && r.Value <= '9') || (r.Value >= 'a' && r.Value <= 'f') || (r.Value >= 'A' && r.Value <= 'F');
        static int HexValue(Rune r) =>
            r.Value <= '9' ? (int)r.Value - '0' : (int)(r.Value & ~0x20u) - 'A' + 10;
        if (AsciiEqualsIgnoreCase(runes, "transparent")) throw new FormatException("Transparent is not a legacy color.");
        if (runes.All(r => r.Value <= 0xFFFF)
            && NamedColors.TryGetValue(string.Concat(runes.Select(r => (char)r.Value)).ToLowerInvariant(), out var named))
            return named;
        if (runes.Count == 4 && runes[0].Value == '#' && HexDigit(runes[1]) && HexDigit(runes[2]) && HexDigit(runes[3]))
            return new(HexValue(runes[1]) * 17 / 255.0, HexValue(runes[2]) * 17 / 255.0, HexValue(runes[3]) * 17 / 255.0);
        var digits = new List<Rune>();
        foreach (var r in runes)
        {
            if (r.Value > 0xFFFF) { digits.Add(new Rune('0')); digits.Add(new Rune('0')); }
            else digits.Add(r);
        }
        if (digits.Count > 128) digits.RemoveRange(128, digits.Count - 128);
        if (digits.Count > 0 && digits[0].Value == '#') digits.RemoveAt(0);
        for (int i = 0; i < digits.Count; i++)
            if (!HexDigit(digits[i])) digits[i] = new Rune('0');
        while (digits.Count == 0 || digits.Count % 3 != 0) digits.Add(new Rune('0'));
        var codePoints = digits.ToArray();
        int length = codePoints.Length / 3;
        var parts = new Rune[][] { codePoints[..length], codePoints[length..(2 * length)], codePoints[(2 * length)..] };
        if (length > 8)
        {
            for (int p = 0; p < 3; p++) parts[p] = parts[p][(length - 8)..];
            length = 8;
        }
        while (length > 2 && parts[0][0].Value == '0' && parts[1][0].Value == '0' && parts[2][0].Value == '0')
        {
            for (int p = 0; p < 3; p++) parts[p] = parts[p][1..];
            length--;
        }
        if (length > 2)
            for (int p = 0; p < 3; p++) parts[p] = parts[p][..2];
        static double Component(Rune[] hex)
        {
            uint value = 0;
            foreach (var r in hex) value = value * 16 + (uint)HexValue(r);
            return value > 255 ? 1 : value / 255.0;
        }
        return new(Component(parts[0]), Component(parts[1]), Component(parts[2]));
    }

    private static bool AsciiEqualsIgnoreCase(List<Rune> runes, string ascii)
    {
        if (runes.Count != ascii.Length) return false;
        for (int i = 0; i < ascii.Length; i++)
        {
            var v = runes[i].Value;
            if (v > 0x7F) return false;
            if ((v | 0x20) != (ascii[i] | 0x20)) return false;
        }
        return true;
    }

    // ---- CSS Color 4/5 function forms (Tier-3 slice A, 2026-12-03).
    // hsl()/hsla() in both the legacy comma syntax and the modern
    // space/slash syntax; lab()/lch() (CIE, D50) and oklab()/oklch()
    // converted to sRGB; color-mix() in srgb or oklab. Channels are
    // clamped to 0..1 on return: out-of-gamut Lab/OKLab results clip,
    // which is the paint behaviour every consumer here wants.

    private static CssColor ParseFunctionColor(string source)
    {
        int open = source.IndexOf('(');
        if (open < 0 || !source.EndsWith(')')) throw new FormatException($"Invalid CSS color '{source}'.");
        var name = source[..open].Trim().ToLowerInvariant();
        var inner = source[(open + 1)..^1];
        switch (name)
        {
            case "rgb":
            case "rgba":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                double Channel(string p) => p.EndsWith('%') ? Num(p[..^1]) / 100 : Num(p) / 255;
                return new(Clamp01(Channel(tokens[0])), Clamp01(Channel(tokens[1])), Clamp01(Channel(tokens[2])), alpha);
            }
            case "hsl":
            case "hsla":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                var (r, g, b) = HslToRgb(AngleDeg(tokens[0]), Percent(tokens[1]), Percent(tokens[2]));
                return new(r, g, b, alpha);
            }
            case "lab":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                var (r, g, b) = LabToSrgb(Percent(tokens[0]) * 100, LabComponent(tokens[1], 125), LabComponent(tokens[2], 125));
                return new(Clamp01(r), Clamp01(g), Clamp01(b), alpha);
            }
            case "lch":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                double L = Percent(tokens[0]) * 100, C = LabComponent(tokens[1], 150), h = AngleDeg(tokens[2]) * Math.PI / 180;
                var (r, g, b) = LabToSrgb(L, C * Math.Cos(h), C * Math.Sin(h));
                return new(Clamp01(r), Clamp01(g), Clamp01(b), alpha);
            }
            case "oklab":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                var (r, g, b) = OkLabToSrgb(Percent(tokens[0]), LabComponent(tokens[1], 0.4), LabComponent(tokens[2], 0.4));
                return new(Clamp01(r), Clamp01(g), Clamp01(b), alpha);
            }
            case "oklch":
            {
                var (tokens, alpha) = SplitArgs(inner);
                if (tokens.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
                double L = Percent(tokens[0]), C = LabComponent(tokens[1], 0.4), h = AngleDeg(tokens[2]) * Math.PI / 180;
                var (r, g, b) = OkLabToSrgb(L, C * Math.Cos(h), C * Math.Sin(h));
                return new(Clamp01(r), Clamp01(g), Clamp01(b), alpha);
            }
            case "color-mix":
                return ParseColorMix(inner, source);
            default:
                throw new FormatException($"Unknown CSS color '{source}'.");
        }
    }

    private static CssColor ParseColorMix(string inner, string source)
    {
        var parts = SplitTopLevel(inner, ',');
        if (parts.Count != 3) throw new FormatException($"Invalid CSS color '{source}'.");
        var method = parts[0].Trim().ToLowerInvariant();
        if (!method.StartsWith("in ")) throw new FormatException($"Invalid CSS color '{source}'.");
        var space = method[3..].Trim();
        var (text1, p1) = ExtractPercent(parts[1]);
        var (text2, p2) = ExtractPercent(parts[2]);
        if (p1 is null && p2 is null) { p1 = 50; p2 = 50; }
        else if (p1 is null) p1 = 100 - p2;
        else if (p2 is null) p2 = 100 - p1;
        double sum = p1.Value + p2.Value;
        if (sum <= 0) return new(0, 0, 0, 0);
        double w1 = p1.Value / sum, w2 = p2.Value / sum, alphaScale = Math.Min(1, sum / 100);
        var c1 = Parse(text1);
        var c2 = Parse(text2);
        if (space == "oklch" || space == "oklab")
        {
            // Mix in OKLab by way of each colour's sRGB->OKLab round trip.
            var (l1, a1, b1) = SrgbToOkLab(c1);
            var (l2, a2, b2) = SrgbToOkLab(c2);
            var (r, g, b) = OkLabToSrgb(l1 * w1 + l2 * w2, a1 * w1 + a2 * w2, b1 * w1 + b2 * w2);
            return new(Clamp01(r), Clamp01(g), Clamp01(b), (c1.A * w1 + c2.A * w2) * alphaScale);
        }
        // Default and "in srgb": premultiplied-alpha weighted mix.
        double a = c1.A * w1 + c2.A * w2;
        double Mix(double x, double y, double ax, double ay) => a > 0 ? (x * ax * w1 + y * ay * w2) / a : (x * w1 + y * w2);
        return new(Clamp01(Mix(c1.R, c2.R, c1.A, c2.A)), Clamp01(Mix(c1.G, c2.G, c1.A, c2.A)), Clamp01(Mix(c1.B, c2.B, c1.A, c2.A)), a * alphaScale);
    }

    private static (string Text, double? Percent) ExtractPercent(string part)
    {
        part = part.Trim();
        int depth = 0, lastSpace = -1;
        for (int i = 0; i < part.Length; i++)
        {
            var c = part[i];
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == ' ' && depth == 0) lastSpace = i;
        }
        if (lastSpace > 0)
        {
            var tail = part[(lastSpace + 1)..].Trim();
            if (tail.EndsWith('%') && double.TryParse(tail[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
                return (part[..lastSpace].Trim(), p);
        }
        return (part, null);
    }

    private static List<string> SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (c == separator && depth == 0) { parts.Add(text[start..i]); start = i + 1; }
        }
        parts.Add(text[start..]);
        return parts;
    }

    // Splits a colour function's arguments: legacy comma form (alpha is
    // the 4th component) or modern space form with an optional "/ alpha".
    private static (List<string> Tokens, double Alpha) SplitArgs(string inner)
    {
        if (SplitTopLevel(inner, ',') is { Count: > 1 } commaParts)
        {
            var tokens = commaParts.Select(p => p.Trim()).ToList();
            double alpha = 1;
            if (tokens.Count == 4) { alpha = AlphaValue(tokens[3]); tokens.RemoveAt(3); }
            return (tokens, alpha);
        }
        var slash = SplitTopLevel(inner, '/');
        var main = slash[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToList();
        double a = slash.Count > 1 ? AlphaValue(slash[1].Trim()) : 1;
        return (main, a);
    }

    private static double Num(string token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException($"Invalid CSS number '{token}'.");

    private static double AlphaValue(string token) =>
        token == "none" ? 1 : token.EndsWith('%') ? Clamp01(Num(token[..^1]) / 100) : Clamp01(Num(token));

    private static double Percent(string token) =>
        token == "none" ? 0 : token.EndsWith('%') ? Num(token[..^1]) / 100 : throw new FormatException($"Expected a percentage, got '{token}'.");

    private static double LabComponent(string token, double percentScale) =>
        token == "none" ? 0 : token.EndsWith('%') ? Num(token[..^1]) / 100 * percentScale : Num(token);

    private static double AngleDeg(string token)
    {
        if (token == "none") return 0;
        var t = token.ToLowerInvariant();
        if (t.EndsWith("turn")) return Num(t[..^4]) * 360;
        if (t.EndsWith("grad")) return Num(t[..^4]) * 0.9;
        if (t.EndsWith("rad")) return Num(t[..^3]) * 180 / Math.PI;
        if (t.EndsWith("deg")) return Num(t[..^3]);
        return Num(t);
    }

    private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    private static (double R, double G, double B) HslToRgb(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360;
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return (r + m, g + m, b + m);
    }

    private static (double R, double G, double B) LabToSrgb(double L, double a, double b)
    {
        // CIE Lab (D50 white) -> XYZ D50 -> Bradford-adapted XYZ D65 -> sRGB.
        double fy = (L + 16) / 116, fx = fy + a / 500, fz = fy - b / 200;
        double F(double t) => t > 6.0 / 29 ? t * t * t : 3 * (6.0 / 29) * (6.0 / 29) * (t - 16.0 / 116);
        double x = 0.96422 * F(fx), y = (L > 216.0 / 27 ? Math.Pow((L + 16) / 116, 3) : L / 903.3) * 1.0, z = 0.82521 * F(fz);
        // Bradford D50 -> D65.
        double xd = 0.9555766 * x - 0.0230393 * y + 0.0631636 * z;
        double yd = -0.0282895 * x + 1.0099416 * y + 0.0210077 * z;
        double zd = 0.0122982 * x - 0.0204830 * y + 1.3299098 * z;
        return LinearSrgbToSrgb(
            3.2404542 * xd - 1.5371385 * yd - 0.4985314 * zd,
            -0.9692660 * xd + 1.8760108 * yd + 0.0415560 * zd,
            0.0556434 * xd - 0.2040259 * yd + 1.0572252 * zd);
    }

    private static (double R, double G, double B) OkLabToSrgb(double L, double a, double b)
    {
        double l = Math.Pow(L + 0.3963377774 * a + 0.2158037573 * b, 3);
        double m = Math.Pow(L - 0.1055613458 * a - 0.0638541728 * b, 3);
        double s = Math.Pow(L - 0.0894841775 * a - 1.2914855480 * b, 3);
        return LinearSrgbToSrgb(
            +4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    private static (double L, double A, double B) SrgbToOkLab(CssColor c)
    {
        double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        double l = 0.4122214708 * Lin(c.R) + 0.5363325363 * Lin(c.G) + 0.0514459929 * Lin(c.B);
        double m = 0.2119034982 * Lin(c.R) + 0.6806995451 * Lin(c.G) + 0.1073969566 * Lin(c.B);
        double s = 0.0883024619 * Lin(c.R) + 0.2817188376 * Lin(c.G) + 0.6299787005 * Lin(c.B);
        l = Math.Cbrt(l); m = Math.Cbrt(m); s = Math.Cbrt(s);
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    private static (double R, double G, double B) LinearSrgbToSrgb(double r, double g, double b)
    {
        double Gamma(double v) => v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
        return (Gamma(r), Gamma(g), Gamma(b));
    }

}
