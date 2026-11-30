namespace Nct.Layout;

public readonly record struct AvailableSize(double? Width,double? Height);
public sealed record HostMeasurement(Size Size,double? Baseline=null);
public sealed record HostPlacement(Size Size,Rect ContentBounds,Rect? Viewport=null,IReadOnlyDictionary<string,AvailableSize>? NextAvailable=null,IReadOnlyDictionary<string,Rect>? Boxes=null);
public sealed record HostResult(bool Ok,string? Error,HostPlacement? Placement,IReadOnlyList<string> Diagnostics,bool Converged,string Overflow,bool Overflows,Rect? ClipRect,Rect? ScrollBounds,IReadOnlyDictionary<string,HostResult> Nested);

public sealed class LayoutHost
{
    private sealed record Child(string Id,Func<AvailableSize,HostMeasurement>? Measure,LayoutHost? Host);
    private readonly List<Child> children=[];private LayoutHost? parent;private bool dirty=true;private HostResult? cached;private AvailableSize cachedAvailable;
    private Func<AvailableSize,IReadOnlyDictionary<string,HostMeasurement>,HostPlacement> placement=null!;private Func<AvailableSize,IReadOnlyDictionary<string,HostMeasurement>,HostPlacement,IReadOnlyDictionary<string,AvailableSize>>? shrinkCallback;private string overflow="clip";private int maxPasses=3;
    public Func<AvailableSize,IReadOnlyDictionary<string,HostMeasurement>,HostPlacement> Placement {get=>placement;set{placement=value;MarkDirty();}}
    public Func<AvailableSize,IReadOnlyDictionary<string,HostMeasurement>,HostPlacement,IReadOnlyDictionary<string,AvailableSize>>? ShrinkCallback {get=>shrinkCallback;set{shrinkCallback=value;MarkDirty();}}
    public string Overflow {get=>overflow;set{overflow=value;MarkDirty();}}public int MaxPasses {get=>maxPasses;set{maxPasses=value;MarkDirty();}}
    public LayoutHost(Func<AvailableSize,IReadOnlyDictionary<string,HostMeasurement>,HostPlacement> placement,string overflow="clip",int maxPasses=3){Placement=placement;Overflow=overflow;MaxPasses=maxPasses;}
    public void MarkDirty(){dirty=true;if(parent is not null&&!parent.dirty)parent.MarkDirty();}
    public LayoutHost Add(string id,Func<AvailableSize,HostMeasurement> measure){children.Add(new(id,measure,null));MarkDirty();return this;}
    public LayoutHost AddHost(string id,LayoutHost host){if(host.parent is not null)throw new InvalidOperationException("Nested host already has an owner");for(var p=this;p is not null;p=p.parent)if(p==host)throw new InvalidOperationException("Nested hosts cannot form a cycle");host.parent=this;children.Add(new(id,null,host));MarkDirty();return this;}
    public LayoutHost? Parent=>parent;
    public IReadOnlyList<string> ChildIds=>children.Select(c=>c.Id).ToArray();
    public bool HasChild(string id)=>children.Any(c=>c.Id==id);
    /// <summary>Removes a child (a measured element or a nested host). A removed host is
    /// detached: its parent link is cleared, its own subtree and cached state are untouched,
    /// and it can be added to another host. This is how a panel moves between homes — an
    /// interior drawer and a floating window are two hosts for the same subtree.</summary>
    public bool Remove(string id){var index=children.FindIndex(c=>c.Id==id);if(index<0)return false;var child=children[index];children.RemoveAt(index);if(child.Host is not null)child.Host.parent=null;cached=null;MarkDirty();return true;}
    /// <summary>Detaches this host from its parent, if any. Returns false when it had none.</summary>
    public bool Detach(){if(parent is null)return false;var owner=parent;var entry=owner.children.FirstOrDefault(c=>c.Host==this);if(entry is null){parent=null;return false;}return owner.Remove(entry.Id);}
    /// <summary>Moves this host to a new parent under a (possibly new) id.</summary>
    public LayoutHost MoveTo(LayoutHost newParent,string id){Detach();newParent.AddHost(id,this);return this;}
    private static bool ValidSize(AvailableSize s)=>(s.Width is null||double.IsFinite(s.Width.Value)&&s.Width>=0)&&(s.Height is null||double.IsFinite(s.Height.Value)&&s.Height>=0);
    private static bool Exceeds(Rect c,Rect v)=>c.X<v.X||c.Y<v.Y||c.X+c.Width>v.X+v.Width||c.Y+c.Height>v.Y+v.Height;
    private static Rect Union(Rect a,Rect b){var x=Math.Min(a.X,b.X);var y=Math.Min(a.Y,b.Y);return new(x,y,Math.Max(a.X+a.Width,b.X+b.Width)-x,Math.Max(a.Y+a.Height,b.Y+b.Height)-y);}
    public HostResult Layout(AvailableSize available)
    {
        HostResult Fail(string error)=>new(false,error,null,[],false,Overflow,false,null,null,new Dictionary<string,HostResult>());
        if(!ValidSize(available))return Fail("Invalid available size");
        if(children.Any(c=>string.IsNullOrEmpty(c.Id))||children.Select(c=>c.Id).Distinct(StringComparer.Ordinal).Count()!=children.Count)return Fail("Duplicate or empty child id");
        if(!dirty&&cached is not null&&cachedAvailable==available)return cached;
        var proposals=children.ToDictionary(c=>c.Id,_=>available,StringComparer.Ordinal);var diagnostics=new List<string>();var nested=new Dictionary<string,HostResult>(StringComparer.Ordinal);HostPlacement? result=null;var converged=false;var limit=Math.Max(1,MaxPasses);
        for(var pass=0;pass<limit;pass++){
            var measured=new Dictionary<string,HostMeasurement>(StringComparer.Ordinal);nested=new(StringComparer.Ordinal);
            foreach(var child in children){HostMeasurement measurement;if(child.Host is not null){var sub=child.Host.Layout(proposals[child.Id]);if(!sub.Ok)return sub;nested[child.Id]=sub;measurement=new(sub.Placement!.Size);diagnostics.AddRange(sub.Diagnostics.Select(d=>$"{child.Id}: {d}"));}else measurement=child.Measure!(proposals[child.Id]);
                if(measurement is null||!double.IsFinite(measurement.Size.Width)||!double.IsFinite(measurement.Size.Height)||measurement.Size.Width<0||measurement.Size.Height<0||(measurement.Baseline is double baseline&&!double.IsFinite(baseline)))return Fail($"Invalid measurement for {child.Id}");measured[child.Id]=measurement;}
            result=Placement(available,measured);if(result is null)return Fail("Placement must return size and content bounds");var viewport=result.Viewport??new Rect(0,0,result.Size.Width,result.Size.Height);
            var shrink=Overflow=="shrink"&&Exceeds(result.ContentBounds,viewport)&&ShrinkCallback is not null?ShrinkCallback(available,measured,result):null;var changed=false;
            foreach(var child in children){AvailableSize next;if((shrink is not null&&shrink.TryGetValue(child.Id,out next))||(result.NextAvailable is not null&&result.NextAvailable.TryGetValue(child.Id,out next))){if(next!=proposals[child.Id]){proposals[child.Id]=next;changed=true;}}}
            if(!changed){converged=true;break;}}
        if(!converged)diagnostics.Add($"Measurement did not converge within {limit} passes");var policy=Overflow;if(policy is not ("clip" or "scroll" or "shrink" or "expand")){diagnostics.Add($"Unsupported overflow policy '{policy}'; using clip");policy="clip";}
        var finalViewport=result!.Viewport??new Rect(0,0,result.Size.Width,result.Size.Height);if(policy=="expand"){finalViewport=Union(finalViewport,result.ContentBounds);result=result with {Size=new(finalViewport.Width,finalViewport.Height)};}
        var overflows=Exceeds(result.ContentBounds,finalViewport);if(policy=="shrink"&&overflows)diagnostics.Add(ShrinkCallback is null?"Shrink requires a measurement policy; clipping remaining overflow":"Shrink could not fit content; clipping remaining overflow");
        cached=new(true,null,result,diagnostics,converged,policy,overflows,finalViewport,policy=="scroll"?Union(finalViewport,result.ContentBounds):null,nested);cachedAvailable=available;dirty=false;return cached;
    }
}
