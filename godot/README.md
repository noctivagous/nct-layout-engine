# nct-layout-engine

Generic guideline/scaffold layout engine for Godot 4 projects. Drop this
directory into any project and preload what you need. No dependencies
outside these files.

Port of the `nctlayoutengine` JavaScript prototype (see its
`WEB-BROWSER-USE.md` for the design rationale). Implements
`nct-softwaredev-guidelinebasedlayouts.txt`: one engine, guidelines +
scaffolds, every classic layout expressed as attachments to named lines.

## Files

* `guideline.gd` — 1D position (vertical line is an x, horizontal is a y).
  One spec per line: `by_pt`, `from_max_by_pt`, `by_frac`,
  `from_max_by_frac`. `resolve()` is pure math; `request_shift()`
  negotiates content-driven growth.
* `scaffold.gd` — named v/h guideline sets plus presets (`inset_frame`,
  `safe_area`, `columns`, weighted `split_columns`/`split_rows`,
  `subdivide_grid`, `apply_fixed_grid`, `priority`). `layout_box()`
  returns the outer rect. Styling is opt-in and lives with the painter.
* `scaffold_set.gd` — layered scaffolds: same line name resolves to the
  highest-`priority` scaffold. `merge()` / `resolve_layered()`.
* `element_registry.gd` — element bounding boxes as guidelines:
  `register_box(id, rect, parent)` emits `id.left/right/centerX/top/...`.
* `nbox.gd` — paintable box bound to 4 guidelines of one scaffold.
* `flow_scaffold.gd` — greedy flow/wrap pre-pass. Feed measured child
  sizes in, get one `NBox` per child plus `content_height` out.
* `masonry_scaffold.gd` — variable-height columns, shortest-column
  placement, same per-child guideline output.
* `staggered_scaffold.gd` — grid with per-child column spans.
* `scaffold_painter.gd` — opt-in Control that paints a scaffold's box
  style + lit edge guidelines. Layout math stays in `scaffold.gd`.

## Use

```gdscript
const Scaffold = preload("res://nct-layout-engine/godot/scaffold.gd")

var frame = Scaffold.inset_frame("ContentArea", 32.0)
var r: Rect2 = frame.layout_box(Rect2(Vector2.ZERO, size))
```

Verified contract: `inset_frame(32)` on `1000x800` yields
`(32, 32, 936, 736)`.

## Notes

* Relative `preload`/`extends` plus `new()` self-construction only —
  no global class names and no `res://` paths, so the folder works
  unmodified under any project root, including ones never opened in
  the editor. (Runtime `load()` is root-relative in Godot, so the engine
  never uses it for its own files.)
* `project.godot` + `layout_demo.tscn` make this folder its own
  layout-only project: open it directly to run the engine proofs
  without the controls gallery.
* Text measurement is the caller's job: measure with `Font` /
  `TextParagraph` / `TextServer` and feed sizes into `FlowScaffold`.
