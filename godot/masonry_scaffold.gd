extends "scaffold.gd"
## MasonryScaffold: variable-height columns.
## Creates N vertical column guidelines, places each child in the currently
## shortest column, and emits per-child guidelines bound to column edges.
## Children end up on ordinary named guidelines; no extra engine is involved.

const MasonryNBox = preload("nbox.gd")

var column_count: int = 3
var gutter: float = 8.0
var row_gap: float = 8.0
var content_height: float = 0.0


static func make_masonry(p_name: String, p_columns: int = 3, p_gutter: float = 8.0, p_row_gap: float = 8.0):
	var s = new()
	s.name = p_name
	s.column_count = maxi(p_columns, 1)
	s.gutter = p_gutter
	s.row_gap = p_row_gap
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
	if child_sizes.is_empty() or column_count <= 0:
		return boxes
	var avail := parent_rect.size.x
	var col_w := maxf(0.0, (avail - gutter * float(column_count - 1)) / float(column_count))
	for c in range(column_count):
		add_v("col%d.left" % c, {"by_pt": float(c) * (col_w + gutter)})
		add_v("col%d.right" % c, {"by_pt": float(c) * (col_w + gutter) + col_w})
	var next_y: Array = []
	for c in range(column_count):
		next_y.append(0.0)
	for k in range(child_sizes.size()):
		var sz: Vector2 = child_sizes[k]
		var best := 0
		for c in range(column_count):
			if float(next_y[c]) < float(next_y[best]):
				best = c
		var scale := 1.0
		if sz.x > 0.0:
			scale = col_w / sz.x
		var hh: float = sz.y * scale
		var y: float = next_y[best]
		var x: float = float(best) * (col_w + gutter)
		add_v("item%d.left" % k, {"by_pt": x})
		add_v("item%d.right" % k, {"by_pt": x + col_w})
		add_h("item%d.top" % k, {"by_pt": y})
		add_h("item%d.bottom" % k, {"by_pt": y + hh})
		boxes.append(MasonryNBox.make(self, "item%d.left" % k, "item%d.right" % k, "item%d.top" % k, "item%d.bottom" % k))
		next_y[best] = y + hh + row_gap
	var tallest := 0.0
	for c in range(column_count):
		tallest = maxf(tallest, float(next_y[c]))
	content_height = maxf(0.0, tallest - row_gap)
	return boxes
