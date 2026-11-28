# nct-layout-engine — one guideline engine, every platform

A layout engine with a single mental model: **every positioning decision is
expressed by attaching UI edges to named guidelines**. Fixed grids, flex/ratio
columns, stacking, centering, wrapping/flow, masonry and staggered grids are
all realized inside the same model — there is no separate flexbox, flow, or
stack engine.

The full design rationale is the spec this repo implements:
[`nct-softwaredev-guidelinebasedlayouts.txt`](nct-softwaredev-guidelinebasedlayouts.txt).
Read that first; this README is the map from the spec to the code.

## How it works

**Guideline.** An invisible line spanning one axis of a container. One spec per
line, exactly one of `by_pt`, `from_max_by_pt`, `by_frac`,
`from_max_by_frac`. `resolve()` is pure math (no layout pass, no solver);
`request_shift()` lets content negotiate growth on growable lines and otherwise
reports refusal — measurement is an *input* to the engine, never a layout mode.

**Scaffold.** A named, reusable set of vertical + horizontal guidelines.
Static kinds: inset frames (`inset_frame`, `safe_area`), flex columns
(`columns`), weighted splits (`split_columns`/`split_rows`), fixed grids
(`apply_fixed_grid`), arbitrary 2-D cells (`subdivide_grid`). Dynamic kinds
are scripts that emit guidelines: `FlowScaffold` (greedy wrap → per-row /
per-item guidelines), `MasonryScaffold` (shortest-column), `StaggeredScaffold`
(column spans). One edge can stay fixed while the opposite tracks a flex
guideline, giving responsive behavior with stable margins in a single step.

**Layering + priority.** Multiple scaffolds layer on one layout and any
element may combine guidelines from several. On name conflicts the higher
`priority` scaffold wins (`ScaffoldSet.merge`) — the spec's conflict rule,
with no solver in the common case.

**Element boxes as guidelines.** Once placed, an element's edges, center lines
and baseline become named guidelines (`id.left/right/centerX/top/.../baseline`)
that other elements pin to — chat bubbles stack, sidenotes anchor to a text
baseline — without rigid hierarchy (`ElementRegistry`).

**Boxes + paint (opt-in).** `NBox` binds four guidelines to a paintable box
with padding. Guidelines stay invisible by default; only lit ones are drawn
(`ScaffoldPainter` / the web canvases), and styled areas (background, corner
radius, edge strokes) are the fusion the spec describes — layout math never
depends on paint.

**Device convention.** The engine never names devices. `Device.pick(viewport,
safe)` maps a viewport rect + safe insets to a profile (phone 4 cols / tablet
8 / desktop 12, with insets and a max content width), a derived orientation
(`w < h` → portrait) and a size class. Breakpoints swap scaffold *sets* while
guideline names stay stable, so children never know the layout changed. Images
use the aspect-box rule (`measureImage` clamps to column width, scales height
by ratio) — fed in like text measurement.


Yes — the AI’s list is fair and useful. Some of it we have already covered at the concept level; a larger part is still open. Here is a clear status check against the system we have been designing.

### What we have already addressed (conceptually)

- **Constraints and priorities**  
  Scaffold priority (higher integer wins) is defined. Same-priority over-constraints fall to a solver. We have not yet specified minimum / preferred / maximum sizes, aspect ratios, or whether an individual guideline is hard or soft.

- **Measurement and reflow**  
  Dynamic scaffolds (Flow, Masonry, etc.) are defined to measure children first, then emit guidelines. Text measurement is explicitly called out as an input. We have not defined multi-pass reflow rules or how the engine prevents repeated remeasurement.

- **Responsive behavior**  
  Strongly covered: flex-ratio guidelines, ContentArea insets, mixing fixed and flex scaffolds, and container-driven (not just device-driven) sizing.

- **Coordinate spaces and nesting**  
  Partially covered: element bounding boxes become guidelines, multiple scaffolds can be layered, and ContentArea is distinct from OS safe-area insets. Nested composition and local-to-viewport transforms are implied but not fully specified.

### What remains genuinely open

- Overflow and insufficient space (clip, scroll, wrap, shrink, expand, overlap)
- Dependencies and cycles (ordering, change propagation, missing references, cycle reporting)
- Alignment and reading direction (baseline from measured text, vertical alignment, RTL, vertical writing modes)
- Lifecycle and ownership (dirty tracking, what is regenerated each pass, validity of returned boxes, ownership of guidelines)
- Rendering and interaction boundaries (layout rect vs painted bounds vs hit target vs focus/accessibility order)
- Precision and determinism (fractional pixels, shared-edge rounding, tie-breaking, identical inputs → identical output)

### Scope decision

The design we have been building is still a **guideline-based geometry engine** that owns positioning and the generation of named guidelines (including those produced by dynamic scaffolds).  

It does **not** yet own the full set of responsibilities of a complete layout framework (measurement protocol, invalidation, overflow policy, interaction, accessibility, etc.).

That is a deliberate and workable choice, provided the contract is stated clearly:

> The engine promises to resolve a set of guideline attachments into concrete geometry.  
> Callers (or higher-level containers) are responsible for measurement, overflow decisions, cycle avoidance, and interaction semantics.

If the goal stays “one clean positioning primitive that can express every common layout pattern,” then the open items above can remain caller responsibilities or thin policies layered on top.  

If the goal expands to “a full layout framework that Godot controls can rely on without extra work,” then each of those open items needs an explicit rule before more scaffold types are added.

Would you like me to draft a short “Engine Contract & Open Policies” section that records the current scope and the recommended minimal rules for the open items, so the document stays honest about what is defined versus what is still deferred?


## Repo layout

```
nct-softwaredev-guidelinebasedlayouts.txt   the spec — read first
godot/          GDScript port (engine + layout-only demo project)
web/            TypeScript port (src/nct-engine.ts → nct-engine.js) + demos
```

Both ports implement the same verified contract: `inset_frame(32)` on
`1000×800` yields `(32, 32, 936, 736)` (asserted live in the Godot demo scene
and in every web demo run).

## Godot port (`godot/`)

Ten dependency-free scripts, no global class names, relative `preload`s plus
`new()` self-construction — so the folder works unmodified under **any**
project root (runtime `load()` is root-relative in Godot, so the engine never
uses it for its own files):

`guideline.gd` · `scaffold.gd` · `scaffold_set.gd` · `element_registry.gd` ·
`nbox.gd` · `flow_scaffold.gd` · `masonry_scaffold.gd` ·
`staggered_scaffold.gd` · `device_profile.gd` · `layout_container.gd`

`project.godot` and `layout_demo.tscn` provide a standalone layout demo.
The optional Control painter lives at `../nct-controls/scaffold_painter.gd`. See `godot/README.md`.

## Web port (`web/`)

`src/nct-engine.ts` (`NCT` namespace) compiles to `nct-engine.js`, a classic
script with no imports/exports — tracked on purpose so the demos run from
`file://` with no build step:

```sh
node_modules/.bin/tsc web/src/nct-engine.ts --ignoreConfig --outDir web \
  --target es2020 --module es2020 --strict --sourceMap false
```

Open `web/index.html` for the hub: static scaffolds, flow/wrap, masonry,
staggered grid, engine core, responsive resize (320→1200 sweep), text layout
accuracy, and a full-viewport newspaper (masthead, aspect-box images, pull
quote, pinned sidenote) across simulated phone/tablet/desktop viewports in
both orientations. Every page runs the engine live on canvas and reports
PASS/FAIL per check; the responsive and text pages re-prove their invariants
at every width and type scale.

## Implemented geometry contract

Guidelines resolve against the supplied parent rectangle in its coordinate space.
Dynamic scaffolds consume caller-measured sizes and regenerate their `itemN`,
`rowN`, and `colN` lines each pass; boxes returned by a previous pass must be
discarded. Flow leaves oversized items overflowing; masonry assumes input sizes
represent aspect ratios. Callers own measurement, reflow, host clipping and scrolling, invalidation,
interaction, and accessibility. LayoutContainer optionally orders its own attachments. Geometry is floating
point; rendering and pixel rounding are caller responsibilities.

Scaffold merging chooses the highest priority per axis and name; ties keep the
first scaffold. The proposed equal-priority constraint solver is **not yet
implemented**. This is a geometry kernel, not a complete constraint or layout
framework. Min/preferred/max sizing, dependency-cycle diagnostics, alignment
policies, writing directions, and hard/soft constraints remain open.

Run regression checks with `node tests/web-test.cjs` and, from this directory,
`godot --headless --path godot --script res://regression_test.gd`.

## Scaffold demo coverage

| Specification concept | Web demo | Godot layout demo |
| --- | --- | --- |
| Inset frame and fixed grid | Static scaffolds | Inset + fixed grid |
| Fractional columns and weighted splits | Static scaffolds | Flex + weighted split |
| Local two-dimensional subdivision | Static scaffolds | Nested 4 × 2 grid |
| Custom lines and layered scaffolds | Static scaffolds; engine core | Priority check; inset and grid showcase |
| Flow, masonry and staggered spans | Individual dynamic scaffold demos | Flow, masonry and staggered panels |
| Element box guidelines and baseline | Engine core; text | Registry check |
| Responsive content area | Responsive; newspaper | Device profile checks |

Demos show the currently implemented geometry, not the entire aspirational
specification. A same-priority solver, automatic dependency tracking outside LayoutContainer, automatic text measurement and inline shaping protocol, scaffold
states/actions, and occupancy-based staggered placement remain unimplemented.
The staggered demo uses row-based placement with column spans. Text examples
perform measurement and line breaking in demo code; they are not an engine
measurement API or an InlineFlowScaffold.

The element registry accepts an optional measured baseline offset (fourth
argument in web, fifth in Godot); without one it uses the box center. Existing
callers can still explicitly pass a baseline fraction.

## LayoutContainer

`LayoutContainer` (`godot/layout_container.gd`, `NCT.LayoutContainer` on the
web) positions caller-sized boxes from element edge attachments. `add(id, rect,
attachments)` accepts attachments with `edge`, `target`, `target_edge`, and an
optional `offset`. Coordinates are in the same space as the container bounds.
Attachments may refer to another element edge or to a named resolved guideline
(`set_guidelines(scaffold.resolve(parent))`). Opposite edges stretch the box;
a center and an edge can also determine its size. Attachments accept `priority`
(default 0) and `hard` (default false). Hard attachments rank first, then higher
priority, then earlier declaration. The strongest two independent positions
choose geometry; unmet soft attachments emit warnings, while unmet hard
attachments abort the pass. Optional sizing uses `min_x`, `preferred_x`,
`max_x` and their `_y` counterparts. Minimum and maximum are hard bounds;
preferred size applies when two attachments do not determine size. Invalid
bounds abort the pass. Missing references and invalid edge pairs are ignored
with warnings. This is deterministic per-element, per-axis conflict resolution,
not a general solver; all values should be finite except an unbounded maximum.

`layout()` returns ordered boxes, warnings, the union of child boxes as
`content_bounds`, and overflow metadata. `clip` returns a `clip_rect`; the host
must apply it. `overlap` and `scroll` return no clip rectangle; a scroll host
must provide its own viewport and use the content rectangle's origin and size.
Other policies, including `shrink`, `expand`, and `wrap`, warn and fall back to
`clip`. A dependency cycle aborts the entire pass, returning cyclic and blocked
IDs without any boxes or cached previous result. Empty content has zero size at
the container origin. The container does not measure, render, scroll, invalidate
or cache, and does not implement a general constraint solver.

## Experimental linear equality groups

`NCT.LinearGroup.solve(variables, equations)` and Godot's
`linear_group.gd` expose an explicit, independent equality-solving primitive.
`variables` maps names to initial values. Each equation has a `terms` map of
variable names to coefficients and a `constant`; it represents
`sum(coefficient * variable) = constant`. Equations are hard by default.
For example, `{terms: {a_width: 1, b_width: -1}, constant: 0}` makes two
width variables equal. Callers decide how variables map to element geometry.

Inconsistent hard equations return `code: infeasible`; unknown variables and
invalid numeric inputs return `code: invalid_input`. Soft equations
(`hard: false`) are considered by descending `priority`, then declaration
order, and accepted only if they can be satisfied exactly alongside accepted
equations. Rejected soft equation indices are reported. This is lexicographic
acceptance, not least-squares error minimization. When equations leave degrees
of freedom, the solver reports `underconstrained` and attempts to preserve each
initial value in sorted variable-name order. Gaussian elimination uses an
absolute tolerance of 1e-9 and is intended for small, well-scaled systems.

This primitive is **not yet a container solve mode**. It does not translate
attachments to equations, enforce min/max inequalities, derive element boxes,
handle numerical instability diagnostics, or participate in dependency ordering.
`LayoutContainer` still rejects cycles. Do not treat this as a general-purpose
constraint solver or a complete implementation of Level 2.

## Host orchestration

`godot/layout_host.gd` and `NCT.LayoutHost` provide a lightweight host pass.
A host owns measured children and nested hosts. Available size is a dictionary
or object `{width, height}`; either axis is `null` when unconstrained. A child
measurement callback accepts that proposal and returns `{size, baseline}`
(`size` is a Godot `Vector2` or web `{x,y}`; baseline may be null). The
caller-provided placement callback accepts available size and measurements and
returns `size`, `content_bounds`, and optionally `viewport`, `next_available`,
and application-specific box data. A per-child `next_available` proposal asks
for another pass. The final result reports `converged` and a diagnostic when
the configurable pass limit is reached; its boxes are from the last completed
pass, not the unmeasured next proposal.

The host caches its result until the available size changes or `mark_dirty()`
is called. Changes to text, font, visibility, placement parameters, overflow,
or safe insets are the caller's responsibility to mark dirty. Nested hosts
propagate dirty state to their parent; placement determines child allocation and
returns nested positioning data as needed. Nested results are available under
`nested`, in each child host's own coordinate space.

For `clip` and `scroll`, the host compares content bounds with the viewport and
returns `overflows`, `clip_rect`, and (for scroll) `scroll_bounds`, including
negative origins. The optional adapters apply those instructions: Godot uses
`../nct-controls/layout_host_view.gd`; the browser uses
`web/layout-host-view.js`. Both require the placement callback to return a
`boxes` map keyed by registered child ID. Registering children moves them into
the adapter's content layer. The Godot view positions its viewport from
`clip_rect`; the web adapter sizes an existing viewport whose placement is owned
by the surrounding document. Views preserve their scroll position across layout applications in host
coordinates. `save_position()` returns that position and `restore_position()`
restores it, subject to the platform's scroll-range clamping. On the first
application the original viewport position is used. Nested
hosts require a separate view for each viewport. Text measurement remains the
caller's responsibility. The browser demo is `web/demo-host-view.html`.

## Reusable layout templates

`godot/layout_template.gd` and `NCT.LayoutTemplate` define renderer-independent
layout templates. A definition takes two caller-provided callbacks: `measure`
receives instance data and `{width, height}` (null means unconstrained) and
returns a size and optional baseline; `build` receives the allocated rectangle
and data and returns a scaffold plus slot definitions. Each slot names four
scaffold guidelines and may include a `tag`, `binding`, data override, and a
nested template. Instances return concrete rectangles and slot records; tags
and bindings are metadata for a renderer, which owns text, images, controls,
accessibility and interaction.

```js
const card = new NCT.LayoutTemplate(
  (data, available) => ({size: {x: available.width, y: data.height}}),
  () => ({
    scaffold: NCT.Scaffold.inset_frame('Card', 8),
    slots: [{id:'title', left:'left', right:'right', top:'top', bottom:'bottom',
             tag:'text', binding:'title'}]
  })
);
const result = card.repeat_flow({x:0, y:0, w:320, h:600}, [
  {id:'article-1', data:{title:'Hello', height:80}}
], 150, 10, 10);
// result.instances[0].slots[0] has id "article-1/title" and a concrete rect.
```

`repeat_flow` measures instances at the supplied proposed item width and uses
the returned sizes in a flow scaffold. `repeat_tree` accepts nodes containing
`id`, `data`, optional `children`, and optional `expanded` (default true). It
measures each visible node with the available width after indentation; output
includes scoped paths and depth. Collapsed descendants are not measured or
placed. IDs must be nonempty and cannot contain `/`; duplicate sibling IDs and
colliding tree slot paths are errors. Godot reports `{ok:false, error}`; the web
port throws. Reordering preserves paths when IDs and ancestry stay the same.
Both nesting and tree depth are limited to 32.

These functions generate geometry; they do not retain or automatically reuse
instance controls, bind content, virtualize trees, or remeasure themselves when
content changes. The host must invoke them again when inputs change, use their
stable paths to reconcile rendered children, and schedule any bounded
remeasurement required by content. Template and tree callbacks should be pure
for identical inputs.

## Baselines and measured text lines

`BaselineGrid.make(parent, interval, origin, prefix)` in the web port and
`baseline_grid.gd` in Godot generate horizontal guidelines at
`parent.y + origin + n * interval`, limited to the parent height. `snap` is an
optional unbounded nearest-line calculation; half intervals round toward positive
infinity. Snapping does not reserve space or prevent clipping.

`FlowScaffold.layout_children(parent, sizes, baselines, "baseline")` aligns
items by caller-supplied baseline offsets measured from each box's top. A null
or missing baseline uses half the box height. Offsets must be within the box.
Rows expose `rowN.baseline`; their height includes the greatest ascent and
descent, so mixed sizes do not overlap. The default cross-axis mode remains
`top`, preserving existing callers.

`TextLineScaffold` (`text_line_scaffold.gd` in Godot) builds greedy lines from
caller-shaped, measured fragments `{size, baseline}`. Its `layout_fragments`
returns boxes bound to ordinary item guidelines and exposes `lineN.left`,
`right`, `top`, `bottom`, and `baseline`. Each fragment boundary is treated as
a legal break; combine unbreakable material into one fragment. A fragment wider
than the available line is placed without shrinking. `gap` applies between
fragments and `line_gap` between lines. Callers provide shaping, legal break
opportunities, font fallback, bidirectional ordering and text measurement;
this scaffold is not a Unicode line-breaking or text-shaping engine. It must be
rerun when measurements or available width change.

### Host shrink and expand

In addition to `clip` and `scroll`, `LayoutHost` accepts `shrink` and `expand`.
For `expand`, the host returns the union of the viewport and content as its
viewport and preferred size, including a negative origin. A parent must honor
that preferred size for the expansion to be visible; a platform view alone
cannot force its parent to allocate space.

For `shrink`, set `shrink_callback` to a callback taking `(available,
measurements, placement)` and returning a map of child IDs to new available
sizes. The host calls it when content overflows and remeasures under those
proposals, subject to the pass limit. The callback and measurement functions
must enforce the application's minimum sizes and choose which children may
shrink. If no policy is provided or content still does not fit, the result
reports a diagnostic and the view clips the remaining overflow. This is not a
general constraint solver. Changes to callbacks or policies require
`mark_dirty()`. `LayoutContainer` is a separate geometry-only API and still
treats shrink and expand as unsupported.

## View transforms and wireframes

Viewport adapter results may include `container_transform` and `transforms`
(the latter maps element IDs to transforms). Godot uses `Transform2D`; web
uses CSS-style affine arrays `[a,b,c,d,tx,ty]`. Matrices are expressed in the
host layout coordinate space and compose as container × element. Layout and
scroll extents remain axis-aligned and unchanged; scroll save/restore remains
in the untransformed host coordinate space. Provide already-composed ancestor
matrices when using nested adapters. The transform origin helpers in
`visual_transform.gd` and `NCTVisualTransform` generate matrices around a local
point with scale, shear, then rotation.

Provide `guidelines` as `{from,to}` endpoint pairs in host coordinates. Set
`show_wireframe` on the Godot view before applying a layout, or call
`set_wireframe(true)` on the browser view. The preview uses transformed box
corners and guideline endpoints; it does not draw visual AABBs. Adapter
`hit_test(id, host_point)` returns a hit and diagnostic for singular matrices.
This is an explicit host-coordinate query; callers still own event dispatch.

## Independent box hierarchy

`web/box-hierarchy.js` and `godot/box_hierarchy.gd` provide a reusable
box hierarchy with optional externally owned component IDs, single-attachment
checks, reparenting, and cycle prevention. The web version can serialize and
restore its hierarchy; Godot currently exposes a snapshot but not restoration.
This model is not yet integrated with the builder's saved canvas tree or its
scaffold placement: the builder still creates a box alongside each item. Empty
boxes and separate component attachment are not yet available in its UI.

### Fractional source anchors and authoring helpers

Attachments may specify `source_fraction`, a finite number measured along their
source axis: `0` is the left/top, `0.5` the center, and `1` the right/bottom.
Values outside that interval describe points outside the box. The existing
`edge` still selects the axis; when `source_fraction` is present it overrides
that edge's usual position. Without it, existing attachment behavior is unchanged.
An invalid fraction is ignored with a warning. The normal sizing, priority,
cycle and hard/soft constraint rules apply.

The optional `web/authoring-conveniences.js` (`NCTAuthoring`) and
`godot/authoring_conveniences.gd` turn a two-dimensional source point and a
pair of guideline names into ordinary axis attachments. For example:

```js
const anchors = NCTAuthoring.pointToGuidelines(
  {x: 1/3, y: 2/3}, {x: 'verticalLine', y: 'horizontalLine'},
  {hard: true, offset: {x: 0, y: 0}});
container.add('box', {x: 0, y: 0, w: 90, h: 60}, anchors);
```

Two point attachments with distinct fractions on an axis can also determine
the box's size. Guideline positions must be resolved again and the container
laid out again when the target geometry changes. These helpers do not add a
GUI-builder interaction; existing builder edge links retain their own rules.
