extends RefCounted
## Device convention: viewport-in, scaffolds-out. Mirrors NCT.Device in
## web/src/nct-engine.ts. The engine never names devices; pick() maps a
## viewport rect + safe insets to a profile, orientation and size class.
## Orientation is derived (w < h -> portrait). Breakpoints swap scaffold
## SETS while guideline names stay stable. Layer order (low->high
## priority): SafeArea < ContentArea < grid < content.

const DeviceScaffold = preload("scaffold.gd")
const DeviceScaffoldSet = preload("scaffold_set.gd")


static func profiles() -> Array:
	return [
		{"id": "phone", "min_w": 0.0, "columns": 4, "inset_pt": 16.0, "max_content_w": 640.0, "size_class": "compact"},
		{"id": "tablet", "min_w": 700.0, "columns": 8, "inset_pt": 24.0, "max_content_w": 960.0, "size_class": "regular"},
		{"id": "desktop", "min_w": 1100.0, "columns": 12, "inset_pt": 32.0, "max_content_w": 1200.0, "size_class": "wide"},
	]


static func zero_safe() -> Dictionary:
	return {"top": 0.0, "right": 0.0, "bottom": 0.0, "left": 0.0}


static func pick(viewport: Rect2, safe: Dictionary = {}, p_profiles: Array = []) -> Dictionary:
	var s := zero_safe()
	for k in safe.keys():
		s[k] = float(safe[k])
	var plist: Array = p_profiles if not p_profiles.is_empty() else profiles()
	var content := Rect2(
		viewport.position + Vector2(float(s["left"]), float(s["top"])),
		Vector2(maxf(0.0, viewport.size.x - float(s["left"]) - float(s["right"])),
			maxf(0.0, viewport.size.y - float(s["top"]) - float(s["bottom"]))))
	var profile: Dictionary = plist[0]
	for p in plist:
		if viewport.size.x >= float(p["min_w"]):
			profile = p
	var inner_w: float = maxf(0.0, minf(content.size.x - float(profile["inset_pt"]) * 2.0, float(profile["max_content_w"])))
	var cx: float = content.position.x + (content.size.x - inner_w) / 2.0
	return {
		"profile": profile,
		"orientation": "portrait" if viewport.size.x < viewport.size.y else "landscape",
		"viewport": viewport,
		"content": content,
		"contentArea": Rect2(Vector2(cx, content.position.y), Vector2(maxf(0.0, inner_w), content.size.y)),
	}


## Scaffold stack for a viewport: safe -> content -> grid. Priorities ascend.
static func scaffolds(viewport: Rect2, safe: Dictionary = {}, p_profiles: Array = []) -> Dictionary:
	var dk: Dictionary = pick(viewport, safe, p_profiles)
	var content: Rect2 = dk["content"]
	var area: Rect2 = dk["contentArea"]
	var s_safe = DeviceScaffold.create("SafeArea") \
		.add_v("left", {"by_pt": content.position.x - viewport.position.x}) \
		.add_v("right", {"from_max_by_pt": viewport.size.x - (content.end.x - viewport.position.x)}) \
		.add_h("top", {"by_pt": content.position.y - viewport.position.y}) \
		.add_h("bottom", {"from_max_by_pt": viewport.size.y - (content.end.y - viewport.position.y)})
	s_safe.set_priority(1)
	var s_content = DeviceScaffold.create("ContentArea") \
		.add_v("left", {"by_pt": area.position.x - viewport.position.x}) \
		.add_v("right", {"from_max_by_pt": viewport.size.x - (area.end.x - viewport.position.x)}) \
		.add_h("top", {"by_pt": area.position.y - viewport.position.y}) \
		.add_h("bottom", {"from_max_by_pt": viewport.size.y - (area.end.y - viewport.position.y)})
	s_content.set_priority(2)
	var count: int = int(dk["profile"]["columns"])
	var s_grid = DeviceScaffold.create("Grid%d" % count)
	for i in range(count + 1):
		s_grid.add_v("c%d" % i, {"by_pt": area.position.x - viewport.position.x + area.size.x * float(i) / float(count)})
	s_grid.set_priority(3)
	return {"pick": dk, "set": DeviceScaffoldSet.merge([s_safe, s_content, s_grid])}


## Aspect-box rule: clamp to column width, scale height by ratio.
## Measurement is an input like text measurement, never a layout mode.
static func measure_image(nat_w: float, nat_h: float, col_w: float) -> Vector2:
	if nat_w <= 0.0 or nat_h <= 0.0 or col_w <= 0.0:
		return Vector2.ZERO
	return Vector2(col_w, col_w * (nat_h / nat_w))
