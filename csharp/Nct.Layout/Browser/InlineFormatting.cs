using Nct.Layout;
namespace Nct.Layout.Browser;

/// <summary>One already-shaped fragment; each fragment boundary is a legal line break.
/// TrailingHang mirrors LineItem's: advance that may hang past a line end.</summary>
public sealed record InlineFragment(string Id,Size Size,double? Baseline=null,double TrailingHang=0,bool BreakAfter=false,LineAlign Align=LineAlign.Baseline,bool NoBreakBefore=false,ClearSide ClearAfter=ClearSide.None);
public sealed record InlineLine(int Index,Rect Bounds,double Baseline,IReadOnlyList<string> Fragments);
public sealed record InlineLayout(IReadOnlyDictionary<string,Rect> Fragments,IReadOnlyList<InlineLine> Lines,Scaffold Guidelines,double ContentHeight);
public static class InlineFormatting
{
    /// <summary>Build measured lines around previously placed rectangular floats.</summary>
    public static InlineLayout LayoutAroundFloats(Rect bounds,IReadOnlyList<InlineFragment> fragments,FloatFormatting floats,double gap=0,double lineGap=0,double firstLineIndent=0,Func<int,bool,double>? lineIndent=null,bool indentFromRight=false,double minBandHeight=0)
    {
        ArgumentNullException.ThrowIfNull(floats);
        var result=LineBuilder.Layout(bounds,fragments.Select(f=>new LineItem(f.Id,f.Size,f.Baseline,f.TrailingHang,f.BreakAfter,f.Align,f.NoBreakBefore,f.ClearAfter switch{ClearSide.Left=>LineClearSide.Left,ClearSide.Right=>LineClearSide.Right,ClearSide.Both=>LineClearSide.Both,_=>LineClearSide.None})).ToArray(),(top,height,required)=>
        {
            if(required==0){var interval=floats.LineIntervalAt(top,height);return new LineSpace(top,interval.Left,interval.Right);}
            var band=floats.FindLineBandForLine(top,height,required,bounds);return new LineSpace(band.Top,band.Interval.Left,band.Interval.Right);
        },gap,lineGap,firstLineIndent,lineIndent,indentFromRight,(top,side)=>floats.Clearance(top,side switch{LineClearSide.Left=>ClearSide.Left,LineClearSide.Right=>ClearSide.Right,_=>ClearSide.Both}),minBandHeight);
        return new(result.Boxes,result.Lines.Select(l=>new InlineLine(l.Index,l.Bounds,l.Baseline,l.Items)).ToArray(),result.Guidelines,result.ContentHeight);
    }
    public static InlineLayout Layout(Rect bounds,IReadOnlyList<InlineFragment> fragments,double gap=0,double lineGap=0,double firstLineIndent=0,Func<int,bool,double>? lineIndent=null,bool indentFromRight=false)
    {
        if(!double.IsFinite(bounds.X)||!double.IsFinite(bounds.Y)||!double.IsFinite(bounds.Width)||!double.IsFinite(bounds.Height)||bounds.Width<0||bounds.Height<0||!double.IsFinite(gap)||gap<0||!double.IsFinite(lineGap)||lineGap<0)throw new ArgumentException("Invalid inline bounds or spacing.");
        var ids=new HashSet<string>(StringComparer.Ordinal);foreach(var f in fragments){if(string.IsNullOrWhiteSpace(f.Id)||!ids.Add(f.Id))throw new ArgumentException("Fragment IDs must be nonempty and unique.");if(!double.IsFinite(f.Size.Width)||!double.IsFinite(f.Size.Height)||f.Size.Width<0||f.Size.Height<0||!double.IsFinite(f.TrailingHang)||f.TrailingHang<0||f.TrailingHang>f.Size.Width||f.Baseline is double b&&(!double.IsFinite(b)||b<0||b>f.Size.Height))throw new ArgumentException($"Invalid fragment: {f.Id}");}
        var flow=new TextLineScaffold("InlineFormatting",gap,lineGap);var boxes=flow.LayoutFragments(bounds,fragments.Select(f=>new TextFragment(f.Size,f.Baseline,f.BreakAfter,f.Align,f.NoBreakBefore)).ToArray(),firstLineIndent,lineIndent,indentFromRight);var resolved=flow.Scaffold.Resolve(bounds);var output=new Dictionary<string,Rect>(StringComparer.Ordinal);var registry=new ElementRegistry();
        for(var i=0;i<fragments.Count;i++){var rect=boxes[i].Layout(bounds);output.Add(fragments[i].Id,rect);registry.RegisterBox(fragments[i].Id,rect,baselineOffset:fragments[i].Baseline);}
        registry.EmitInto(flow.Scaffold,new Point(bounds.X,bounds.Y));var lines=new List<InlineLine>();
        // Line membership is re-derived here with the scaffold's fit rule, including its 0.01px tie tolerance (see FlowScaffold.LayoutChildren).
        var groups=new List<List<string>>();double width=0,trailingRun=0;bool breakBefore=false;
        int curGroup=0;bool curAfterBreak=false;
        foreach(var fragment in fragments){bool pureHang=fragment.Size.Width>0&&fragment.TrailingHang>=fragment.Size.Width;double discount=fragment.TrailingHang+(pureHang?trailingRun:0);double groupWidth=bounds.Width-(lineIndent?.Invoke(curGroup,curAfterBreak)??(curGroup==0?firstLineIndent:0));if(groups.Count==0){groups.Add([]);curGroup=0;curAfterBreak=false;}else if(groups[^1].Count>0&&(breakBefore||!fragment.NoBreakBefore&&width+gap+fragment.Size.Width-discount>groupWidth+0.01)){groups.Add([]);width=0;trailingRun=0;curGroup=groups.Count-1;curAfterBreak=breakBefore;}if(groups[^1].Count>0)width+=gap;width+=fragment.Size.Width;groups[^1].Add(fragment.Id);trailingRun=fragment.TrailingHang+(pureHang?trailingRun:0);breakBefore=fragment.BreakAfter;}
        for(var i=0;i<groups.Count;i++){var top=resolved.Horizontal[$"line{i}.top"];var bottom=resolved.Horizontal[$"line{i}.bottom"];var left=resolved.Vertical[$"line{i}.left"];var right=resolved.Vertical[$"line{i}.right"];lines.Add(new(i,new Rect(left,top,right-left,bottom-top),resolved.Horizontal[$"line{i}.baseline"],groups[i].ToArray()));}
        return new(output,lines,flow.Scaffold,flow.ContentHeight);
    }
}
