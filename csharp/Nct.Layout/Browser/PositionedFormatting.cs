using Nct.Layout;
namespace Nct.Layout.Browser;

public sealed record PositionedItem(string Id,double Width,double Height,double? Left=null,double? Right=null,double? Top=null,double? Bottom=null);
public sealed record PositionedLayout(IReadOnlyDictionary<string,Rect> Boxes,Scaffold Guidelines);
/// <summary>Places measured out-of-flow boxes in a caller-selected containing block.</summary>
public static class PositionedFormatting
{
    public static PositionedLayout Layout(Rect containingBlock,IReadOnlyList<PositionedItem> items)
    {
        var container=new LayoutContainer(containingBlock);var lines=new Scaffold("PositionedFormatting").AddVertical("left",new(GuidelineUnit.Points,0)).AddVertical("right",new(GuidelineUnit.FromMaxPoints,0)).AddHorizontal("top",new(GuidelineUnit.Points,0)).AddHorizontal("bottom",new(GuidelineUnit.FromMaxPoints,0));container.Guidelines=lines.Resolve(containingBlock);
        foreach(var item in items){if(!double.IsFinite(item.Width)||!double.IsFinite(item.Height)||item.Width<0||item.Height<0||new[]{item.Left,item.Right,item.Top,item.Bottom}.Any(v=>v.HasValue&&!double.IsFinite(v.Value)))throw new ArgumentException($"Invalid positioned item: {item.Id}");var attachments=new List<Attachment>();if(item.Left is double left)attachments.Add(new(BoxEdge.Left,Guideline:"left",Offset:left));if(item.Right is double right)attachments.Add(new(BoxEdge.Right,Guideline:"right",Offset:-right));if(item.Top is double top)attachments.Add(new(BoxEdge.Top,Guideline:"top",Offset:top));if(item.Bottom is double bottom)attachments.Add(new(BoxEdge.Bottom,Guideline:"bottom",Offset:-bottom));container.Add(item.Id,new Rect(containingBlock.X,containingBlock.Y,item.Width,item.Height),attachments);}
        var result=container.Layout();if(!result.Ok)throw new ArgumentException(result.Error);var registry=new ElementRegistry();foreach(var pair in result.Boxes!)registry.RegisterBox(pair.Key,pair.Value);return new(result.Boxes!,registry.EmitInto(lines,new Point(containingBlock.X,containingBlock.Y)));
    }
}
