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
    private IReadOnlyList<GuidelineSegment> guidelines=[];private AffineTransform parent=AffineTransform.Identity;private Rect? extent;private bool scrolling;private Point? savedPosition;
    public void Register(string id,TElement element){if(string.IsNullOrEmpty(id))throw new ArgumentException("Element ID is required",nameof(id));elements[id]=element;}
    public bool Unregister(string id){boxes.Remove(id);matrices.Remove(id);return elements.Remove(id);}
    public void Apply(HostResult result,AffineTransform? containerTransform=null,IReadOnlyDictionary<string,AffineTransform>? transforms=null,IReadOnlyList<GuidelineSegment>? guidelineSegments=null)
    {
        if(!result.Ok||result.Placement?.Boxes is null||result.ClipRect is null)throw new ArgumentException("A successful host result with boxes and clip rectangle is required",nameof(result));
        SavePosition();var viewport=result.ClipRect.Value;var scroll=result.Overflow=="scroll";var content=scroll?result.ScrollBounds??throw new ArgumentException("Scroll bounds are required",nameof(result)):viewport;
        parent=containerTransform??AffineTransform.Identity;guidelines=guidelineSegments?.ToArray()??[];boxes.Clear();matrices.Clear();
        surface.SetViewport(viewport,scroll);surface.SetContentExtent(content);
        foreach(var (id,box) in result.Placement.Boxes){boxes[id]=box;if(!elements.TryGetValue(id,out var element))continue;var matrix=parent*(transforms is not null&&transforms.TryGetValue(id,out var local)?local:AffineTransform.Identity);matrices[id]=matrix;surface.SetElement(element,box,matrix,new(content.X,content.Y));}
        extent=content;scrolling=scroll;var position=savedPosition??new(viewport.X,viewport.Y);surface.SetScrollOffset(scroll?new(position.X-content.X,position.Y-content.Y):new(0,0));
    }
    public Point? SavePosition(){if(scrolling&&extent is Rect r){var offset=surface.GetScrollOffset();savedPosition=new(r.X+offset.X,r.Y+offset.Y);}return savedPosition;}
    public void RestorePosition(Point position){if(!double.IsFinite(position.X)||!double.IsFinite(position.Y))throw new ArgumentException("Invalid scroll position",nameof(position));savedPosition=position;if(scrolling&&extent is Rect r)surface.SetScrollOffset(new(position.X-r.X,position.Y-r.Y));}
    public HitResult HitTest(string id,Point point)=>boxes.TryGetValue(id,out var box)&&matrices.TryGetValue(id,out var matrix)?VisualTransform.HitTest(box,matrix,point):new(false,"Unknown element");
    public WireframeGeometry Wireframe()=>new(boxes.Where(pair=>matrices.ContainsKey(pair.Key)).ToDictionary(pair=>pair.Key,pair=>VisualTransform.Corners(pair.Value,matrices[pair.Key]),StringComparer.Ordinal),guidelines.Select(line=>new GuidelineSegment(parent.Apply(line.From),parent.Apply(line.To))).ToArray());
}
