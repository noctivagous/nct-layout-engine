namespace Nct.Layout;

/// <summary>One named size class for a subtree: it matches when the subtree's own available
/// size is within the given maxima. A null maximum leaves that axis unconstrained; a rule
/// with both maxima null is the catch-all.</summary>
public sealed record BreakpointRule(string Name, double? MaxWidth = null, double? MaxHeight = null);

/// <summary>Ordered breakpoint rules over a subtree's own available size — the subtree-level
/// counterpart of <see cref="Device"/>'s viewport profiles. A component (a keyboard panel, a
/// settings section) picks a scaffold set or a variant by the space it was actually given,
/// which changes when it moves between a wide drawer and a narrow floating window even
/// though the display did not change. Guideline names are expected to stay stable across
/// the variants, as with device scaffold sets, so attachments survive the swap.</summary>
public sealed class BreakpointSet
{
    private readonly List<BreakpointRule> rules = [];
    public IReadOnlyList<BreakpointRule> Rules => rules;
    public BreakpointSet Add(string name, double? maxWidth = null, double? maxHeight = null)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Breakpoint name is required", nameof(name));
        if (maxWidth is double w && (!double.IsFinite(w) || w < 0)) throw new ArgumentException("Invalid max width", nameof(maxWidth));
        if (maxHeight is double h && (!double.IsFinite(h) || h < 0)) throw new ArgumentException("Invalid max height", nameof(maxHeight));
        rules.Add(new(name, maxWidth, maxHeight)); return this;
    }
    private static bool Matches(BreakpointRule rule, AvailableSize available) =>
        (rule.MaxWidth is null || available.Width is double w && w <= rule.MaxWidth.Value) &&
        (rule.MaxHeight is null || available.Height is double h && h <= rule.MaxHeight.Value);
    /// <summary>The first matching rule's name, or null when no rule matches (no catch-all).</summary>
    public string? Select(AvailableSize available)
    {
        foreach (var rule in rules) if (Matches(rule, available)) return rule.Name;
        return null;
    }
    /// <summary>The value registered for the selected breakpoint, or <paramref name="fallback"/>.</summary>
    public T? Pick<T>(AvailableSize available, IReadOnlyDictionary<string, T> values, T? fallback = default)
    {
        var name = Select(available);
        return name is not null && values.TryGetValue(name, out var value) ? value : fallback;
    }
    /// <summary>The scaffold registered for the selected breakpoint — the direct way to swap
    /// a subtree's scaffold set by its own width while guideline names stay stable.</summary>
    public Scaffold? ScaffoldFor(AvailableSize available, IReadOnlyDictionary<string, Scaffold> scaffolds, Scaffold? fallback = null)
        => Pick(available, scaffolds, fallback);
}
