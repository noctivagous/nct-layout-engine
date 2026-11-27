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
`staggered_scaffold.gd` · `scaffold_painter.gd` · `device_profile.gd`

`project.godot` + `layout_demo.tscn` make the folder its own layout-only
project — open it directly to run the engine proofs (inset, columns, flow,
masonry, device pick, registry) without anything else. See `godot/README.md`.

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
