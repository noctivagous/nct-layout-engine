# Shell kit additions (C#)

Engine support for app shells built from several windows and drawers — written for
Floating Marker for Windows (borderless document window, interior drawers, exterior
keyboard drawer, Drawing Settings squares on the window's edge), and general: nothing here
knows about that app. All additions live in `Nct.Layout` except the window surface, which
is in `Nct.Layout.Maui`. Behaviour is pinned by checks in `ParityChecks/Program.cs`
("Shell kit checks" section). The projects target .NET 10.

## 1. Cross-surface coordinator — `SurfaceCoordinator`

Several windows are several layout surfaces, one `ViewportAdapter` each. The coordinator
positions the surfaces themselves in a shared (screen) coordinate space: a surface's edge
attaches to another surface's edge, or to a named box on it, with an offset. Two
attachments on opposite edges of one axis also set that axis's extent.

```csharp
var coord = new SurfaceCoordinator();
coord.AddSurface("main", mainWindowRect);
coord.AddSurface("keyboard", new(0, 0, 400, 120));
coord.Attach("keyboard", BoxEdge.Top, "main", null, BoxEdge.Bottom, 8);
coord.Attach("keyboard", BoxEdge.Left, "main", null, BoxEdge.Left);
coord.Attach("keyboard", BoxEdge.Right, "main", null, BoxEdge.Right); // width follows main
coord.SetBoxes("main", adapter.CurrentBoxes); // surface-local boxes, for box targets
var placed = coord.Resolve(); // dependency order, cycle reporting like LayoutContainer
coord.BoxInShared("main", "rail"); // a box in shared coordinates
```

## 2. Animation path — `LayoutInterpolation`, `GuidelineAnimator`, adapter diffing

- `LayoutInterpolation.Between(from, to, t, easing)` blends two box dictionaries (and
  `BetweenTransforms` blends transform dictionaries), so a host animates between two
  laid-out states by re-applying interpolated boxes each frame. Boxes present in only one
  state appear/disappear at the ends; give a box an explicit endpoint in both states when
  it must shrink or slide out.
- `GuidelineAnimator` drives one growable guideline toward a target shift frame by frame;
  the scaffold re-resolves from the moved line. Fraction lines refuse, as they do for
  `RequestShift`.
- `ViewportAdapter.Apply` now diffs by default: elements whose box and transform are
  unchanged are not re-sent to the surface, viewport/extent are only re-set when changed,
  and the scroll offset is only re-asserted when it differs. Pass `diffElements: false`
  to restore the always-apply behaviour.

## 3. Regions — `LayoutRegions`, adapter box accessors

Reserved ID prefixes give a box a window-system role: `caption.<name>` (caption buttons —
report min/max/close to the OS so snap layouts keep working), `drag.<name>`,
`resize.<edge>` (n, s, e, w, ne, nw, se, sw), `hit.<name>`. `LayoutRegions.FromBoxes`
extracts them; `LayoutRegions.HitTest` returns the topmost region at a point (later
entries are on top, so caption buttons registered after the titlebar's drag region win).
`ViewportAdapter.TryGetBox` / `BoxOf` / `MatrixOf` / `CurrentBoxes` expose the laid-out
boxes the regions are read from.

## 4. Detach and re-parent — `LayoutHost.Remove`, `Detach`, `MoveTo`

A nested host can be removed from its parent (`Remove(id)` on the parent, or `Detach()`
on the child) and added to another host; its subtree and cached state are untouched.
`Parent`, `ChildIds` and `HasChild` expose the ownership. A panel that is an interior
drawer in one arrangement and a floating window in another is one host moved between two
parents, not two copies.

## 5. Window surface — `MauiWindowSurface` (Nct.Layout.Maui)

The non-scrolling counterpart of `MauiViewportSurface`: a plain `AbsoluteLayout` as a
window's content, for fixed frames with drawers and overlays. See the project README.

## 6. Subtree breakpoints and automation descriptors

- `BreakpointSet` — ordered named rules over a subtree's *own* available size (not the
  device viewport): `Add("compact", maxWidth: 660).Add("full")`, then `Select(available)`
  or `ScaffoldFor(available, scaffolds)` to swap a scaffold set while guideline names stay
  stable. A component responds to the space its current home gives it.
- `AutomationRegistry` — `Describe(id, role, name)` beside the layout, then
  `Build(boxes, clip)` (or `Build(hostResult)`) produces name/role/rect descriptors, with
  boxes entirely outside the clip marked `Offscreen` — a parked drawer is present but
  offscreen, which is what an assertion harness (and an accessibility tree) needs to
  distinguish from missing.
