extends RefCounted
## Host orchestration; measurement and placement are caller-provided Callables.
## Available sizes use null for an unconstrained axis.

var children: Array = []
var placement: Callable
var overflow := "clip"
var max_passes := 3
## Optional Callable(available, measurements, placement) -> next proposals.
var shrink_callback: Callable
var dirty := true
var _parent: WeakRef = null
var _cached = null
var _cached_available: Dictionary = {}


static func create(p_placement: Callable, p_overflow: String = "clip", p_max_passes: int = 3):
	var host = new()
	host.placement = p_placement
	host.overflow = p_overflow
	host.max_passes = maxi(1, p_max_passes)
	return host


func mark_dirty() -> void:
	dirty = true
	var owner = _parent.get_ref() if _parent != null else null
	if owner != null and not owner.dirty:
		owner.mark_dirty()


func add(id: String, measure: Callable):
	children.append({"id": id, "measure": measure})
	mark_dirty()
	return self


func add_host(id: String, child):
	if child == self or (child._parent != null and child._parent.get_ref() != null):
		push_error("Nested host must be unowned and distinct")
		return self
	var ancestor = self
	while ancestor != null:
		if ancestor == child:
			push_error("Nested hosts cannot form a cycle")
			return self
		ancestor = ancestor._parent.get_ref() if ancestor._parent != null else null
	child._parent = weakref(self)
	children.append({"id": id, "host": child})
	mark_dirty()
	return self


func layout(available: Dictionary) -> Dictionary:
	if not dirty and _cached != null and available == _cached_available:
		return _cached.duplicate(true)
	for axis in ["width", "height"]:
		if not available.has(axis) or (available[axis] != null and (not is_finite(float(available[axis])) or float(available[axis]) < 0.0)):
			return {"ok": false, "error": "Invalid available size"}
	var ids := {}
	for child in children:
		if str(child.id).is_empty() or ids.has(child.id):
			return {"ok": false, "error": "Duplicate or empty child id"}
		ids[child.id] = true
	var proposal: Dictionary = available.duplicate(true)
	var proposals := {}
	for child in children:
		proposals[child.id] = proposal.duplicate(true)
	var result := {}
	var diagnostics: Array = []
	var converged := false
	var nested_results := {}
	for pass_index in range(max_passes):
		var measurements := {}
		nested_results = {}
		for child in children:
			var measurement: Dictionary
			if child.has("host"):
				var nested: Dictionary = child.host.layout(proposals[child.id])
				if not nested.get("ok", false):
					return nested
				nested_results[child.id] = nested
				measurement = {"size": nested.size, "baseline": null}
				for d in nested.diagnostics:
					diagnostics.append("%s: %s" % [child.id, d])
			else:
				measurement = child.measure.call(proposals[child.id].duplicate(true))
			if not measurement.has("size") or not (measurement.size is Vector2) or not is_finite(measurement.size.x) or not is_finite(measurement.size.y) or measurement.size.x < 0 or measurement.size.y < 0:
				return {"ok": false, "error": "Invalid measurement for %s" % child.id}
			if measurement.get("baseline") != null and not is_finite(float(measurement.baseline)):
				return {"ok": false, "error": "Invalid baseline for %s" % child.id}
			measurements[child.id] = measurement
		result = placement.call(available.duplicate(true), measurements)
		if not (result is Dictionary) or not result.has("size") or not result.has("content_bounds"):
			return {"ok": false, "error": "Placement must return size and content_bounds"}
		var next: Dictionary = result.get("next_available", {}).duplicate(true)
		var current_view: Rect2 = result.get("viewport", Rect2(Vector2.ZERO, result.size))
		var current_content: Rect2 = result.content_bounds
		var exceeds := current_content.position.x < current_view.position.x or current_content.position.y < current_view.position.y or current_content.end.x > current_view.end.x or current_content.end.y > current_view.end.y
		if overflow == "shrink" and exceeds and shrink_callback.is_valid():
			var shrink_next: Dictionary = shrink_callback.call(available.duplicate(true), measurements, result)
			for id in shrink_next:
				next[id] = shrink_next[id]
		var changed := false
		for child in children:
			if next.has(child.id) and next[child.id] != proposals[child.id]:
				proposals[child.id] = next[child.id].duplicate(true)
				changed = true
		if not changed:
			converged = true
			break
	if not converged:
		diagnostics.append("Measurement did not converge within %d passes" % max_passes)
	var policy := overflow
	if policy not in ["clip", "scroll", "shrink", "expand"]:
		diagnostics.append("Unsupported overflow policy '%s'; using clip" % policy)
		policy = "clip"
	var viewport: Rect2 = result.get("viewport", Rect2(Vector2.ZERO, result.size))
	var content: Rect2 = result.content_bounds
	if policy == "expand":
		viewport = viewport.merge(content)
		result["size"] = viewport.size
	var outside := content.position.x < viewport.position.x or content.position.y < viewport.position.y or content.end.x > viewport.end.x or content.end.y > viewport.end.y
	if policy == "shrink" and outside:
		diagnostics.append("Shrink could not fit content; clipping remaining overflow" if shrink_callback.is_valid() else "Shrink requires a measurement policy; clipping remaining overflow")
	result["nested"] = nested_results
	result["ok"] = true
	result["diagnostics"] = diagnostics
	result["converged"] = converged
	result["overflow"] = policy
	result["overflows"] = outside
	result["clip_rect"] = viewport
	result["scroll_bounds"] = viewport.merge(content) if policy == "scroll" else null
	_cached = result.duplicate(true)
	_cached_available = available.duplicate(true)
	dirty = false
	return result
