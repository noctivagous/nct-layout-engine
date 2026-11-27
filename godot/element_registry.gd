extends RefCounted
## Element bounding boxes as guidelines.
## After an element is placed, its edges / center / baseline become named
## guidelines other elements can pin to, without rigid hierarchy.
## Names: "<id>.left|right|centerX|top|bottom|centerY|baseline" (pt, relative
## to the same parent rect the scaffold resolves against).

const ScaffoldScript = preload("scaffold.gd")

var _boxes := {}


func register_box(element_id: String, rect: Rect2, parent_rect: Rect2, baseline_frac: float = 0.5, baseline_offset: Variant = null):
	_boxes[element_id] = {
		"rect": rect,
		"baseline_frac": baseline_frac,
		"baseline_offset": baseline_offset,
		"origin": parent_rect.position,
	}
	return self


func clear():
	_boxes.clear()
	return self


func has_box(element_id: String) -> bool:
	return _boxes.has(element_id)


## Emit one scaffold holding every registered element's guidelines.
func to_scaffold(scaffold_name: String = "Elements") :
	var s = ScaffoldScript.create(scaffold_name)
	for element_id in _boxes.keys():
		var b: Dictionary = _boxes[element_id]
		var r: Rect2 = b["rect"]
		var o: Vector2 = b["origin"]
		s.add_v(element_id + ".left", {"by_pt": r.position.x - o.x})
		s.add_v(element_id + ".right", {"by_pt": r.end.x - o.x})
		s.add_v(element_id + ".centerX", {"by_pt": r.get_center().x - o.x})
		s.add_h(element_id + ".top", {"by_pt": r.position.y - o.y})
		s.add_h(element_id + ".bottom", {"by_pt": r.end.y - o.y})
		s.add_h(element_id + ".centerY", {"by_pt": r.get_center().y - o.y})
		s.add_h(element_id + ".baseline", {"by_pt": r.position.y - o.y + (float(b["baseline_offset"]) if b["baseline_offset"] != null else r.size.y * float(b["baseline_frac"]))})
	return s
