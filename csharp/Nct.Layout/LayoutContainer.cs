namespace Nct.Layout;

public enum BoxEdge { Left, Right, CenterX, Top, Bottom, CenterY }
public sealed record Attachment(BoxEdge Edge, string? Guideline = null, string? Target = null, BoxEdge? TargetEdge = null, double Offset = 0, int Priority = 0, bool Hard = false, double? SourceFraction = null);
public sealed record AxisSize(double Min = 0, double Max = double.PositiveInfinity, double? Preferred = null);
public sealed record SizeRules(AxisSize? X = null, AxisSize? Y = null);
public sealed record ContainerItem(string Id, Rect Rect, IReadOnlyList<Attachment> Attachments, SizeRules Sizing);
public sealed record ContainerResult(bool Ok, string? Error, IReadOnlyDictionary<string,Rect>? Boxes, IReadOnlyList<string> Order, Rect? ContentBounds, string Overflow, Rect? ClipRect, IReadOnlyList<string> Warnings, IReadOnlyList<string>? Cycle = null, IReadOnlyList<string>? Blocked = null);

public sealed class LayoutContainer
{
    public Rect Bounds { get; set; }
    public string Overflow { get; set; }
    public List<ContainerItem> Items { get; } = [];
    public ResolvedGuidelines Guidelines { get; set; } = new(new(StringComparer.Ordinal),new(StringComparer.Ordinal));
    public LayoutContainer(Rect bounds,string overflow="clip") {Bounds=bounds;Overflow=overflow;}
    public LayoutContainer Add(string id,Rect rect,IEnumerable<Attachment>? attachments=null,SizeRules? sizing=null)
    {Items.Add(new(id,rect,attachments?.ToArray()??[],sizing??new()));return this;}
    private static bool Horizontal(BoxEdge e)=>e is BoxEdge.Left or BoxEdge.Right or BoxEdge.CenterX;
    private static double Factor(BoxEdge e)=>e is BoxEdge.Left or BoxEdge.Top?0:e is BoxEdge.Right or BoxEdge.Bottom?1:0.5;
    private static double Edge(Rect r,BoxEdge e)=>e switch {BoxEdge.Left=>r.X,BoxEdge.Right=>r.X+r.Width,BoxEdge.CenterX=>r.X+r.Width/2,BoxEdge.Top=>r.Y,BoxEdge.Bottom=>r.Y+r.Height,BoxEdge.CenterY=>r.Y+r.Height/2,_=>throw new ArgumentOutOfRangeException(nameof(e))};
    public ContainerResult Layout()
    {
        var warnings=new List<string>();var policy=Overflow;
        if(policy is not ("clip" or "overlap" or "scroll")){warnings.Add($"Unsupported overflow policy '{policy}'; using clip");policy="clip";}
        ContainerResult Fail(string error,IReadOnlyList<string>? cycle=null,IReadOnlyList<string>? blocked=null)=>new(false,error,null,[],null,policy,null,warnings,cycle,blocked);
        var byId=new Dictionary<string,ContainerItem>(StringComparer.Ordinal);
        foreach(var item in Items)if(string.IsNullOrEmpty(item.Id)||!byId.TryAdd(item.Id,item))return Fail($"Duplicate or empty element id: {item.Id}");
        var deps=new Dictionary<string,List<string>>(StringComparer.Ordinal);var valid=new Dictionary<string,List<Attachment>>(StringComparer.Ordinal);
        foreach(var item in Items){var ds=new List<string>();var active=new List<Attachment>();foreach(var a in item.Attachments){var horizontal=Horizontal(a.Edge);var lines=horizontal?Guidelines.Vertical:Guidelines.Horizontal;
            if(a.SourceFraction.HasValue&&!double.IsFinite(a.SourceFraction.Value)){warnings.Add($"{item.Id}: invalid source fraction");continue;}
            if(!string.IsNullOrEmpty(a.Guideline)){if(!lines.ContainsKey(a.Guideline)){warnings.Add($"{item.Id}: missing guideline {a.Guideline}");continue;}}
            else {if(a.Target is null||!byId.ContainsKey(a.Target)){warnings.Add($"{item.Id}: missing reference {a.Target}");continue;}if(a.TargetEdge is null||Horizontal(a.TargetEdge.Value)!=horizontal){warnings.Add($"{item.Id}: invalid or mismatched edges");continue;}if(!ds.Contains(a.Target))ds.Add(a.Target);}
            active.Add(a);}deps[item.Id]=ds;valid[item.Id]=active;}
        var order=new List<string>();var done=new HashSet<string>(StringComparer.Ordinal);
        while(order.Count<Items.Count){var progress=false;foreach(var item in Items)if(!done.Contains(item.Id)&&deps[item.Id].All(done.Contains)){done.Add(item.Id);order.Add(item.Id);progress=true;}
            if(!progress){var blocked=Items.Where(i=>!done.Contains(i.Id)).Select(i=>i.Id).ToArray();bool Reaches(string start,string current,HashSet<string> seen){foreach(var next in deps[current]){if(next==start)return true;if(seen.Add(next)&&Reaches(start,next,seen))return true;}return false;}
                var cycle=blocked.Where(id=>Reaches(id,id,new HashSet<string>(StringComparer.Ordinal){id})).ToArray();return Fail($"Dependency cycle: {string.Join(", ",cycle)}",cycle,blocked);}}
        var boxes=new Dictionary<string,Rect>(StringComparer.Ordinal);
        foreach(var id in order){var item=byId[id];var rect=item.Rect;
            foreach(var horizontal in new[]{true,false}){var size=horizontal?item.Sizing.X:item.Sizing.Y;size??=new();var min=size.Min;var max=size.Max;var preferred=size.Preferred??(horizontal?rect.Width:rect.Height);
                if(!double.IsFinite(min)||min<0||double.IsNaN(max)||max<min||!double.IsFinite(preferred)||preferred<0)return Fail($"{id}: invalid {(horizontal?"x":"y")} sizing");
                var constraints=valid[id].Select((a,i)=>(a,i)).Where(x=>Horizontal(x.a.Edge)==horizontal).OrderByDescending(x=>x.a.Hard).ThenByDescending(x=>x.a.Priority).ThenBy(x=>x.i).Select(x=>(Factor:x.a.SourceFraction??Factor(x.a.Edge),Value:(!string.IsNullOrEmpty(x.a.Guideline)?(horizontal?Guidelines.Vertical:Guidelines.Horizontal)[x.a.Guideline]:Edge(boxes[x.a.Target!],x.a.TargetEdge!.Value))+x.a.Offset,x.a.Hard)).ToArray();
                var length=Math.Clamp(preferred,min,max);var origin=horizontal?rect.X:rect.Y;
                if(constraints.Length>0){var first=constraints[0];var other=constraints.Skip(1).FirstOrDefault(c=>c.Factor!=first.Factor);if(other!=default)length=Math.Clamp((other.Value-first.Value)/(other.Factor-first.Factor),min,max);origin=first.Value-first.Factor*length;}
                foreach(var c in constraints)if(Math.Abs(origin+c.Factor*length-c.Value)>1e-5*Math.Max(1,Math.Abs(c.Value))){if(c.Hard)return Fail($"{id}: unsatisfied hard {(horizontal?"x":"y")} attachment");warnings.Add($"{id}: unsatisfied soft {(horizontal?"x":"y")} attachment");}
                rect=horizontal?rect with {X=origin,Width=length}:rect with {Y=origin,Height=length};}
            boxes[id]=rect;}
        Rect content=new(Bounds.X,Bounds.Y,0,0);if(Items.Count>0){var all=Items.Select(i=>boxes[i.Id]).ToArray();var left=all.Min(r=>r.X);var top=all.Min(r=>r.Y);content=new(left,top,all.Max(r=>r.X+r.Width)-left,all.Max(r=>r.Y+r.Height)-top);}
        return new(true,null,boxes,order,content,policy,policy=="clip"?Bounds:null,warnings);
    }
}
