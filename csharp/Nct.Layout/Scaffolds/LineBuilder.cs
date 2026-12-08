namespace Nct.Layout;

/// <summary>A measured indivisible item. Every item boundary is a permitted break.
/// TrailingHang is the portion of the item's advance (typically a trailing
/// space) that may hang past the line's end: it does not count when deciding
/// whether the item fits as the line's last item, but counts in full when
/// another item follows it on the same line.</summary>
/// <summary>How an item aligns within its line box: on the shared baseline
/// (the default), or against the line box's top/bottom edge (CSS
/// vertical-align: top/bottom). Top/bottom items contribute their full
/// height to the line height but do not enter the baseline ascent/descent
/// maxima — the line height is the larger of the baseline stack and the
/// tallest edge-aligned item.</summary>
public enum LineAlign { Baseline, Top, Bottom }

public sealed record LineItem(string Id, Size Size, double? Baseline = null, double TrailingHang = 0, bool BreakAfter = false, LineAlign Align = LineAlign.Baseline, bool NoBreakBefore = false);
public readonly record struct LineSpace(double Top, double Left, double Right);
public sealed record BuiltLine(int Index, Rect Bounds, double Baseline, IReadOnlyList<string> Items);
public sealed record LineBuildResult(IReadOnlyDictionary<string, Rect> Boxes, IReadOnlyList<BuiltLine> Lines, Scaffold Guidelines, double ContentHeight);

/// <summary>Builds measured lines; the caller supplies space and breakable fragments.</summary>
public static class LineBuilder
{
    // The query returns the first band at or below top fitting requiredWidth, or the
    // last available band for an oversized item. A zero requiredWidth asks for the
    // available interval at precisely top. Coordinates are in the bounds space.
    public static LineBuildResult Layout(Rect bounds, IReadOnlyList<LineItem> items, Func<double,double,double,LineSpace> space, double gap=0, double lineGap=0, double firstLineIndent=0)
    {
        ArgumentNullException.ThrowIfNull(items); ArgumentNullException.ThrowIfNull(space);
        if (!double.IsFinite(bounds.X)||!double.IsFinite(bounds.Y)||!double.IsFinite(bounds.Width)||!double.IsFinite(bounds.Height)||bounds.Width<0||bounds.Height<0||!double.IsFinite(gap)||gap<0||!double.IsFinite(lineGap)||lineGap<0) throw new ArgumentException($"Invalid line bounds or spacing. bounds=({bounds.X},{bounds.Y},{bounds.Width}x{bounds.Height}) gap={gap} lineGap={lineGap} items={items.Count}");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var f in items) if(f is null||string.IsNullOrWhiteSpace(f.Id)||!ids.Add(f.Id)||!double.IsFinite(f.Size.Width)||!double.IsFinite(f.Size.Height)||f.Size.Width<0||f.Size.Height<0||!double.IsFinite(f.TrailingHang)||f.TrailingHang<0||f.TrailingHang>f.Size.Width||f.Baseline is double b&&(!double.IsFinite(b)||b<0||b>f.Size.Height)) throw new ArgumentException($"Invalid or duplicate line item: id={f?.Id}, size={f?.Size}, baseline={f?.Baseline}, trailingHang={f?.TrailingHang}.");
        LineSpace Query(double top,double height,double required)
        {
            var result=space(top,height,required);
            // Left/Right may be infinite: a space provider can report an
            // interval narrowed only by obstacles, unbounded on a side
            // where nothing intrudes (the caller clamps it to the line
            // bounds before use). NaN is never valid.
            if(!double.IsFinite(result.Top)||double.IsNaN(result.Left)||double.IsNaN(result.Right)||result.Top<top||(required==0&&result.Top!=top)) throw new InvalidOperationException("Invalid available-space result.");
            return result;
        }
        var output=new Dictionary<string,Rect>(StringComparer.Ordinal);var lines=new List<BuiltLine>();var scaffold=new Scaffold("LineBuilder");var registry=new ElementRegistry();double top=bounds.Y;int index=0;
        while(index<items.Count)
        {
            var first=items[index];var band=Query(top,first.Size.Height,first.Size.Width-first.TrailingHang);top=band.Top;
            var members=new List<LineItem>();double width=0,ascent=0,descent=0,edgeHeight=0,left=0,trailingRun=0;
            while(index<items.Count)
            {
                var f=items[index];var baseline=f.Baseline??f.Size.Height/2;
                // Edge-aligned items (vertical-align: top/bottom) do not
                // enter the baseline stack; they raise the line height
                // to at least their own height.
                bool edge=f.Align!=LineAlign.Baseline;
                var nextAscent=edge?ascent:Math.Max(ascent,baseline);var nextDescent=edge?descent:Math.Max(descent,f.Size.Height-baseline);var nextEdge=edge?Math.Max(edgeHeight,f.Size.Height):edgeHeight;
                var available=Query(top,Math.Max(nextAscent+nextDescent,nextEdge),0);var candidateLeft=Math.Max(bounds.X,available.Left);var candidateRight=Math.Min(bounds.X+bounds.Width,available.Right);if(lines.Count==0)candidateLeft+=firstLineIndent;
                var nextWidth=width+(members.Count>0?gap:0)+f.Size.Width;
                // The discount is the hang at the candidate's trailing
                // edge: the candidate's own hang, extended by the run of
                // hang already trailing the line when the candidate is
                // itself pure hang (a preserved space). A run of hanging
                // spaces therefore hangs as a whole, however long it is;
                // hang that ends up interior (a word follows) counts in
                // full, as before.
                bool pureHang=f.Size.Width>0&&f.TrailingHang>=f.Size.Width;
                double discount=f.TrailingHang+(pureHang?trailingRun:0);
                if(members.Count>0&&!f.NoBreakBefore&&nextWidth-discount>Math.Max(0,candidateRight-candidateLeft)+0.01)break;
                left=candidateLeft;width=nextWidth;ascent=nextAscent;descent=nextDescent;edgeHeight=nextEdge;members.Add(f);index++;
                trailingRun=f.TrailingHang+(pureHang?trailingRun:0);
                if(f.BreakAfter)break;
            }
            var x=left;var lineIndex=lines.Count;var lineBaseline=top+ascent;double lineHeight=Math.Max(ascent+descent,edgeHeight);
            foreach(var f in members){double itemY=f.Align switch{LineAlign.Top=>top,LineAlign.Bottom=>top+lineHeight-f.Size.Height,_=>lineBaseline-(f.Baseline??f.Size.Height/2)};var rect=new Rect(x,itemY,f.Size.Width,f.Size.Height);output.Add(f.Id,rect);registry.RegisterBox(f.Id,rect,baselineOffset:f.Baseline);x+=f.Size.Width+gap;}
            lines.Add(new(lineIndex,new Rect(left,top,width,lineHeight),lineBaseline,members.Select(f=>f.Id).ToArray()));
            scaffold.AddVertical($"line{lineIndex}.left",new(GuidelineUnit.Points,left-bounds.X)).AddVertical($"line{lineIndex}.right",new(GuidelineUnit.Points,left+width-bounds.X)).AddHorizontal($"line{lineIndex}.top",new(GuidelineUnit.Points,top-bounds.Y)).AddHorizontal($"line{lineIndex}.bottom",new(GuidelineUnit.Points,top+lineHeight-bounds.Y)).AddHorizontal($"line{lineIndex}.baseline",new(GuidelineUnit.Points,lineBaseline-bounds.Y));
            top+=lineHeight+lineGap;
        }
        registry.EmitInto(scaffold,new Point(bounds.X,bounds.Y));return new(output,lines,scaffold,lines.Count==0?0:top-bounds.Y-lineGap);
    }
}
