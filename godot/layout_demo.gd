extends Control
## Layout-only demo scene: exercises the engine (inset, columns, flow,
## masonry, device pick, registry) and prints PASS/FAIL. No controls library.

const DemoScaffold = preload("res://scaffold.gd")
const DemoFlow = preload("res://flow_scaffold.gd")
const DemoMasonry = preload("res://masonry_scaffold.gd")
const DemoDevice = preload("res://device_profile.gd")
const DemoRegistry = preload("res://element_registry.gd")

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
	var vp := Rect2(Vector2.ZERO, size)
	var frame = DemoScaffold.inset_frame("ContentArea", 24.0)
	var box: Rect2 = frame.layout_box(vp)
	draw_rect(box, Color(1, 1, 1, 0.03), true)
	draw_rect(box, Color(0.29, 0.54, 0.96, 0.5), false, 1.0)
	var cols = DemoScaffold.columns("C", 12)
	var r: Dictionary = cols.resolve(vp)
	for i in range(12):
		var x1: float = (r["v"] as Dictionary)["c%d" % i]
		var x2: float = (r["v"] as Dictionary)["c%d" % (i + 1)]
		draw_rect(Rect2(x1, 0, x2 - x1, size.y), Color(0.29, 0.54, 0.96, 0.06), true)
	var y := 24.0
	for L in lines:
		var col := Color("#3dd68c") if L[0] == "PASS" else Color("#ff4a3d")
		draw_string(ThemeDB.fallback_font, Vector2(32, y),
			"%s  %s  %s" % [L[0], L[1], L[2]], HORIZONTAL_ALIGNMENT_LEFT, size.x - 64, 14, col)
		y += 22.0
	var dk: Dictionary = DemoDevice.pick(vp)
	draw_string(ThemeDB.fallback_font, Vector2(32, y + 8),
		"viewport %dx%d -> %s %s" % [int(size.x), int(size.y),
			String((dk["profile"] as Dictionary)["id"]), String(dk["orientation"])],
		HORIZONTAL_ALIGNMENT_LEFT, size.x - 64, 14, Color("#9ec6ff"))
