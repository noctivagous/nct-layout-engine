extends RefCounted
## Named v/h guideline sets. Layout only; paint is done by the browser view.
## Mirrors nctlayoutengine/Scaffold.js resolve + layoutBox + presets.

const Guideline = preload("guideline.gd")

var name: String = ""
var v: Dictionary = {}
var h: Dictionary = {}
var edge_style: Variant = null
var box_style: Dictionary = {}
## Conflict-resolution priority: higher integer wins when merged. See scaffold_set.gd.
var priority: int = 0


static func create(p_name: String):
	var s = new()
	s.name = p_name
	return s


func add_v(line: String, p_spec: Dictionary, p_opts: Dictionary = {}):
	v[line] = Guideline.make("v", p_spec, p_opts)
	return self


func add_h(line: String, p_spec: Dictionary, p_opts: Dictionary = {}):
	h[line] = Guideline.make("h", p_spec, p_opts)
	return self


func set_edge_style(style: Variant):
	if style is Dictionary and (style.has("left") or style.has("right") or style.has("top") or style.has("bottom")):
		edge_style = (style as Dictionary).duplicate()
	else:
		edge_style = {"left": style, "right": style, "top": style, "bottom": style}
	return self


func set_box_style(style: Dictionary = {}):
	for k in style.keys():
		box_style[k] = style[k]
	return self


func set_priority(p: int):
	priority = p
	return self


## Weighted column split across the full width. weights empty -> equal.
## gutter_frac is a fraction of parent width between columns.
func split_columns(prefix: String, weights: Array, gutter_frac: float = 0.0):
	var total := 0.0
	for w in weights:
		total += float(w)
	if total <= 0.0:
		return self
	var gutter_total := gutter_frac * float(maxi(weights.size() - 1, 0))
	var x := 0.0
	for i in range(weights.size()):
		var frac: float = float(weights[i]) / total * (1.0 - gutter_total)
		add_v(prefix + "%d.left" % i, {"by_frac": x})
		x += frac
		add_v(prefix + "%d.right" % i, {"by_frac": x})
		x += gutter_frac
	return self


func split_rows(prefix: String, weights: Array, gutter_frac: float = 0.0):
	var total := 0.0
	for w in weights:
		total += float(w)
	if total <= 0.0:
		return self
	var gutter_total := gutter_frac * float(maxi(weights.size() - 1, 0))
	var y := 0.0
	for i in range(weights.size()):
		var frac: float = float(weights[i]) / total * (1.0 - gutter_total)
		add_h(prefix + "%d.top" % i, {"by_frac": y})
		y += frac
		add_h(prefix + "%d.bottom" % i, {"by_frac": y})
		y += gutter_frac
	return self


## Emit fixed-interval vertical lines for a known parent width.
## Call per layout pass; lines are plain by_pt guidelines.
func apply_fixed_grid(parent_rect: Rect2, interval_pt: float, prefix: String = "fixed"):
	if interval_pt <= 0.0 or not is_finite(interval_pt):
		push_error("interval must be positive and finite")
		return self
	var n := int(floor(parent_rect.size.x / interval_pt))
	for i in range(n + 1):
		add_v(prefix + "%d" % i, {"by_pt": float(i) * interval_pt})
	return self


## One-line responsive mini-grid: col/row cell guidelines with weights + gutter.
func subdivide_grid(prefix: String, cols: int, rows: int, col_weights: Array = [], row_weights: Array = [], gutter_frac: float = 0.0):
	var cw: Array = col_weights.duplicate() if not col_weights.is_empty() else []
	if cw.is_empty():
		for i in range(cols):
			cw.append(1.0)
	var rw: Array = row_weights.duplicate() if not row_weights.is_empty() else []
	if rw.is_empty():
		for i in range(rows):
			rw.append(1.0)
	split_columns(prefix + "col", cw, gutter_frac)
	split_rows(prefix + "row", rw, gutter_frac)
	return self


func resolve(parent_rect: Rect2) -> Dictionary:
	var rv := {}
	var rh := {}
	for k in v.keys():
		rv[k] = v[k].resolve(parent_rect.position.x, parent_rect.size.x)
	for k in h.keys():
		rh[k] = h[k].resolve(parent_rect.position.y, parent_rect.size.y)
	return {"v": rv, "h": rh}


func outer_edges() -> Dictionary:
	var vkeys := v.keys()
	var hkeys := h.keys()
	return {
		"left": "left" if v.has("left") else vkeys[0],
		"right": "right" if v.has("right") else vkeys[vkeys.size() - 1],
		"top": "top" if h.has("top") else hkeys[0],
		"bottom": "bottom" if h.has("bottom") else hkeys[hkeys.size() - 1],
	}


func layout_box(parent_rect: Rect2) -> Rect2:
	var r := resolve(parent_rect)
	var e := outer_edges()
	var x1: float = r["v"][e["left"]]
	var x2: float = r["v"][e["right"]]
	var y1: float = r["h"][e["top"]]
	var y2: float = r["h"][e["bottom"]]
	return Rect2(Vector2(minf(x1, x2), minf(y1, y2)), Vector2(absf(x2 - x1), absf(y2 - y1)))


static func inset_frame(p_name: String, inset_pt: float):
	return create(p_name) \
		.add_v("left", {"by_pt": inset_pt}) \
		.add_v("right", {"from_max_by_pt": inset_pt}) \
		.add_h("top", {"by_pt": inset_pt}) \
		.add_h("bottom", {"from_max_by_pt": inset_pt})


static func safe_area(inset_pt: float = 24.0):
	return inset_frame("SafeArea", inset_pt)


static func columns(p_name: String, count: int):
	var s = create(p_name)
	for i in range(count + 1):
		s.add_v("c%d" % i, {"by_frac": float(i) / float(count)})
	s.add_h("top", {"by_frac": 0.0}).add_h("bottom", {"by_frac": 1.0})
	return s
