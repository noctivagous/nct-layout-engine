namespace Nct.Layout;

/// <summary>A platform host implements these operations using its own UI toolkit.</summary>
public interface IViewportSurface<TElement>
{
    void SetViewport(Rect viewport,bool scrollable);
    void SetContentExtent(Rect extent);
    void SetElement(TElement element,Rect layout,AffineTransform transform,Point contentOrigin);
    Point GetScrollOffset();
    void SetScrollOffset(Point offset);
}
public sealed record GuidelineSegment(Point From,Point To);
public sealed record WireframeGeometry(IReadOnlyDictionary<string,IReadOnlyList<Point>> Boxes,IReadOnlyList<GuidelineSegment> Guidelines);

/// <summary>Applies host geometry through platform callbacks. Offsets are in host coordinates.</summary>
public sealed class ViewportAdapter<TElement>(IViewportSurface<TElement> surface)
{
    private readonly Dictionary<string,TElement> elements=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Rect> boxes=new(StringComparer.Ordinal);
    private readonly Dictionary<string,AffineTransform> matrices=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(Rect Box,AffineTransform Matrix)> applied=new(StringComparer.Ordinal);
    private (Rect Viewport,bool Scroll)? appliedViewport;private Rect? appliedExtent;
    private IReadOnlyList<GuidelineSegment> guidelines=[];private AffineTransform parent=AffineTransform.Identity;private Rect? extent;private bool scrolling;private Point? savedPosition;
    public void Register(string id,TElement element){if(string.IsNullOrEmpty(id))throw new ArgumentException("Element ID is required",nameof(id));elements[id]=element;}
    public bool Unregister(string id){boxes.Remove(id);matrices.Remove(id);applied.Remove(id);return elements.Remove(id);}
    /// <summary>The box most recently laid out for <paramref name="id"/>, in host coordinates.</summary>
    public bool TryGetBox(string id,out Rect box)=>boxes.TryGetValue(id,out box);
    public Rect? BoxOf(string id)=>boxes.TryGetValue(id,out var box)?box:null;
    public AffineTransform? MatrixOf(string id)=>matrices.TryGetValue(id,out var matrix)?matrix:null;
    /// <summary>A snapshot of the boxes from the most recent Apply.</summary>
    public IReadOnlyDictionary<string,Rect> CurrentBoxes=>new Dictionary<string,Rect>(boxes,StringComparer.Ordinal);
    public void Apply(HostResult result,AffineTransform? containerTransform=null,IReadOnlyDictionary<string,AffineTransform>? transforms=null,IReadOnlyList<GuidelineSegment>? guidelineSegments=null,bool diffElements=true)
    {
        if(!result.Ok||result.Placement?.Boxes is null||result.ClipRect is null)throw new ArgumentException("A successful host result with boxes and clip rectangle is required",nameof(result));
        SavePosition();var viewport=result.ClipRect.Value;var scroll=result.Overflow=="scroll";var content=scroll?result.ScrollBounds??throw new ArgumentException("Scroll bounds are required",nameof(result)):viewport;
        parent=containerTransform??AffineTransform.Identity;guidelines=guidelineSegments?.ToArray()??[];boxes.Clear();matrices.Clear();
        if(appliedViewport!=(viewport,scroll)){surface.SetViewport(viewport,scroll);appliedViewport=(viewport,scroll);}
        if(appliedExtent!=content){surface.SetContentExtent(content);appliedExtent=content;}
        foreach(var (id,box) in result.Placement.Boxes){boxes[id]=box;if(!elements.TryGetValue(id,out var element))continue;var matrix=parent*(transforms is not null&&transforms.TryGetValue(id,out var local)?local:AffineTransform.Identity);matrices[id]=matrix;
            if(diffElements&&applied.TryGetValue(id,out var previous)&&previous.Box==box&&previous.Matrix==matrix)continue;
            surface.SetElement(element,box,matrix,new(content.X,content.Y));applied[id]=(box,matrix);}
        extent=content;scrolling=scroll;var position=savedPosition??new(viewport.X,viewport.Y);var desired=scroll?new Point(position.X-content.X,position.Y-content.Y):new Point(0,0);var current=surface.GetScrollOffset();
        if(Math.Abs(current.X-desired.X)>1e-9||Math.Abs(current.Y-desired.Y)>1e-9)surface.SetScrollOffset(desired);
    }
    public Point? SavePosition(){if(scrolling&&extent is Rect r){var offset=surface.GetScrollOffset();savedPosition=new(r.X+offset.X,r.Y+offset.Y);}return savedPosition;}
    public void RestorePosition(Point position){if(!double.IsFinite(position.X)||!double.IsFinite(position.Y))throw new ArgumentException("Invalid scroll position",nameof(position));savedPosition=position;if(scrolling&&extent is Rect r)surface.SetScrollOffset(new(position.X-r.X,position.Y-r.Y));}
    public HitResult HitTest(string id,Point point)=>boxes.TryGetValue(id,out var box)&&matrices.TryGetValue(id,out var matrix)?VisualTransform.HitTest(box,matrix,point):new(false,"Unknown element");
    public WireframeGeometry Wireframe()=>new(boxes.Where(pair=>matrices.ContainsKey(pair.Key)).ToDictionary(pair=>pair.Key,pair=>VisualTransform.Corners(pair.Value,matrices[pair.Key]),StringComparer.Ordinal),guidelines.Select(line=>new GuidelineSegment(parent.Apply(line.From),parent.Apply(line.To))).ToArray());
}
