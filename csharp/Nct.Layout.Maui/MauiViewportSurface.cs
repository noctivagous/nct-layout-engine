using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using MauiRect = Microsoft.Maui.Graphics.Rect;
using LayoutRect = Nct.Layout.Rect;
using LayoutPoint = Nct.Layout.Point;

namespace Nct.Layout.Maui;

/// <summary>MAUI surface for the toolkit-independent viewport adapter.
/// All calls must be made on the MAUI UI thread.</summary>
public sealed class MauiViewportSurface : IViewportSurface<View>
{
    private readonly ScrollView viewport;
    private readonly AbsoluteLayout content;
    private LayoutPoint requestedOffset;
    private bool scrolling;

    public MauiViewportSurface(ScrollView viewport, AbsoluteLayout content)
    {
        this.viewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        if (viewport.Content is not null && viewport.Content != content)
            throw new ArgumentException("The viewport already contains a different view.", nameof(viewport));
        viewport.Content = content;
        content.IsClippedToBounds = true;
    }

    public void SetViewport(LayoutRect bounds, bool scrollable)
    {
        viewport.WidthRequest = bounds.Width;
        viewport.HeightRequest = bounds.Height;
        viewport.Orientation = scrollable ? ScrollOrientation.Both : ScrollOrientation.Neither;
        scrolling = scrollable;
    }

    public void SetContentExtent(LayoutRect extent)
    {
        content.WidthRequest = extent.Width;
        content.HeightRequest = extent.Height;
    }

    public void SetElement(View element, LayoutRect layout, AffineTransform transform, LayoutPoint contentOrigin)
    {
        // MAUI exposes rotation and axis scales, but no general affine shear.
        // Reject unsupported matrices rather than silently rendering them wrongly.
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

    public LayoutPoint GetScrollOffset() => scrolling ? new(viewport.ScrollX, viewport.ScrollY) : requestedOffset;

    public void SetScrollOffset(LayoutPoint offset)
    {
        requestedOffset = offset;
        if (scrolling) _ = ScrollAsync(offset);
    }

    private async Task ScrollAsync(LayoutPoint offset)
    {
        try { await viewport.ScrollToAsync(offset.X, offset.Y, false); }
        catch (Exception ex) { ScrollFailed?.Invoke(this, ex); }
    }

    public event EventHandler<Exception>? ScrollFailed;
}
