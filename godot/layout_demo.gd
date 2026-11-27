extends Control
## Layout-only demo scene: exercises the engine (inset, columns, flow,
## masonry, device pick, registry) and prints PASS/FAIL. No controls library.

const DemoScaffold = preload("res://scaffold.gd")
const DemoFlow = preload("res://flow_scaffold.gd")
const DemoMasonry = preload("res://masonry_scaffold.gd")
const DemoDevice = preload("res://device_profile.gd")
const DemoRegistry = preload("res://element_registry.gd")
const DemoStaggered = preload("res://staggered_scaffold.gd")
const DemoSet = preload("res://scaffold_set.gd")

var lines: Array = []


func check(label: String, cond: bool, detail: String = "") -> void:
	lines.append(["PASS" if cond else "FAIL", label, detail])
	print("LAYOUT ", "PASS" if cond else "FAIL", " ", label, (" " + detail) if detail != "" else "")


func _ready() -> void:
	set_anchors_preset(Control.PRESET_FULL_RECT)
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	var vp := Rect2(Vector2.ZERO, Vector2(1000, 800))
	var frame = DemoScaffold.inset_frame("ContentArea", 32.0)
	var box: Rect2 = frame.layout_box(vp)
	check("inset_frame(32) -> (32,32,936,736)", box == Rect2(32, 32, 936, 736), str(box))

	var cols = DemoScaffold.columns("Cols12", 12)
	var rr: Dictionary = cols.resolve(vp)
	check("columns c6 at 500", absf(float((rr["v"] as Dictionary)["c6"]) - 500.0) < 0.01)

	var flow = DemoFlow.make_flow("Tags", 8.0, 10.0, "left")
	var fb: Array = flow.layout_children(Rect2(Vector2.ZERO, Vector2(620, 400)),
		[Vector2(120, 36), Vector2(140, 36), Vector2(110, 36), Vector2(200, 36), Vector2(90, 36)])
	check("flow wraps", fb.size() == 5 and flow.content_height > 36.0, "h=%.1f" % flow.content_height)

	var mas = DemoMasonry.make_masonry("Mas", 3, 10.0, 10.0)
	var mb: Array = mas.layout_children(Rect2(Vector2.ZERO, Vector2(620, 400)),
		[Vector2(200, 90), Vector2(200, 150), Vector2(200, 60), Vector2(200, 120)])
	check("masonry shortest-column", mb.size() == 4 and mas.content_height > 0.0)

	var staggered = DemoStaggered.make_staggered("Spans", 4, 8.0, 8.0)
	var sb: Array = staggered.layout_children(Rect2(0, 0, 400, 200), [Vector2(1, 30), Vector2(1, 40)], [2, 2])
	check("staggered spans fill row", sb.size() == 2 and is_equal_approx(staggered.content_height, 40.0))
	var grid = DemoScaffold.create("Grid").subdivide_grid("cell", 4, 2)
	check("subdivide grid emits cell lines", grid.v.size() == 8 and grid.h.size() == 4)
	var fixed = DemoScaffold.create("Fixed").apply_fixed_grid(vp, 80.0)
	check("fixed grid emits interval lines", fixed.v.size() == 13)
	var high = DemoScaffold.create("High").add_v("shared", {"by_pt": 100}).set_priority(2)
	var low = DemoScaffold.create("Low").add_v("shared", {"by_pt": 10}).set_priority(1)
	check("layer priority", DemoSet.resolve_layered(vp, [low, high])["v"]["shared"] == 100.0)

	var dk: Dictionary = DemoDevice.pick(Rect2(Vector2.ZERO, Vector2(390, 844)))
	check("device phone portrait",
		String((dk["profile"] as Dictionary)["id"]) == "phone" and String(dk["orientation"]) == "portrait")
	var dk2: Dictionary = DemoDevice.pick(Rect2(Vector2.ZERO, Vector2(1440, 900)))
	check("device desktop landscape cap",
		String((dk2["profile"] as Dictionary)["id"]) == "desktop"
		and absf((dk2["contentArea"] as Rect2).size.x - 1200.0) < 0.01)

	var reg = DemoRegistry.new()
	reg.register_box("hero", Rect2(40, 60, 560, 200), Rect2(Vector2.ZERO, Vector2(1000, 800)))
	var er: Dictionary = reg.to_scaffold().resolve(Rect2(Vector2.ZERO, Vector2(1000, 800)))
	check("registry hero.left", absf(float((er["v"] as Dictionary)["hero.left"]) - 40.0) < 0.01)
	queue_redraw()


func _draw() -> void:
	var font := ThemeDB.fallback_font
	draw_string(font, Vector2(24, 26), "Guideline scaffold showcase", HORIZONTAL_ALIGNMENT_LEFT, -1, 20, Color.WHITE)
	var panel_w: float = maxf(160.0, (size.x - 72.0) / 3.0)
	var panel_h := 150.0
	var titles := ["Inset + fixed grid", "Flex + weighted split", "Nested 4 x 2 grid", "Flow / wrap", "Masonry", "Staggered spans"]
	for i in range(titles.size()):
		var panel := Rect2(24.0 + (i % 3) * (panel_w + 12.0), 42.0 + int(i / 3) * (panel_h + 12.0), panel_w, panel_h)
		draw_rect(panel, Color("252830"), true)
		draw_string(font, panel.position + Vector2(8, 18), titles[i], HORIZONTAL_ALIGNMENT_LEFT, panel_w - 16, 14, Color("b6d2ff"))
		var area := Rect2(panel.position + Vector2(10, 28), panel.size - Vector2(20, 38))
		_draw_example(i, area)
	var y := 380.0
	for entry in lines:
		var color := Color("3dd68c") if entry[0] == "PASS" else Color("ff4a3d")
		draw_string(font, Vector2(24, y), "%s  %s" % [entry[0], entry[1]], HORIZONTAL_ALIGNMENT_LEFT, size.x - 48, 13, color)
		y += 18.0


func _draw_example(index: int, area: Rect2) -> void:
	var blue := Color(0.29, 0.54, 0.96, 0.35)
	var edge := Color(0.45, 0.67, 1.0, 0.8)
	if index == 0:
		var frame = DemoScaffold.inset_frame("ContentArea", 12.0)
		var rect: Rect2 = frame.layout_box(area)
		draw_rect(rect, blue, true)
		draw_rect(rect, edge, false)
		var grid = DemoScaffold.create("Fixed").apply_fixed_grid(area, 24.0)
		for x in grid.resolve(area)["v"].values():
			draw_line(Vector2(x, area.position.y), Vector2(x, area.end.y), edge)
	elif index == 1:
		var grid = DemoScaffold.create("Weighted").split_columns("c", [1, 2, 1], 0.03)
		var r: Dictionary = grid.resolve(area)["v"]
		for i in range(3):
			var left: float = r["c%d.left" % i]
			var right: float = r["c%d.right" % i]
			draw_rect(Rect2(left, area.position.y, right - left, area.size.y), blue, true)
	elif index == 2:
		var grid = DemoScaffold.create("Cells").subdivide_grid("cell", 4, 2, [], [], 0.03)
		var r: Dictionary = grid.resolve(area)
		for col in range(4):
			for row in range(2):
				var left: float = r["v"]["cellcol%d.left" % col]
				var right: float = r["v"]["cellcol%d.right" % col]
				var top: float = r["h"]["cellrow%d.top" % row]
				var bottom: float = r["h"]["cellrow%d.bottom" % row]
				draw_rect(Rect2(left, top, right - left, bottom - top), blue, true)
	else:
		var scaffold
		var boxes: Array
		if index == 3:
			scaffold = DemoFlow.make_flow("Flow", 6.0, 6.0)
			boxes = scaffold.layout_children(area, [Vector2(80, 22), Vector2(75, 22), Vector2(90, 22), Vector2(70, 22), Vector2(85, 22)])
		elif index == 4:
			scaffold = DemoMasonry.make_masonry("Masonry", 3, 6.0, 6.0)
			boxes = scaffold.layout_children(area, [Vector2(100, 55), Vector2(100, 90), Vector2(100, 65), Vector2(100, 40), Vector2(100, 55)])
		else:
			scaffold = DemoStaggered.make_staggered("Staggered", 4, 6.0, 6.0)
			boxes = scaffold.layout_children(area, [Vector2(1, 35), Vector2(1, 35), Vector2(1, 35), Vector2(1, 35)], [2, 1, 1, 3])
		for box in boxes:
			draw_rect(box.layout(area), blue, true)
			draw_rect(box.layout(area), edge, false)
