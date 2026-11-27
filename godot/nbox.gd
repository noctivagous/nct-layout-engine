extends RefCounted
## Paintable box bound to 4 guidelines of one scaffold.

var scaffold
var edges: Dictionary = {}
var style: Dictionary = {"background": null, "corner_radius": 0.0, "border": null}
var z: int = 0
var padding: float = 0.0


static func make(p_scaffold, left: String, right: String, top: String, bottom: String, p_style: Dictionary = {}, p_z: int = 0, p_padding: float = 0.0):
	var b = new()
	if not p_scaffold.has_method("resolve"):
		push_error("NBox needs a scaffold with resolve()")
		return b
	for kind in [["left", p_scaffold.v, left], ["right", p_scaffold.v, right], ["top", p_scaffold.h, top], ["bottom", p_scaffold.h, bottom]]:
		if not (kind[1] as Dictionary).has(kind[2]):
			push_error("unknown guideline %s=%s" % [kind[0], kind[2]])
			return b
	b.scaffold = p_scaffold
	b.edges = {"left": left, "right": right, "top": top, "bottom": bottom}
	for k in p_style.keys():
		b.style[k] = p_style[k]
	b.z = p_z
	b.padding = p_padding
	return b


func layout(parent_rect: Rect2) -> Rect2:
	var r: Dictionary = scaffold.call("resolve", parent_rect)
	var x1: float = r["v"][edges["left"]]
	var x2: float = r["v"][edges["right"]]
	var y1: float = r["h"][edges["top"]]
	var y2: float = r["h"][edges["bottom"]]
	var pos := Vector2(minf(x1, x2) + padding, minf(y1, y2) + padding)
	var size := Vector2(maxf(0.0, absf(x2 - x1) - padding * 2.0), maxf(0.0, absf(y2 - y1) - padding * 2.0))
	return Rect2(pos, size)
