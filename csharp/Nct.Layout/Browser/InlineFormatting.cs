using Nct.Layout;
namespace Nct.Layout.Browser;

/// <summary>One already-shaped fragment; each fragment boundary is a legal line break.</summary>
public sealed record InlineFragment(string Id,Size Size,double? Baseline=null);
public sealed record InlineLine(int Index,Rect Bounds,double Baseline,IReadOnlyList<string> Fragments);
public sealed record InlineLayout(IReadOnlyDictionary<string,Rect> Fragments,IReadOnlyList<InlineLine> Lines,Scaffold Guidelines,double ContentHeight);
public static class InlineFormatting
{
    /// <summary>Build measured lines around previously placed rectangular floats.</summary>
    public static InlineLayout LayoutAroundFloats(Rect bounds,IReadOnlyList<InlineFragment> fragments,FloatFormatting floats,double gap=0,double lineGap=0)
    {
        ArgumentNullException.ThrowIfNull(floats);
        // Reuse the normal path's input validation, including baseline checks.
        _ = Layout(bounds,fragments,gap,lineGap);
        var output=new Dictionary<string,Rect>(StringComparer.Ordinal);var lines=new List<InlineLine>();var scaffold=new Scaffold("InlineFormatting");var registry=new ElementRegistry();
        double top=bounds.Y;int index=0;
        while(index<fragments.Count)
        {
            var first=fragments[index];var band=floats.FindLineBand(top,first.Size.Height,first.Size.Width);top=band.Top;
            var left=Math.Max(bounds.X,band.Interval.Left);var right=Math.Min(bounds.X+bounds.Width,band.Interval.Right);
            var members=new List<InlineFragment>();double width=0,ascent=0,descent=0;
            while(index<fragments.Count)
            {
                var f=fragments[index];var baseline=f.Baseline??f.Size.Height/2;
                var nextAscent=Math.Max(ascent,baseline);var nextDescent=Math.Max(descent,f.Size.Height-baseline);
                var available=floats.AvailableAt(top,nextAscent+nextDescent);
                var candidateLeft=Math.Max(bounds.X,available.Left);var candidateRight=Math.Min(bounds.X+bounds.Width,available.Right);
                var nextWidth=width+(members.Count>0?gap:0)+f.Size.Width;
                if(members.Count>0&&nextWidth>Math.Max(0,candidateRight-candidateLeft))break;
                left=candidateLeft;right=candidateRight;width=nextWidth;ascent=nextAscent;descent=nextDescent;members.Add(f);index++;
            }
            var x=left;var lineIndex=lines.Count;var lineBaseline=top+ascent;
            foreach(var f in members){var rect=new Rect(x,lineBaseline-(f.Baseline??f.Size.Height/2),f.Size.Width,f.Size.Height);output.Add(f.Id,rect);registry.RegisterBox(f.Id,rect,baselineOffset:f.Baseline);x+=f.Size.Width+gap;}
            var lineBounds=new Rect(left,top,width,ascent+descent);lines.Add(new(lineIndex,lineBounds,lineBaseline,members.Select(f=>f.Id).ToArray()));
            scaffold.AddVertical($"line{lineIndex}.left",new(GuidelineUnit.Points,left-bounds.X)).AddVertical($"line{lineIndex}.right",new(GuidelineUnit.Points,left+width-bounds.X)).AddHorizontal($"line{lineIndex}.top",new(GuidelineUnit.Points,top-bounds.Y)).AddHorizontal($"line{lineIndex}.bottom",new(GuidelineUnit.Points,top+ascent+descent-bounds.Y)).AddHorizontal($"line{lineIndex}.baseline",new(GuidelineUnit.Points,lineBaseline-bounds.Y));
            top+=ascent+descent+lineGap;
        }
        registry.EmitInto(scaffold,new Point(bounds.X,bounds.Y));
        return new(output,lines,scaffold,lines.Count==0?0:top-bounds.Y-lineGap);
    }
    public static InlineLayout Layout(Rect bounds,IReadOnlyList<InlineFragment> fragments,double gap=0,double lineGap=0)
    {
        if(!double.IsFinite(bounds.X)||!double.IsFinite(bounds.Y)||!double.IsFinite(bounds.Width)||!double.IsFinite(bounds.Height)||bounds.Width<0||bounds.Height<0||!double.IsFinite(gap)||gap<0||!double.IsFinite(lineGap)||lineGap<0)throw new ArgumentException("Invalid inline bounds or spacing.");
        var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var f in fragments){if(string.IsNullOrWhiteSpace(f.Id)||!ids.Add(f.Id))throw new ArgumentException("Fragment IDs must be nonempty and unique.");if(!double.IsFinite(f.Size.Width)||!double.IsFinite(f.Size.Height)||f.Size.Width<0||f.Size.Height<0||f.Baseline is double b&&(!double.IsFinite(b)||b<0||b>f.Size.Height))throw new ArgumentException($"Invalid fragment: {f.Id}");}
        var flow=new TextLineScaffold("InlineFormatting",gap,lineGap);var boxes=flow.LayoutFragments(bounds,fragments.Select(f=>new TextFragment(f.Size,f.Baseline)).ToArray());var resolved=flow.Scaffold.Resolve(bounds);var output=new Dictionary<string,Rect>(StringComparer.Ordinal);var registry=new ElementRegistry();
        for(var i=0;i<fragments.Count;i++){var rect=boxes[i].Layout(bounds);output.Add(fragments[i].Id,rect);registry.RegisterBox(fragments[i].Id,rect,baselineOffset:fragments[i].Baseline);}
        registry.EmitInto(flow.Scaffold,new Point(bounds.X,bounds.Y));var lines=new List<InlineLine>();
        var groups=new List<List<string>>();double width=0;
        foreach(var fragment in fragments){if(groups.Count==0||groups[^1].Count>0&&width+gap+fragment.Size.Width>bounds.Width){groups.Add([]);width=0;}if(groups[^1].Count>0)width+=gap;width+=fragment.Size.Width;groups[^1].Add(fragment.Id);}
        for(var i=0;i<groups.Count;i++){var top=resolved.Horizontal[$"line{i}.top"];var bottom=resolved.Horizontal[$"line{i}.bottom"];var left=resolved.Vertical[$"line{i}.left"];var right=resolved.Vertical[$"line{i}.right"];lines.Add(new(i,new Rect(left,top,right-left,bottom-top),resolved.Horizontal[$"line{i}.baseline"],groups[i].ToArray()));}
        return new(output,lines,flow.Scaffold,flow.ContentHeight);
    }
}
