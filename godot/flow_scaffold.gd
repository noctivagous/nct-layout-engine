extends "scaffold.gd"
## Greedy flow/wrap pre-pass. Emits row/item guidelines, one NBox per child.
## Mirrors nctlayoutengine/FlowScaffold.js. Child sizes come from the
## text/font engine ( measure(proposed_width) -> size ), not from here.

const FlowNBox = preload("nbox.gd")

var gutter: float = 0.0
var row_gap: float = 0.0
var align: String = "left"
var content_height: float = 0.0


static func make_flow(p_name: String, p_gutter: float = 0.0, p_row_gap: float = 0.0, p_align: String = "left"):
	var s = new()
	s.name = p_name
	s.gutter = p_gutter
	s.row_gap = p_row_gap
	s.align = p_align
	return s


## child_sizes: Array[Vector2]. Returns Array of NBox-likes.
func layout_children(parent_rect: Rect2, child_sizes: Array, baselines: Array = [], cross_align: String = "top") -> Array:
	content_height = 0.0
	var generated_v := RegEx.create_from_string("^(item|col|row)[0-9]+\\.")
	var generated_h := RegEx.create_from_string("^(item|row)[0-9]+\\.")
	for key in v.keys():
		if generated_v.search(str(key)):
			v.erase(key)
	for key in h.keys():
		if generated_h.search(str(key)):
			h.erase(key)
	var boxes: Array = []
	if child_sizes.is_empty():
		return boxes
	if cross_align not in ["top", "baseline"]:
		push_error("cross_align must be top or baseline")
		return boxes
	for k in range(mini(baselines.size(), child_sizes.size())):
		if baselines[k] != null and (not is_finite(float(baselines[k])) or float(baselines[k]) < 0.0 or float(baselines[k]) > child_sizes[k].y):
			push_error("baseline must be between zero and child height")
			return boxes
	var avail := parent_rect.size.x
	var rows: Array = []
	var row: Array = []
	var row_w := 0.0
	for index in range(child_sizes.size()):
		var sz: Vector2 = child_sizes[index]
		if not row.is_empty() and row_w + gutter + sz.x > avail:
			rows.append(row)
			row = []
			row_w = 0.0
		row.append({"size": sz, "index": index})
		row_w += (gutter if row.size() > 1 else 0.0) + sz.x
	if not row.is_empty():
		rows.append(row)
	var y := parent_rect.position.y
	for i in range(rows.size()):
		var members: Array = rows[i]
		var row_h := 0.0
		var total_w := 0.0
		var ascent := 0.0
		var descent := 0.0
		for m in members:
			var sz: Vector2 = m.size
			var base: float = float(baselines[m.index]) if m.index < baselines.size() and baselines[m.index] != null else sz.y / 2.0
			ascent = maxf(ascent, base)
			descent = maxf(descent, sz.y - base)
			row_h = maxf(row_h, sz.y)
			total_w += sz.x
		if cross_align == "baseline":
			row_h = ascent + descent
		total_w += gutter * float(maxi(members.size() - 1, 0))
		var x := parent_rect.position.x
		if align == "center":
			x += (avail - total_w) / 2.0
		elif align == "right":
			x += avail - total_w
		add_v("row%d.left" % i, {"by_pt": x - parent_rect.position.x})
		add_v("row%d.right" % i, {"by_pt": x - parent_rect.position.x + total_w})
		add_h("row%d.top" % i, {"by_pt": y - parent_rect.position.y})
		add_h("row%d.bottom" % i, {"by_pt": y - parent_rect.position.y + row_h})
		if cross_align == "baseline":
			add_h("row%d.baseline" % i, {"by_pt": y - parent_rect.position.y + ascent})
		for m in members:
			var sz: Vector2 = m.size
			var base: float = float(baselines[m.index]) if m.index < baselines.size() and baselines[m.index] != null else sz.y / 2.0
			var item_y := y + ascent - base if cross_align == "baseline" else y
			var k := boxes.size()
			add_v("item%d.left" % k, {"by_pt": x - parent_rect.position.x})
			add_v("item%d.right" % k, {"by_pt": x - parent_rect.position.x + sz.x})
			add_h("item%d.top" % k, {"by_pt": item_y - parent_rect.position.y})
			add_h("item%d.bottom" % k, {"by_pt": item_y - parent_rect.position.y + sz.y})
			boxes.append(FlowNBox.make(self, "item%d.left" % k, "item%d.right" % k, "item%d.top" % k, "item%d.bottom" % k))
			x += sz.x + gutter
		y += row_h + row_gap
	content_height = y - parent_rect.position.y - row_gap
	return boxes
