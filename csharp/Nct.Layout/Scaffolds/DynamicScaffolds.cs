using System.Text.RegularExpressions;
namespace Nct.Layout;

public readonly record struct Size(double Width,double Height);
public sealed record GuidelineBox(Scaffold Scaffold,string Left,string Right,string Top,string Bottom,double Padding=0)
{
    public Rect Layout(Rect parent){var lines=Scaffold.Resolve(parent);var x1=lines.Vertical[Left];var x2=lines.Vertical[Right];var y1=lines.Horizontal[Top];var y2=lines.Horizontal[Bottom];return new(Math.Min(x1,x2)+Padding,Math.Min(y1,y2)+Padding,Math.Max(0,Math.Abs(x2-x1)-2*Padding),Math.Max(0,Math.Abs(y2-y1)-2*Padding));}
}

public abstract class DynamicScaffold
{
    protected DynamicScaffold(string name){Scaffold=new(name);}
    public Scaffold Scaffold { get; }
    public double ContentHeight { get; protected set; }
    protected void ClearGenerated(){foreach(var key in Scaffold.Vertical.Keys.Where(k=>Regex.IsMatch(k,@"^(item|col|row)\d+\.")).ToArray())Scaffold.Vertical.Remove(key);foreach(var key in Scaffold.Horizontal.Keys.Where(k=>Regex.IsMatch(k,@"^(item|row)\d+\.")).ToArray())Scaffold.Horizontal.Remove(key);ContentHeight=0;}
    protected void V(string name,double value)=>Scaffold.AddVertical(name,new(GuidelineUnit.Points,value));
    protected void H(string name,double value)=>Scaffold.AddHorizontal(name,new(GuidelineUnit.Points,value));
    protected GuidelineBox Item(int index,double x,double y,double width,double height){var id=$"item{index}";V(id+".left",x);V(id+".right",x+width);H(id+".top",y);H(id+".bottom",y+height);return new(Scaffold,id+".left",id+".right",id+".top",id+".bottom");}
}

public class FlowScaffold(string name,double gutter=0,double rowGap=0,string align="left") : DynamicScaffold(name)
{
    public double Gutter { get; set; }=gutter;
    public double RowGap { get; set; }=rowGap;
    public string Align { get; set; }=align;
    public IReadOnlyList<GuidelineBox> LayoutChildren(Rect parent,IReadOnlyList<Size> sizes,IReadOnlyList<double?>? baselines=null,string crossAlign="top",IReadOnlyList<bool>? breakAfter=null,IReadOnlyList<LineAlign>? aligns=null,IReadOnlyList<bool>? noBreakBefore=null,double firstRowIndent=0,Func<int,bool,double>? rowIndent=null,bool indentFromRight=false)
    {
        ClearGenerated();if(crossAlign is not ("top" or "baseline"))throw new ArgumentException("crossAlign must be top or baseline");
        for(int i=0;i<Math.Min(baselines?.Count??0,sizes.Count);i++)if(baselines![i] is double b&&!double.IsFinite(b))throw new ArgumentException("Invalid baseline");
        // The fit test below carries a 0.01px tolerance: a row whose
        // width ties the parent's to within rounding still fits. Sizes
        // are measured twice on independent paths (intrinsic sizing,
        // then line layout) and a shrink-to-fit parent's width derives
        // from the first measurement -- without the tolerance, a
        // last-ulp difference between the two (an extras round-trip
        // through border-box arithmetic is enough) wraps an exactly
        // fitting row. Browsers quantize layout to 1/64px, which
        // absorbs the same class of difference.
        var rows=new List<List<int>>();var row=new List<int>();double width=0;var rowFlags=new List<bool>();bool curRowAfterBreak=false;
        double RowIndent(int r,bool ab)=>rowIndent?.Invoke(r,ab)??(r==0?firstRowIndent:0);
        for(var i=0;i<sizes.Count;i++){bool glued=noBreakBefore is not null&&i<noBreakBefore.Count&&noBreakBefore[i];bool forced=breakAfter is not null&&i>0&&breakAfter[i-1];if(row.Count>0&&(forced||!glued&&width+Gutter+sizes[i].Width>parent.Width-RowIndent(rows.Count,curRowAfterBreak)+0.01)){rows.Add(row);rowFlags.Add(curRowAfterBreak);row=[];width=0;curRowAfterBreak=forced;}width+=(row.Count>0?Gutter:0)+sizes[i].Width;row.Add(i);}if(row.Count>0){rows.Add(row);rowFlags.Add(curRowAfterBreak);}
        var boxes=new List<GuidelineBox>();double y=0;
        for(var ri=0;ri<rows.Count;ri++){var members=rows[ri];double rowWidth=members.Sum(i=>sizes[i].Width)+Gutter*(members.Count-1),ascent=double.NegativeInfinity,descent=double.NegativeInfinity,height=0;
            foreach(var i in members){bool edge=aligns is not null&&i<aligns.Count&&aligns[i]!=LineAlign.Baseline;if(edge){height=Math.Max(height,sizes[i].Height);continue;}var baseline=baselines!=null&&i<baselines.Count?baselines[i]??sizes[i].Height/2:sizes[i].Height/2;ascent=Math.Max(ascent,baseline);descent=Math.Max(descent,sizes[i].Height-baseline);if(crossAlign!="baseline")height=Math.Max(height,sizes[i].Height);}if(ascent==double.NegativeInfinity){ascent=0;descent=0;}if(crossAlign=="baseline")height=Math.Max(ascent+descent,height);
            double ind=RowIndent(ri,rowFlags[ri]);double leftInd=indentFromRight?0:ind,rightInd=indentFromRight?ind:0;double segW=parent.Width-leftInd-rightInd;
            double x=Align=="center"?leftInd+(segW-rowWidth)/2:Align=="right"?parent.Width-rightInd-rowWidth:leftInd;V($"row{ri}.left",x);V($"row{ri}.right",x+rowWidth);H($"row{ri}.top",y);H($"row{ri}.bottom",y+height);if(crossAlign=="baseline")H($"row{ri}.baseline",y+ascent);
            foreach(var i in members){var baseline=baselines!=null&&i<baselines.Count?baselines[i]??sizes[i].Height/2:sizes[i].Height/2;double itemY=crossAlign!="baseline"?y:aligns is not null&&i<aligns.Count&&aligns[i]==LineAlign.Top?y:aligns is not null&&i<aligns.Count&&aligns[i]==LineAlign.Bottom?y+height-sizes[i].Height:y+ascent-baseline;boxes.Add(Item(boxes.Count,x,itemY,sizes[i].Width,sizes[i].Height));x+=sizes[i].Width+Gutter;}y+=height+RowGap;}
        ContentHeight=rows.Count>0?y-RowGap:0;return boxes;
    }
}

public readonly record struct TextFragment(Size Size,double? Baseline=null,bool BreakAfter=false,LineAlign Align=LineAlign.Baseline,bool NoBreakBefore=false);
public sealed class TextLineScaffold(string name,double gap=0,double lineGap=0) : FlowScaffold(name,gap,lineGap)
{
    public IReadOnlyList<GuidelineBox> LayoutFragments(Rect parent,IReadOnlyList<TextFragment> fragments,double firstRowIndent=0,Func<int,bool,double>? rowIndent=null,bool indentFromRight=false)
    {
        foreach(var key in Scaffold.Vertical.Keys.Where(k=>Regex.IsMatch(k,@"^line\d+\.")).ToArray())Scaffold.Vertical.Remove(key);
        foreach(var key in Scaffold.Horizontal.Keys.Where(k=>Regex.IsMatch(k,@"^line\d+\.")).ToArray())Scaffold.Horizontal.Remove(key);
        var boxes=LayoutChildren(parent,fragments.Select(f=>f.Size).ToArray(),fragments.Select(f=>f.Baseline).ToArray(),"baseline",fragments.Select(f=>f.BreakAfter).ToArray(),fragments.Select(f=>f.Align).ToArray(),fragments.Select(f=>f.NoBreakBefore).ToArray(),firstRowIndent,rowIndent,indentFromRight);
        foreach(var pair in Scaffold.Vertical.ToArray())if(Regex.IsMatch(pair.Key,@"^row\d+\.(left|right)$"))Scaffold.Vertical["line"+pair.Key[3..]]=pair.Value;
        foreach(var pair in Scaffold.Horizontal.ToArray())if(Regex.IsMatch(pair.Key,@"^row\d+\.(top|bottom|baseline)$"))Scaffold.Horizontal["line"+pair.Key[3..]]=pair.Value;
        return boxes;
    }
}

public sealed class MasonryScaffold(string name,int columns=3,double gutter=8,double rowGap=8) : DynamicScaffold(name)
{
    public int Columns {get;set;}=Math.Max(1,columns);public double Gutter {get;set;}=gutter;public double RowGap {get;set;}=rowGap;
    public IReadOnlyList<GuidelineBox> LayoutChildren(Rect parent,IReadOnlyList<Size> sizes){ClearGenerated();var boxes=new List<GuidelineBox>();if(sizes.Count==0||Columns<=0)return boxes;var width=Math.Max(0,(parent.Width-Gutter*(Columns-1))/Columns);for(var i=0;i<Columns;i++){V($"col{i}.left",i*(width+Gutter));V($"col{i}.right",i*(width+Gutter)+width);}var next=new double[Columns];foreach(var size in sizes){var best=0;for(var i=1;i<Columns;i++)if(next[i]<next[best])best=i;var h=size.Height*(size.Width>0?width/size.Width:1);boxes.Add(Item(boxes.Count,best*(width+Gutter),next[best],width,h));next[best]+=h+RowGap;}ContentHeight=Math.Max(0,next.Max()-RowGap);return boxes;}
}

public sealed class StaggeredScaffold(string name,int columns=4,double gutter=8,double rowGap=8) : DynamicScaffold(name)
{
    public int Columns {get;set;}=Math.Max(1,columns);public double Gutter {get;set;}=gutter;public double RowGap {get;set;}=rowGap;
    public IReadOnlyList<GuidelineBox> LayoutChildren(Rect parent,IReadOnlyList<Size> sizes,IReadOnlyList<int>? spans=null)
    {
        ClearGenerated();var boxes=new List<GuidelineBox>();if(sizes.Count==0)return boxes;
        if(Columns<=0)throw new InvalidOperationException("Columns must be positive.");
        var columnWidth=Math.Max(0,(parent.Width-Gutter*(Columns-1))/Columns);double y=0,rowHeight=0;var column=0;
        for(var i=0;i<sizes.Count;i++){var span=Math.Clamp(spans!=null&&i<spans.Count?spans[i]:1,1,Columns);
            if(column+span>Columns){y+=rowHeight+RowGap;column=0;rowHeight=0;}
            var width=columnWidth*span+Gutter*(span-1);boxes.Add(Item(i,column*(columnWidth+Gutter),y,width,sizes[i].Height));rowHeight=Math.Max(rowHeight,sizes[i].Height);column+=span;
            if(column>=Columns){y+=rowHeight+RowGap;column=0;rowHeight=0;}}
        ContentHeight=y+rowHeight-(column==0?RowGap:0);return boxes;
    }
}
