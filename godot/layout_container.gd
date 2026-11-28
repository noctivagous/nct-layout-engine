extends RefCounted
## Geometry container. Attachments position an edge or fractional point on a guideline or edge.
## Coordinates are in the same space as bounds. The host applies clip_rect.

var bounds: Rect2
var overflow: String
var items: Array = []
var guidelines: Dictionary = {"v": {}, "h": {}}


static func create(p_bounds: Rect2, p_overflow: String = "clip"):
	var container = new()
	container.bounds = p_bounds
	container.overflow = p_overflow
	return container


func add(id: String, rect: Rect2, attachments: Array = [], sizing: Dictionary = {}):
	items.append({"id": id, "rect": rect, "attachments": attachments.duplicate(true), "sizing": sizing.duplicate(true)})
	return self


func set_guidelines(resolved: Dictionary):
	guidelines = resolved.duplicate(true)
	return self


static func edge_value(rect: Rect2, edge: String) -> float:
	match edge:
		"left": return rect.position.x
		"right": return rect.end.x
		"centerX": return rect.get_center().x
		"top": return rect.position.y
		"bottom": return rect.end.y
		"centerY": return rect.get_center().y
	return 0.0


static func reaches(start: String, current: String, deps: Dictionary, seen: Dictionary) -> bool:
	for dependency in deps[current]:
		if dependency == start:
			return true
		if not seen.has(dependency):
			seen[dependency] = true
			if reaches(start, dependency, deps, seen):
				return true
	return false


func layout() -> Dictionary:
	var warnings: Array = []
	var policy := overflow
	if policy not in ["clip", "overlap", "scroll"]:
		warnings.append("Unsupported overflow policy '%s'; using clip" % policy)
		policy = "clip"
	var by_id := {}
	for item in items:
		var id: String = item["id"]
		if id.is_empty() or by_id.has(id):
			return {"ok": false, "error": "Duplicate or empty element id: %s" % id, "warnings": warnings}
		by_id[id] = item
	var deps := {}
	var valid := {}
	var vertical := ["left", "right", "centerX"]
	var horizontal := ["top", "bottom", "centerY"]
	for item in items:
		var id: String = item["id"]
		deps[id] = []
		valid[id] = []
		for a in item["attachments"]:
			var target := str(a.get("target", ""))
			var edge := str(a.get("edge", ""))
			var target_edge := str(a.get("target_edge", ""))
			var line := str(a.get("guideline", ""))
			var axis := "v" if edge in vertical else "h"
			if edge not in vertical and edge not in horizontal:
				warnings.append("%s: invalid edge %s" % [id, edge])
				continue
			if a.has("source_fraction") and (typeof(a["source_fraction"]) not in [TYPE_INT, TYPE_FLOAT] or not is_finite(float(a["source_fraction"]))):
				warnings.append("%s: invalid source fraction" % id)
				continue
			if line != "":
				if not guidelines.get(axis, {}).has(line):
					warnings.append("%s: missing guideline %s" % [id, line])
					continue
			elif not by_id.has(target):
				warnings.append("%s: missing reference %s" % [id, target])
				continue
			elif not ((edge in vertical and target_edge in vertical) or (edge in horizontal and target_edge in horizontal)):
				warnings.append("%s: invalid or mismatched edges %s and %s" % [id, edge, target_edge])
				continue
			var entry: Dictionary = a.duplicate()
			entry["_order"] = valid[id].size()
			valid[id].append(entry)
			if line == "" and target not in deps[id]:
				deps[id].append(target)
	var order: Array = []
	var done := {}
	while order.size() < items.size():
		var progressed := false
		for item in items:
			var id: String = item["id"]
			if done.has(id):
				continue
			var ready := true
			for dependency in deps[id]:
				if not done.has(dependency):
					ready = false
					break
			if ready:
				done[id] = true
				order.append(id)
				progressed = true
		if not progressed:
			var blocked: Array = []
			for item in items:
				if not done.has(item["id"]):
					blocked.append(item["id"])
			var cyclic: Array = []
			for id in blocked:
				if reaches(id, id, deps, {id: true}):
					cyclic.append(id)
			return {"ok": false, "error": "Dependency cycle: %s" % ", ".join(cyclic), "cycle": cyclic, "blocked": blocked, "warnings": warnings}
	var boxes := {}
	for id in order:
		var rect: Rect2 = by_id[id]["rect"]
		var sizing: Dictionary = by_id[id]["sizing"]
		for axis in ["x", "y"]:
			var names: Array = vertical if axis == "x" else horizontal
			var minimum: float = float(sizing.get("min_" + axis, 0.0))
			var maximum: float = float(sizing.get("max_" + axis, INF))
			var original: float = rect.size.x if axis == "x" else rect.size.y
			var preferred: float = float(sizing.get("preferred_" + axis, original))
			if not is_finite(minimum) or minimum < 0 or is_nan(maximum) or maximum < minimum or not is_finite(preferred) or preferred < 0:
				return {"ok": false, "error": "%s: invalid %s sizing" % [id, axis], "warnings": warnings}
			var chosen: Array = []
			for a in valid[id]:
				if a["edge"] in names:
					chosen.append(a)
			chosen.sort_custom(func(a, b):
				if bool(a.get("hard", false)) != bool(b.get("hard", false)):
					return bool(a.get("hard", false))
				if float(a.get("priority", 0)) != float(b.get("priority", 0)):
					return float(a.get("priority", 0)) > float(b.get("priority", 0))
				return int(a["_order"]) < int(b["_order"]))
			var constraints: Array = []
			for a in chosen:
				var line := str(a.get("guideline", ""))
				var value: float = float(guidelines["v" if axis == "x" else "h"][line]) if line != "" else edge_value(boxes[a["target"]], a["target_edge"])
				value += float(a.get("offset", 0.0))
				var factor: float = float(a["source_fraction"]) if a.has("source_fraction") else (0.0 if a["edge"] == names[0] else (1.0 if a["edge"] == names[1] else 0.5))
				constraints.append({"value": value, "factor": factor, "hard": bool(a.get("hard", false))})
			var length: float = clampf(preferred, minimum, maximum)
			var origin: float = rect.position.x if axis == "x" else rect.position.y
			if not constraints.is_empty():
				var first: Dictionary = constraints[0]
				for c in constraints.slice(1):
					if c["factor"] != first["factor"]:
						length = clampf((c["value"] - first["value"]) / (c["factor"] - first["factor"]), minimum, maximum)
						break
				origin = first["value"] - first["factor"] * length
			for c in constraints:
				if not is_equal_approx(origin + c["factor"] * length, c["value"]):
					if c["hard"]:
						return {"ok": false, "error": "%s: unsatisfied hard %s attachment" % [id, axis], "warnings": warnings}
					warnings.append("%s: unsatisfied soft %s attachment" % [id, axis])
			if axis == "x":
				rect.position.x = origin
				rect.size.x = length
			else:
				rect.position.y = origin
				rect.size.y = length
		boxes[id] = rect
	var content := Rect2(bounds.position, Vector2.ZERO)
	if not items.is_empty():
		content = boxes[items[0]["id"]]
		for i in range(1, items.size()):
			content = content.merge(boxes[items[i]["id"]])
	return {"ok": true, "boxes": boxes, "order": order, "content_bounds": content,
		"overflow": policy, "clip_rect": bounds if policy == "clip" else null, "warnings": warnings}
