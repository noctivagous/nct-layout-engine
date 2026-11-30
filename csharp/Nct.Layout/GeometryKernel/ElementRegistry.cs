namespace Nct.Layout;
public sealed class ElementRegistry
{
    private readonly Dictionary<string,(Rect Rect,double Fraction,double? Baseline)> boxes=new(StringComparer.Ordinal);
    public ElementRegistry RegisterBox(string id,Rect rect,double baselineFraction=0.5,double? baselineOffset=null){boxes[id]=(rect,baselineFraction,baselineOffset);return this;}
    public ElementRegistry Clear(){boxes.Clear();return this;}
    public bool HasBox(string id)=>boxes.ContainsKey(id);
    public Scaffold EmitInto(Scaffold scaffold,Point origin=default)
    {foreach(var (id,entry) in boxes){var r=entry.Rect;scaffold.AddVertical(id+".left",new(GuidelineUnit.Points,r.X-origin.X)).AddVertical(id+".right",new(GuidelineUnit.Points,r.X+r.Width-origin.X)).AddVertical(id+".centerX",new(GuidelineUnit.Points,r.X+r.Width/2-origin.X));scaffold.AddHorizontal(id+".top",new(GuidelineUnit.Points,r.Y-origin.Y)).AddHorizontal(id+".bottom",new(GuidelineUnit.Points,r.Y+r.Height-origin.Y)).AddHorizontal(id+".centerY",new(GuidelineUnit.Points,r.Y+r.Height/2-origin.Y)).AddHorizontal(id+".baseline",new(GuidelineUnit.Points,r.Y+(entry.Baseline??r.Height*entry.Fraction)-origin.Y));}return scaffold;}
    public Scaffold ToScaffold(string name="Elements")=>EmitInto(new(name));
}
public static class BaselineGrid
{
    public static Scaffold Make(Rect parent,double interval,double origin=0,string prefix="baseline")
    {if(!double.IsFinite(interval)||interval<=0||!double.IsFinite(origin))throw new ArgumentException("Invalid baseline grid interval or origin");var result=new Scaffold("BaselineGrid");for(var i=(int)Math.Ceiling(-origin/interval);i<=Math.Floor((parent.Height-origin)/interval);i++)result.AddHorizontal(prefix+i,new(GuidelineUnit.Points,origin+i*interval));return result;}
    public static double Snap(double position,double parentMin,double interval,double origin=0)
    {if(!double.IsFinite(position)||!double.IsFinite(parentMin)||!double.IsFinite(interval)||interval<=0||!double.IsFinite(origin))throw new ArgumentException("Invalid baseline snap input");return parentMin+origin+Math.Floor((position-parentMin-origin)/interval+0.5)*interval;}
}
