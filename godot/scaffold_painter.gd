extends Control
## Paints one scaffold's opt-in styles: box background / corner radius /
## border, plus edge strokes for guidelines flagged in `edge_style`.
## Guidelines stay invisible unless lit up here; layout math stays in scaffold.gd.

var scaffold = null
var parent_rect_override: Rect2 = Rect2()
var use_override: bool = false


func set_scaffold(s):
	scaffold = s
	queue_redraw()
	return self


func _draw():
	if scaffold == null or not scaffold.has_method("resolve"):
		return
	var parent_rect := get_rect()
	if use_override:
		parent_rect = parent_rect_override
	# Box background first.
	var box: Dictionary = scaffold.get("box_style")
	if box != null and not box.is_empty():
		var r: Rect2 = scaffold.call("layout_box", parent_rect)
		var local := Rect2(r.position - position, r.size)
		var bg: Color = box.get("background", Color(0, 0, 0, 0))
		var radius: float = float(box.get("corner_radius", 0.0))
		if bg.a > 0.0:
			if radius > 0.0:
				draw_rect(Rect2(local.position, local.size), bg, true)
				# Godot draw_rect has no radius; rounded look comes from the
				# corner stash drawn by controls themselves (kept simple here).
			else:
				draw_rect(local, bg, true)
		if box.has("border") and box["border"] is Color:
			draw_rect(local, box["border"], false, 1.0)
	# Edge strokes for lit guidelines.
	var edge = scaffold.get("edge_style")
	if edge is Dictionary and not (edge as Dictionary).is_empty():
		var r: Dictionary = scaffold.call("resolve", parent_rect)
		var col_any: Color = Color(0, 0, 0, 0)
		var has_any := false
		if edge.has("any") and edge["any"] is Color:
			col_any = edge["any"]
			has_any = true
		for side in ["left", "right", "top", "bottom"]:
			var col: Color = col_any
			if edge.has(side) and edge[side] is Color:
				col = edge[side]
			elif not has_any:
				continue
			if col.a <= 0.0:
				continue
			var e: Dictionary = scaffold.call("outer_edges")
			if side == "left" and (r["v"] as Dictionary).has(e["left"]):
				var x: float = (r["v"] as Dictionary)[e["left"]] - position.x
				draw_line(Vector2(x, 0), Vector2(x, size.y), col, 2.0)
			elif side == "right" and (r["v"] as Dictionary).has(e["right"]):
				var x2: float = (r["v"] as Dictionary)[e["right"]] - position.x
				draw_line(Vector2(x2, 0), Vector2(x2, size.y), col, 2.0)
			elif side == "top" and (r["h"] as Dictionary).has(e["top"]):
				var y: float = (r["h"] as Dictionary)[e["top"]] - position.y
				draw_line(Vector2(0, y), Vector2(size.x, y), col, 2.0)
			elif side == "bottom" and (r["h"] as Dictionary).has(e["bottom"]):
				var y2: float = (r["h"] as Dictionary)[e["bottom"]] - position.y
				draw_line(Vector2(0, y2), Vector2(size.x, y2), col, 2.0)
