# .NET MAUI viewport surface

`MauiViewportSurface` connects the shared `ViewportAdapter<View>` to a MAUI `ScrollView` and `AbsoluteLayout`. It accepts ordinary MAUI views and SkiaSharp `SKCanvasView` / `SKGLView` instances: those are MAUI views and remain responsible for their own drawing, input, and invalidation. Register SkiaSharp with `UseSkiaSharp()` in the application as required by the SkiaSharp MAUI package.

```csharp
var content = new AbsoluteLayout();
var viewport = new ScrollView();
var surface = new MauiViewportSurface(viewport, content);
var adapter = new ViewportAdapter<View>(surface);
adapter.Register("graph", mySkiaCanvasView);
adapter.Apply(hostResult);
```

Calls must run on the MAUI UI thread. The viewport's content must be empty or the supplied `AbsoluteLayout`; registered views must be unattached or already belong to it. The application must put `viewport` in its visual tree. Scroll operations are asynchronous; `ScrollFailed` reports failures. MAUI view properties cannot represent arbitrary affine shear, so sheared or singular transforms throw `NotSupportedException`. Use a Skia drawing surface for arbitrary affine rendering.

`MauiWindowSurface` is the non-scrolling counterpart for app shells: it connects the same `ViewportAdapter<View>` to a plain `AbsoluteLayout` that is the window's content — a fixed frame with drawers and overlays rather than a scrollable document. Scroll calls are accepted and ignored (the offset is always zero), so a scroll-policy layout degrades to clipping.

```csharp
var frame = new AbsoluteLayout();
var surface = new MauiWindowSurface(frame);
var adapter = new ViewportAdapter<View>(surface);
adapter.Register("canvas", mySkiaCanvasView);
adapter.Apply(hostResult);
```

The project defaults to `net10.0-maccatalyst` for local development. Consumers may override `TargetFramework` to another installed .NET MAUI target and must install that platform workload. Platform-specific app packaging, SkiaSharp registration, and pointer dispatch are host responsibilities.
