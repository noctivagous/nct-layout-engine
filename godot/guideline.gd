extends RefCounted
## 1D layout position. Vertical -> x, horizontal -> y.
## Spec holds exactly one of: by_pt, from_max_by_pt, by_frac, from_max_by_frac.

var axis: String = "v"
var spec: Dictionary = {}
var growable: bool = false
var max_shift: float = INF


static func make(p_axis: String, p_spec: Dictionary, p_opts: Dictionary = {}):
	var g = new()
	if p_axis != "v" and p_axis != "h":
		push_error("axis must be v|h")
		return g
	var keys := ["by_pt", "from_max_by_pt", "by_frac", "from_max_by_frac"]
	var used: Array = []
	for k in keys:
		if p_spec.has(k):
			used.append(k)
	if used.size() != 1:
		push_error("spec needs exactly one of by_pt|from_max_by_pt|by_frac|from_max_by_frac")
		return g
	g.axis = p_axis
	g.spec = p_spec.duplicate()
	g.growable = p_opts.get("growable", false)
	g.max_shift = p_opts.get("max_shift", INF)
	return g


func resolve(parent_min: float, parent_size: float) -> float:
	if spec.has("by_pt"):
		return parent_min + float(spec["by_pt"])
	if spec.has("from_max_by_pt"):
		return parent_min + parent_size - float(spec["from_max_by_pt"])
	if spec.has("by_frac"):
		return parent_min + parent_size * float(spec["by_frac"])
	return parent_min + parent_size * (1.0 - float(spec["from_max_by_frac"]))


## Content-driven negotiation. Mutates pt specs when growable.
func request_shift(delta_pt: float) -> Dictionary:
	if not growable:
		return {"accepted": false, "applied": 0.0, "clip": true}
	var applied: float = clampf(delta_pt, -max_shift, max_shift)
	if spec.has("by_pt"):
		spec["by_pt"] = float(spec["by_pt"]) + applied
	elif spec.has("from_max_by_pt"):
		spec["from_max_by_pt"] = float(spec["from_max_by_pt"]) - applied
	else:
		return {"accepted": false, "applied": 0.0, "clip": true}
	return {"accepted": true, "applied": applied, "clip": applied != delta_pt}
