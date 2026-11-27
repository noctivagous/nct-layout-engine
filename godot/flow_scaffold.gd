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
func layout_children(parent_rect: Rect2, child_sizes: Array) -> Array:
	content_height = 0.0
	var generated_v := RegEx.create_from_string("^(item|col)[0-9]+\\.")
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
	var avail := parent_rect.size.x
	var rows: Array = []
	var row: Array = []
	var row_w := 0.0
	for s in child_sizes:
		var sz: Vector2 = s
		if not row.is_empty() and row_w + gutter + sz.x > avail:
			rows.append(row)
			row = []
			row_w = 0.0
		row.append(sz)
		row_w += (gutter if row.size() > 1 else 0.0) + sz.x
	if not row.is_empty():
		rows.append(row)
	var y := parent_rect.position.y
	for i in range(rows.size()):
		var members: Array = rows[i]
		var row_h := 0.0
		var total_w := 0.0
		for m in members:
			var sz: Vector2 = m
			row_h = maxf(row_h, sz.y)
			total_w += sz.x
		total_w += gutter * float(maxi(members.size() - 1, 0))
		var x := parent_rect.position.x
		if align == "center":
			x += (avail - total_w) / 2.0
		elif align == "right":
			x += avail - total_w
		add_h("row%d.top" % i, {"by_pt": y - parent_rect.position.y})
		add_h("row%d.bottom" % i, {"by_pt": y - parent_rect.position.y + row_h})
		for m in members:
			var sz: Vector2 = m
			var k := boxes.size()
			add_v("item%d.left" % k, {"by_pt": x - parent_rect.position.x})
			add_v("item%d.right" % k, {"by_pt": x - parent_rect.position.x + sz.x})
			add_h("item%d.top" % k, {"by_pt": y - parent_rect.position.y})
			add_h("item%d.bottom" % k, {"by_pt": y - parent_rect.position.y + sz.y})
			boxes.append(FlowNBox.make(self, "item%d.left" % k, "item%d.right" % k, "item%d.top" % k, "item%d.bottom" % k))
			x += sz.x + gutter
		y += row_h + row_gap
	content_height = y - parent_rect.position.y - row_gap
	return boxes
