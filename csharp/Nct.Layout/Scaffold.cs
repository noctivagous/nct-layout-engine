namespace Nct.Layout;

public sealed record ResolvedGuidelines(Dictionary<string, double> Vertical, Dictionary<string, double> Horizontal);

public sealed class Scaffold
{
    public string Name { get; }
    public int Priority { get; set; }
    public Dictionary<string, Guideline> Vertical { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Guideline> Horizontal { get; } = new(StringComparer.Ordinal);
    public Scaffold(string name) { Name = name; }
    public Scaffold AddVertical(string name, GuidelineSpec spec, bool growable = false, double maxShift = double.PositiveInfinity)
    { Vertical[name] = new(Axis.Vertical, spec, growable, maxShift); return this; }
    public Scaffold AddHorizontal(string name, GuidelineSpec spec, bool growable = false, double maxShift = double.PositiveInfinity)
    { Horizontal[name] = new(Axis.Horizontal, spec, growable, maxShift); return this; }
    public ResolvedGuidelines Resolve(Rect parent) => new(
        Vertical.ToDictionary(p => p.Key, p => p.Value.Resolve(parent.X, parent.Width), StringComparer.Ordinal),
        Horizontal.ToDictionary(p => p.Key, p => p.Value.Resolve(parent.Y, parent.Height), StringComparer.Ordinal));
    public Rect LayoutBox(Rect parent)
    {
        var r = Resolve(parent);
        if (r.Vertical.Count == 0 || r.Horizontal.Count == 0) throw new InvalidOperationException("Both axes require guidelines.");
        var left = r.Vertical.GetValueOrDefault("left", r.Vertical.First().Value);
        var right = r.Vertical.GetValueOrDefault("right", r.Vertical.Last().Value);
        var top = r.Horizontal.GetValueOrDefault("top", r.Horizontal.First().Value);
        var bottom = r.Horizontal.GetValueOrDefault("bottom", r.Horizontal.Last().Value);
        return new(Math.Min(left, right), Math.Min(top, bottom), Math.Abs(right-left), Math.Abs(bottom-top));
    }
    public Scaffold SplitColumns(string prefix, IReadOnlyList<double> weights, double gutterFraction = 0) => Split(prefix, weights, gutterFraction, true);
    public Scaffold SplitRows(string prefix, IReadOnlyList<double> weights, double gutterFraction = 0) => Split(prefix, weights, gutterFraction, false);
    private Scaffold Split(string prefix, IReadOnlyList<double> weights, double gutter, bool vertical)
    {
        var total=weights.Sum(); if(total<=0)return this;
        var available=1-gutter*Math.Max(0,weights.Count-1); double pos=0;
        for(var i=0;i<weights.Count;i++) {var start=new GuidelineSpec(GuidelineUnit.Fraction,pos);pos+=weights[i]/total*available;var end=new GuidelineSpec(GuidelineUnit.Fraction,pos);
            if(vertical){AddVertical($"{prefix}{i}.left",start);AddVertical($"{prefix}{i}.right",end);}else{AddHorizontal($"{prefix}{i}.top",start);AddHorizontal($"{prefix}{i}.bottom",end);}pos+=gutter;}
        return this;
    }
    public Scaffold ApplyFixedGrid(Rect parent,double interval,string prefix="fixed")
    {if(!double.IsFinite(interval)||interval<=0)throw new ArgumentOutOfRangeException(nameof(interval));for(var i=0;i<=Math.Floor(parent.Width/interval);i++)AddVertical($"{prefix}{i}",new(GuidelineUnit.Points,i*interval));return this;}
    public static Scaffold InsetFrame(string name,double inset) => new Scaffold(name).AddVertical("left",new(GuidelineUnit.Points,inset)).AddVertical("right",new(GuidelineUnit.FromMaxPoints,inset)).AddHorizontal("top",new(GuidelineUnit.Points,inset)).AddHorizontal("bottom",new(GuidelineUnit.FromMaxPoints,inset));
    public static Scaffold Columns(string name,int count)
    {if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));var result=new Scaffold(name);for(var i=0;i<=count;i++)result.AddVertical($"c{i}",new(GuidelineUnit.Fraction,(double)i/count));return result.AddHorizontal("top",new(GuidelineUnit.Fraction,0)).AddHorizontal("bottom",new(GuidelineUnit.Fraction,1));}
}

public static class ScaffoldSet
{
    public static Scaffold Merge(IEnumerable<Scaffold> scaffolds)
    {
        var result=new Scaffold("Merged");var vp=new Dictionary<string,int>(StringComparer.Ordinal);var hp=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var scaffold in scaffolds){foreach(var line in scaffold.Vertical)if(!vp.TryGetValue(line.Key,out var p)||scaffold.Priority>p){vp[line.Key]=scaffold.Priority;result.Vertical[line.Key]=line.Value;}
            foreach(var line in scaffold.Horizontal)if(!hp.TryGetValue(line.Key,out var p)||scaffold.Priority>p){hp[line.Key]=scaffold.Priority;result.Horizontal[line.Key]=line.Value;}}
        return result;
    }
}
