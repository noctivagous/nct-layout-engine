namespace Nct.Layout;

public sealed record TemplateSlot(string Id,string Left,string Right,string Top,string Bottom,string Tag="",string Binding="",object? Data=null,LayoutTemplate? Template=null,bool HasData=false);
public sealed record TemplateBuild(Scaffold Scaffold,IReadOnlyList<TemplateSlot> Slots);
public sealed record TemplateRecord(string Id,Rect Rect,string Tag,string Binding,object? Data);
public sealed record TemplateInstance(string Id,Rect Rect,IReadOnlyList<TemplateRecord> Slots,int? Depth=null);
public sealed record TemplateItem(string Id,object? Data=null);
public sealed record TemplateTreeNode(string Id,object? Data=null,IReadOnlyList<TemplateTreeNode>? Children=null,bool Expanded=true);
public sealed record TemplateRepeatResult(IReadOnlyList<TemplateInstance> Instances,double ContentHeight);
public sealed record TemplateTreeResult(IReadOnlyList<TemplateInstance> Instances,Scaffold Scaffold,double ContentHeight);

public sealed class LayoutTemplate(Func<object?,AvailableSize,HostMeasurement> measure,Func<Rect,object?,TemplateBuild> build)
{
    public HostMeasurement Measure(object? data,AvailableSize available){var m=measure(data,available);if(m is null||!double.IsFinite(m.Size.Width)||!double.IsFinite(m.Size.Height)||m.Size.Width<0||m.Size.Height<0)throw new InvalidOperationException("Invalid template measurement");return m;}
    private static void ValidateId(string id){if(string.IsNullOrEmpty(id)||id.Contains('/'))throw new ArgumentException("Template IDs must be nonempty and contain no slash");}
    public TemplateInstance Instantiate(string id,object? data,Rect bounds,int depth=0)
    {
        ValidateId(id);if(depth>=32)throw new InvalidOperationException("Template nesting limit exceeded");var built=build(bounds,data)??throw new InvalidOperationException("Template build requires scaffold and slots");
        var records=new List<TemplateRecord>();var used=new HashSet<string>(StringComparer.Ordinal);
        foreach(var slot in built.Slots){ValidateId(slot.Id);if(!used.Add(slot.Id))throw new ArgumentException($"Duplicate slot ID: {slot.Id}");var rect=new GuidelineBox(built.Scaffold,slot.Left,slot.Right,slot.Top,slot.Bottom).Layout(bounds);var childData=slot.HasData?slot.Data:data;records.Add(new($"{id}/{slot.Id}",rect,slot.Tag,slot.Binding,childData));
            if(slot.Template is not null){var nested=slot.Template.Instantiate(slot.Id,childData,rect,depth+1);records.AddRange(nested.Slots.Select(child=>child with {Id=$"{id}/{child.Id}"}));}}
        return new(id,bounds,records);
    }
    public TemplateRepeatResult RepeatFlow(Rect parent,IReadOnlyList<TemplateItem> items,double itemWidth,double gutter=0,double rowGap=0)
    {
        if(!double.IsFinite(itemWidth)||itemWidth<0)throw new ArgumentException("Invalid item width");var seen=new HashSet<string>(StringComparer.Ordinal);var sizes=items.Select(item=>{ValidateId(item.Id);if(!seen.Add(item.Id))throw new ArgumentException("Duplicate instance ID");return Measure(item.Data,new(itemWidth,null)).Size;}).ToArray();
        var flow=new FlowScaffold("TemplateRepeat",gutter,rowGap);var boxes=flow.LayoutChildren(parent,sizes);return new(items.Select((item,i)=>Instantiate(item.Id,item.Data,boxes[i].Layout(parent))).ToArray(),flow.ContentHeight);
    }
    public TemplateTreeResult RepeatTree(Rect parent,IReadOnlyList<TemplateTreeNode> nodes,double indent=20,double gap=0)
    {
        if(!double.IsFinite(indent)||indent<0||!double.IsFinite(gap)||gap<0)throw new ArgumentException("Invalid tree spacing");var instances=new List<TemplateInstance>();var slotIds=new HashSet<string>(StringComparer.Ordinal);var scaffold=new Scaffold("TemplateTree");double y=0;
        void Visit(IReadOnlyList<TemplateTreeNode> siblings,string prefix,int depth){if(siblings.Count==0)return;if(depth>=32)throw new InvalidOperationException("Tree nesting limit exceeded");var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var node in siblings){ValidateId(node.Id);if(!seen.Add(node.Id))throw new ArgumentException("Duplicate sibling ID");var path=prefix.Length>0?$"{prefix}/{node.Id}":node.Id;var width=Math.Max(0,parent.Width-indent*depth);var m=Measure(node.Data,new(width,null));var line=$"item{instances.Count}";
                scaffold.AddVertical(line+".left",new(GuidelineUnit.Points,indent*depth)).AddVertical(line+".right",new(GuidelineUnit.Points,indent*depth+width)).AddHorizontal(line+".top",new(GuidelineUnit.Points,y)).AddHorizontal(line+".bottom",new(GuidelineUnit.Points,y+m.Size.Height));
                var rect=new GuidelineBox(scaffold,line+".left",line+".right",line+".top",line+".bottom").Layout(parent);var instance=Instantiate(node.Id,node.Data,rect);var slots=instance.Slots.Select(s=>prefix.Length>0?s with {Id=$"{prefix}/{s.Id}"}:s).ToArray();foreach(var slot in slots)if(!slotIds.Add(slot.Id))throw new ArgumentException("Duplicate tree slot path");instances.Add(instance with {Id=path,Depth=depth,Slots=slots});y+=m.Size.Height+gap;if(node.Expanded)Visit(node.Children??[],path,depth+1);}}
        Visit(nodes,"",0);return new(instances,scaffold,Math.Max(0,y-(instances.Count>0?gap:0)));
    }
}
