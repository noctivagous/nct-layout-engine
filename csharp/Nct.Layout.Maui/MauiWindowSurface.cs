using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using MauiRect = Microsoft.Maui.Graphics.Rect;
using LayoutRect = Nct.Layout.Rect;
using LayoutPoint = Nct.Layout.Point;

namespace Nct.Layout.Maui;

/// <summary>MAUI surface for a non-scrolling window: an <see cref="AbsoluteLayout"/> that is
/// the window's content, for shells whose layout is a fixed frame with drawers and overlays
/// rather than a scrollable document. Pairs with the toolkit-independent
/// <see cref="ViewportAdapter{TElement}"/>; scroll calls are accepted and ignored (the
/// offset is always zero), so a host result with a scroll policy degrades to clipping.
/// All calls must be made on the MAUI UI thread.</summary>
public sealed class MauiWindowSurface : IViewportSurface<View>
{
    private readonly AbsoluteLayout content;

    public MauiWindowSurface(AbsoluteLayout content)
    {
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        content.IsClippedToBounds = true;
    }

    public void SetViewport(LayoutRect bounds, bool scrollable)
    {
        content.WidthRequest = bounds.Width;
        content.HeightRequest = bounds.Height;
    }

    public void SetContentExtent(LayoutRect extent)
    {
        // A window's content extent is its frame; boxes outside it are clipped.
    }

    public void SetElement(View element, LayoutRect layout, AffineTransform transform, LayoutPoint contentOrigin)
    {
        // Same rule as MauiViewportSurface: MAUI exposes rotation and axis scales, but no
        // general affine shear; reject unsupported matrices rather than render them wrongly.
        var sx = Math.Sqrt(transform.A * transform.A + transform.B * transform.B);
        if (sx < 1e-9) throw new NotSupportedException("A non-invertible transform cannot be applied to a MAUI view.");
        var determinant = transform.A * transform.D - transform.B * transform.C;
        var sy = determinant / sx;
        var dot = transform.A * transform.C + transform.B * transform.D;
        if (Math.Abs(sy) < 1e-9 || Math.Abs(dot) > 1e-8 * Math.Max(1, sx * Math.Abs(sy)))
            throw new NotSupportedException("MAUI view transforms do not support this shear or singular matrix.");
        if (element.Parent is not null && element.Parent != content)
            throw new InvalidOperationException("The view already belongs to another parent.");
        if (element.Parent is null) content.Children.Add(element);
        var transformedOrigin = transform.Apply(new(layout.X, layout.Y));
        AbsoluteLayout.SetLayoutFlags(element, AbsoluteLayoutFlags.None);
        AbsoluteLayout.SetLayoutBounds(element, new MauiRect(layout.X - contentOrigin.X, layout.Y - contentOrigin.Y, layout.Width, layout.Height));
        element.AnchorX = 0; element.AnchorY = 0;
        element.TranslationX = transformedOrigin.X - layout.X;
        element.TranslationY = transformedOrigin.Y - layout.Y;
        element.Rotation = Math.Atan2(transform.B, transform.A) * 180 / Math.PI;
        element.ScaleX = sx; element.ScaleY = sy;
    }

    public LayoutPoint GetScrollOffset() => new(0, 0);

    public void SetScrollOffset(LayoutPoint offset) { }
}
