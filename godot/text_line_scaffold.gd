extends "flow_scaffold.gd"
## Greedy lines from caller-shaped measured fragments. Every fragment boundary
## is treated as a legal break; provide unbreakable runs as single fragments.

static func make_text_lines(p_name: String, gap: float = 0.0, line_gap: float = 0.0):
	var scaffold = new()
	scaffold.name = p_name
	scaffold.gutter = gap
	scaffold.row_gap = line_gap
	return scaffold


func layout_fragments(parent_rect: Rect2, fragments: Array) -> Array:
	var pattern := RegEx.create_from_string("^line[0-9]+\\.")
	for lines in [v, h]:
		for key in lines.keys():
			if pattern.search(str(key)):
				lines.erase(key)
	var sizes := []
	var baselines := []
	for fragment in fragments:
		sizes.append(fragment.size)
		baselines.append(fragment.get("baseline"))
	var boxes := layout_children(parent_rect, sizes, baselines, "baseline")
	var rows := RegEx.create_from_string("^row([0-9]+)\\.(top|bottom|baseline)$")
	for key in h.keys():
		var matched := rows.search(str(key))
		if matched:
			h["line%s.%s" % [matched.get_string(1), matched.get_string(2)]] = h[key]
	var vertical_rows := RegEx.create_from_string("^row([0-9]+)\\.(left|right)$")
	for key in v.keys():
		var matched := vertical_rows.search(str(key))
		if matched:
			v["line%s.%s" % [matched.get_string(1), matched.get_string(2)]] = v[key]
	return boxes
