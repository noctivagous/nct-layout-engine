extends RefCounted
## Horizontal baseline guides at origin + n * interval in parent-local coordinates.
const Scaffold = preload("scaffold.gd")

static func make(parent: Rect2, interval: float, origin: float = 0.0, prefix: String = "baseline"):
	if not is_finite(interval) or interval <= 0.0 or not is_finite(origin):
		push_error("Baseline grid requires a positive finite interval and finite origin")
		return null
	var grid = Scaffold.create("BaselineGrid")
	var first := int(ceil((0.0 - origin) / interval))
	var last := int(floor((parent.size.y - origin) / interval))
	for i in range(first, last + 1):
		grid.add_h(prefix + str(i), {"by_pt": origin + float(i) * interval})
	return grid


## Pure, unbounded nearest-line snap. Half intervals round toward positive infinity.
static func snap(position: float, parent_min: float, interval: float, origin: float = 0.0) -> float:
	if not is_finite(position) or not is_finite(parent_min) or not is_finite(interval) or interval <= 0.0 or not is_finite(origin):
		push_error("Invalid baseline snap input")
		return NAN
	return parent_min + origin + floor((position - parent_min - origin) / interval + 0.5) * interval
