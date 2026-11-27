extends "scaffold.gd"
## StaggeredGridScaffold: grid with multi-column spans.
## `spans` holds a per-child column span (1..columns). Placement fills the
## first row run with room, then wraps, emitting per-child guidelines.

const StaggeredNBox = preload("nbox.gd")

var column_count: int = 4
var gutter: float = 8.0
var row_gap: float = 8.0
var content_height: float = 0.0


static func make_staggered(p_name: String, p_columns: int = 4, p_gutter: float = 8.0, p_row_gap: float = 8.0):
	var s = new()
	s.name = p_name
	s.column_count = maxi(p_columns, 1)
	s.gutter = p_gutter
	s.row_gap = p_row_gap
	return s


## child_sizes: Array[Vector2]; spans: Array[int] (same length, default 1).
func layout_children(parent_rect: Rect2, child_sizes: Array, spans: Array = []) -> Array:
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
	var col_w := maxf(0.0, (avail - gutter * float(column_count - 1)) / float(column_count))
	var y := 0.0
	var col := 0
	var row_h := 0.0
	for k in range(child_sizes.size()):
		var sz: Vector2 = child_sizes[k]
		var span := 1
		if k < spans.size():
			span = clampi(int(spans[k]), 1, column_count)
		if col + span > column_count:
			y += row_h + row_gap
			col = 0
			row_h = 0.0
		var w := col_w * float(span) + gutter * float(span - 1)
		var x := float(col) * (col_w + gutter)
		add_v("item%d.left" % k, {"by_pt": x})
		add_v("item%d.right" % k, {"by_pt": x + w})
		add_h("item%d.top" % k, {"by_pt": y})
		add_h("item%d.bottom" % k, {"by_pt": y + sz.y})
		boxes.append(StaggeredNBox.make(self, "item%d.left" % k, "item%d.right" % k, "item%d.top" % k, "item%d.bottom" % k))
		row_h = maxf(row_h, sz.y)
		col += span
		if col >= column_count:
			y += row_h + row_gap
			col = 0
			row_h = 0.0
	content_height = y + row_h - (row_gap if col == 0 else 0.0)
	return boxes
