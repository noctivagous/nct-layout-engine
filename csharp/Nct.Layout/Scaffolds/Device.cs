namespace Nct.Layout;
public readonly record struct Insets(double Top=0,double Right=0,double Bottom=0,double Left=0);
public sealed record DeviceProfile(string Id,double MinWidth,int Columns,double Inset,double MaxContentWidth,string SizeClass);
public sealed record DevicePick(DeviceProfile Profile,string Orientation,Rect Viewport,Rect Content,Rect ContentArea);
public static class Device
{
    public static IReadOnlyList<DeviceProfile> DefaultProfiles {get;}=Array.AsReadOnly(new[]{new DeviceProfile("phone",0,4,16,640,"compact"),new DeviceProfile("tablet",700,8,24,960,"regular"),new DeviceProfile("desktop",1100,12,32,1200,"wide")});
    public static DevicePick Pick(Rect viewport,Insets safe=default,IReadOnlyList<DeviceProfile>? profiles=null)
    {profiles??=DefaultProfiles;if(profiles.Count==0)throw new ArgumentException("At least one profile is required.");var content=new Rect(viewport.X+safe.Left,viewport.Y+safe.Top,Math.Max(0,viewport.Width-safe.Left-safe.Right),Math.Max(0,viewport.Height-safe.Top-safe.Bottom));var profile=profiles[0];foreach(var p in profiles)if(viewport.Width>=p.MinWidth)profile=p;var width=Math.Max(0,Math.Min(content.Width-profile.Inset*2,profile.MaxContentWidth));return new(profile,viewport.Width<viewport.Height?"portrait":"landscape",viewport,content,new(content.X+(content.Width-width)/2,content.Y,width,content.Height));}
    public static (DevicePick Pick,Scaffold Scaffold) Scaffolds(Rect viewport,Insets safe=default,IReadOnlyList<DeviceProfile>? profiles=null)
    {var pick=Pick(viewport,safe,profiles);Scaffold Frame(string name,Rect r,int priority){var s=new Scaffold(name){Priority=priority};return s.AddVertical("left",new(GuidelineUnit.Points,r.X-viewport.X)).AddVertical("right",new(GuidelineUnit.FromMaxPoints,viewport.Width-(r.X+r.Width-viewport.X))).AddHorizontal("top",new(GuidelineUnit.Points,r.Y-viewport.Y)).AddHorizontal("bottom",new(GuidelineUnit.FromMaxPoints,viewport.Height-(r.Y+r.Height-viewport.Y)));}
        var grid=new Scaffold("Grid"+pick.Profile.Columns){Priority=3};for(var i=0;i<=pick.Profile.Columns;i++)grid.AddVertical($"c{i}",new(GuidelineUnit.Points,pick.ContentArea.X-viewport.X+pick.ContentArea.Width*i/pick.Profile.Columns));return (pick,ScaffoldSet.Merge([Frame("SafeArea",pick.Content,1),Frame("ContentArea",pick.ContentArea,2),grid]));}
    public static Size MeasureImage(double naturalWidth,double naturalHeight,double columnWidth)=>naturalWidth<=0||naturalHeight<=0||columnWidth<=0?new(0,0):new(columnWidth,columnWidth*naturalHeight/naturalWidth);
}
