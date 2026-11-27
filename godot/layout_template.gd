extends RefCounted
## Platform-independent reusable layout definition. Callbacks are owned by host.
const Box = preload("nbox.gd")
const Flow = preload("flow_scaffold.gd")
const Scaffold = preload("scaffold.gd")

var measure_callback: Callable
var build_callback: Callable


static func create(p_measure: Callable, p_build: Callable):
	var definition = new()
	definition.measure_callback = p_measure
	definition.build_callback = p_build
	return definition


func measure(data: Variant, available: Dictionary) -> Dictionary:
	var measurement = measure_callback.call(data, available.duplicate(true))
	if not (measurement is Dictionary) or not measurement.has("size") or not (measurement.size is Vector2) or not is_finite(measurement.size.x) or not is_finite(measurement.size.y) or measurement.size.x < 0 or measurement.size.y < 0:
		return {"ok": false, "error": "Invalid template measurement"}
	return {"ok": true, "size": measurement.size, "baseline": measurement.get("baseline")}


## build callback returns {scaffold, slots: [{id, left,right,top,bottom,
## tag?, binding?, template?, data?}]}; slot edges name scaffold guidelines.
func instantiate(id: String, data: Variant, bounds: Rect2, depth: int = 0) -> Dictionary:
	if id.is_empty() or id.contains("/"):
		return {"ok": false, "error": "Template IDs must be nonempty and contain no slash"}
	if depth >= 32:
		return {"ok": false, "error": "Template nesting limit exceeded"}
	var built = build_callback.call(bounds, data)
	if not (built is Dictionary) or not built.has("scaffold") or not built.has("slots"):
		return {"ok": false, "error": "Template build requires scaffold and slots"}
	var scaffold = built.scaffold
	var records := []
	var used := {}
	for slot in built.slots:
		var local := str(slot.get("id", ""))
		if local.is_empty() or local.contains("/") or used.has(local):
			return {"ok": false, "error": "Invalid or duplicate slot ID: %s" % local}
		used[local] = true
		for entry in [["left", scaffold.v], ["right", scaffold.v], ["top", scaffold.h], ["bottom", scaffold.h]]:
			if not entry[1].has(slot.get(entry[0], "")):
				return {"ok": false, "error": "Missing guideline for %s.%s" % [local, entry[0]]}
		var box = Box.make(scaffold, slot.left, slot.right, slot.top, slot.bottom)
		var rect: Rect2 = box.layout(bounds)
		var path := id + "/" + local
		var record := {"id": path, "rect": rect, "tag": slot.get("tag", ""), "binding": slot.get("binding", ""), "data": slot.get("data", data)}
		records.append(record)
		if slot.has("template"):
			var nested: Dictionary = slot.template.instantiate(local, slot.get("data", data), rect, depth + 1)
			if not nested.ok:
				return nested
			for child in nested.slots:
				child.id = id + "/" + child.id
				records.append(child)
	return {"ok": true, "id": id, "rect": bounds, "slots": records}


## Items: [{id, data}]. Caller supplies allocated width for each instance.
## IDs are stable even if ordering changes; rectangles are regenerated each pass.
func repeat_flow(parent_rect: Rect2, items: Array, item_width: float, gutter: float = 0.0, row_gap: float = 0.0) -> Dictionary:
	if not is_finite(item_width) or item_width < 0.0:
		return {"ok": false, "error": "Invalid item width"}
	var seen := {}
	var sizes := []
	for item in items:
		var id := str(item.get("id", ""))
		if id.is_empty() or id.contains("/") or seen.has(id):
			return {"ok": false, "error": "Invalid or duplicate instance ID: %s" % id}
		seen[id] = true
		var measured := measure(item.get("data"), {"width": item_width, "height": null})
		if not measured.ok:
			return measured
		sizes.append(measured.size)
	var flow = Flow.make_flow("TemplateRepeat", gutter, row_gap)
	var boxes: Array = flow.layout_children(parent_rect, sizes)
	var instances := []
	for i in range(items.size()):
		var result := instantiate(str(items[i].id), items[i].get("data"), boxes[i].layout(parent_rect))
		if not result.ok:
			return result
		instances.append(result)
	return {"ok": true, "instances": instances, "content_height": flow.content_height}


## Nodes: [{id, data, children?, expanded?}]. Missing expanded means true.
## Height comes from measurement; child paths are scoped to their ancestors.
func repeat_tree(parent_rect: Rect2, nodes: Array, indent: float = 20.0, gap: float = 0.0) -> Dictionary:
	if not is_finite(indent) or indent < 0.0 or not is_finite(gap) or gap < 0.0:
		return {"ok": false, "error": "Invalid tree spacing"}
	var state := {"y": parent_rect.position.y, "instances": [], "count": 0, "slot_ids": {}, "scaffold": Scaffold.create("TemplateTree")}
	var error := _tree_nodes(parent_rect, nodes, "", 0, indent, gap, state)
	if error != "":
		return {"ok": false, "error": error}
	return {"ok": true, "instances": state.instances, "scaffold": state.scaffold, "content_height": maxf(0.0, state.y - parent_rect.position.y - (gap if state.count > 0 else 0.0))}


func _tree_nodes(parent_rect: Rect2, nodes: Array, prefix: String, depth: int, indent: float, gap: float, state: Dictionary) -> String:
	if nodes.is_empty():
		return ""
	if depth >= 32:
		return "Tree nesting limit exceeded"
	var seen := {}
	for node in nodes:
		var id := str(node.get("id", ""))
		if id.is_empty() or id.contains("/") or seen.has(id):
			return "Invalid or duplicate sibling ID: %s" % id
		seen[id] = true
		var path := id if prefix.is_empty() else prefix + "/" + id
		var width := maxf(0.0, parent_rect.size.x - indent * depth)
		var measured := measure(node.get("data"), {"width": width, "height": null})
		if not measured.ok:
			return measured.error
		var line := "item%d" % int(state.count)
		state.scaffold.add_v(line + ".left", {"by_pt": indent * depth})
		state.scaffold.add_v(line + ".right", {"by_pt": indent * depth + width})
		state.scaffold.add_h(line + ".top", {"by_pt": state.y - parent_rect.position.y})
		state.scaffold.add_h(line + ".bottom", {"by_pt": state.y - parent_rect.position.y + measured.size.y})
		var rect: Rect2 = Box.make(state.scaffold, line + ".left", line + ".right", line + ".top", line + ".bottom").layout(parent_rect)
		var instance := instantiate(id, node.get("data"), rect)
		if not instance.ok:
			return instance.error
		instance.id = path
		instance["depth"] = depth
		if not prefix.is_empty():
			for slot in instance.slots:
				slot.id = prefix + "/" + slot.id
		for slot in instance.slots:
			if state.slot_ids.has(slot.id):
				return "Duplicate tree slot path: %s" % slot.id
			state.slot_ids[slot.id] = true
		state.instances.append(instance)
		state.y += measured.size.y + gap
		state.count += 1
		if node.get("expanded", true):
			var error := _tree_nodes(parent_rect, node.get("children", []), path, depth + 1, indent, gap, state)
			if error != "":
				return error
	return ""
