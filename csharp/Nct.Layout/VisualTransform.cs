namespace Nct.Layout;

public readonly record struct Point(double X,double Y);
// Column-vector affine matrix: [ A C E ; B D F ; 0 0 1 ].
public readonly record struct AffineTransform(double A,double B,double C,double D,double E,double F)
{
    public static AffineTransform Identity => new(1,0,0,1,0,0);
    public static AffineTransform operator *(AffineTransform a,AffineTransform b)=>new(a.A*b.A+a.C*b.B,a.B*b.A+a.D*b.B,a.A*b.C+a.C*b.D,a.B*b.C+a.D*b.D,a.A*b.E+a.C*b.F+a.E,a.B*b.E+a.D*b.F+a.F);
    public Point Apply(Point p)=>new(A*p.X+C*p.Y+E,B*p.X+D*p.Y+F);
    public bool TryInverse(out AffineTransform inverse){var determinant=A*D-B*C;if(Math.Abs(determinant)<1e-9){inverse=default;return false;}inverse=new(D/determinant,-B/determinant,-C/determinant,A/determinant,(C*F-D*E)/determinant,(B*E-A*F)/determinant);return true;}
}
public readonly record struct HitResult(bool Hit,string Diagnostic);
public static class VisualTransform
{
    public static AffineTransform Make(Rect rect,Point origin,Point? scale=null,double rotationDegrees=0,Point? shear=null)
    {var s=scale??new Point(1,1);var h=shear??new Point(0,0);var x=rect.X+origin.X;var y=rect.Y+origin.Y;var angle=rotationDegrees*Math.PI/180;var c=Math.Cos(angle);var sin=Math.Sin(angle);return new AffineTransform(1,0,0,1,x,y)*new AffineTransform(c,sin,-sin,c,0,0)*new AffineTransform(1,h.Y,h.X,1,0,0)*new AffineTransform(s.X,0,0,s.Y,0,0)*new AffineTransform(1,0,0,1,-x,-y);}
    public static IReadOnlyList<Point> Corners(Rect rect,AffineTransform matrix)=>new[]{new Point(rect.X,rect.Y),new Point(rect.X+rect.Width,rect.Y),new Point(rect.X+rect.Width,rect.Y+rect.Height),new Point(rect.X,rect.Y+rect.Height)}.Select(matrix.Apply).ToArray();
    public static Rect Bounds(Rect rect,AffineTransform matrix){var p=Corners(rect,matrix);var x=p.Min(q=>q.X);var y=p.Min(q=>q.Y);return new(x,y,p.Max(q=>q.X)-x,p.Max(q=>q.Y)-y);}
    public static (Point From,Point To) Line(Point from,Point to,AffineTransform matrix)=>(matrix.Apply(from),matrix.Apply(to));
    public static HitResult HitTest(Rect rect,AffineTransform matrix,Point point){if(!matrix.TryInverse(out var inverse))return new(false,"Non-invertible transform");var p=inverse.Apply(point);return new(p.X>=rect.X&&p.Y>=rect.Y&&p.X<rect.X+rect.Width&&p.Y<rect.Y+rect.Height,"");}
}
