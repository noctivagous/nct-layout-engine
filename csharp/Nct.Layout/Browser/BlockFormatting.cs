using Nct.Layout;
namespace Nct.Layout.Browser;

/// <summary>Computed dimensions in CSS pixels; measurement and style resolution are supplied by the host.</summary>
public sealed record BlockItem(string Id,double Width,double Height,double MarginTop=0,double MarginBottom=0,double MarginLeft=0,double MarginRight=0);
public sealed record BlockLayout(IReadOnlyDictionary<string,Rect> Boxes,Scaffold Guidelines,double ContentHeight);
public static class BlockFormatting
{
    /// <summary>Collapse adjoining margins using the largest positive and most negative values.</summary>
    public static double CollapseMargins(IEnumerable<double> margins){double positive=0,negative=0;foreach(var margin in margins){if(!double.IsFinite(margin))throw new ArgumentException("Margins must be finite.");positive=Math.Max(positive,margin);negative=Math.Min(negative,margin);}return positive+negative;}
    public static BlockLayout Layout(Rect containingBlock,IReadOnlyList<BlockItem> children)
    {
        if(!double.IsFinite(containingBlock.X)||!double.IsFinite(containingBlock.Y)||!double.IsFinite(containingBlock.Width)||!double.IsFinite(containingBlock.Height)||containingBlock.Width<0||containingBlock.Height<0)throw new ArgumentException("Invalid containing block.");
        var boxes=new Dictionary<string,Rect>(StringComparer.Ordinal);var registry=new ElementRegistry();double cursor=0,previousBottom=0;
        for(var i=0;i<children.Count;i++){var item=children[i];if(string.IsNullOrWhiteSpace(item.Id)||boxes.ContainsKey(item.Id))throw new ArgumentException("Block IDs must be nonempty and unique.");
            if(!double.IsFinite(item.Width)||!double.IsFinite(item.Height)||item.Width<0||item.Height<0||!double.IsFinite(item.MarginLeft)||!double.IsFinite(item.MarginRight))throw new ArgumentException($"Invalid dimensions for {item.Id}.");
            cursor+=i==0?CollapseMargins([item.MarginTop]):CollapseMargins([previousBottom,item.MarginTop]);var box=new Rect(containingBlock.X+item.MarginLeft,containingBlock.Y+cursor,item.Width,item.Height);boxes.Add(item.Id,box);registry.RegisterBox(item.Id,box);cursor+=item.Height;previousBottom=item.MarginBottom;}
        if(children.Count>0)cursor+=CollapseMargins([previousBottom]);return new(boxes,registry.EmitInto(new Scaffold("BrowserBlockFlow"),new Point(containingBlock.X,containingBlock.Y)),cursor);
    }
}
