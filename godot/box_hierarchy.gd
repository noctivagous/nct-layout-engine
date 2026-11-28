extends RefCounted
## Persistent box hierarchy with optional externally owned component IDs.
var boxes: Dictionary = {}
var components: Dictionary = {}

func add_box(id: String, rect: Rect2, parent_id: String = "") -> bool:
	if id.is_empty() or boxes.has(id) or (not parent_id.is_empty() and not boxes.has(parent_id)) or rect.size.x < 0 or rect.size.y < 0:
		return false
	boxes[id] = {"id":id, "rect":rect, "parentId":parent_id, "children":[], "componentId":""}
	if not parent_id.is_empty():
		boxes[parent_id].children.append(id)
	return true

func attach(box_id: String, component_id: String) -> bool:
	if not boxes.has(box_id) or component_id.is_empty(): return false
	var box: Dictionary = boxes[box_id]
	if not box.componentId.is_empty() and box.componentId != component_id: return false
	if components.has(component_id) and components[component_id] != box_id: return false
	box.componentId = component_id
	components[component_id] = box_id
	return true

func detach(box_id: String) -> String:
	if not boxes.has(box_id): return ""
	var old: String = boxes[box_id].componentId
	components.erase(old)
	boxes[box_id].componentId = ""
	return old

func reparent(box_id: String, parent_id: String = "") -> bool:
	if not boxes.has(box_id) or (not parent_id.is_empty() and not boxes.has(parent_id)): return false
	var cursor := parent_id
	while not cursor.is_empty():
		if cursor == box_id: return false
		cursor = boxes[cursor].parentId
	var old: String = boxes[box_id].parentId
	if not old.is_empty(): boxes[old].children.erase(box_id)
	boxes[box_id].parentId = parent_id
	if not parent_id.is_empty(): boxes[parent_id].children.append(box_id)
	return true

func snapshot() -> Array:
	return boxes.values().duplicate(true)
