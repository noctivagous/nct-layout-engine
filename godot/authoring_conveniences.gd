extends RefCounted
## Optional authoring helpers that produce ordinary LayoutContainer attachments.

static func point_to_guidelines(source: Vector2, target: Dictionary, options: Dictionary = {}) -> Array:
	assert(is_finite(source.x) and is_finite(source.y), "Source point fractions must be finite")
	assert(target.get("x", "") is String and not target.get("x", "").is_empty(), "Missing vertical guideline name")
	assert(target.get("y", "") is String and not target.get("y", "").is_empty(), "Missing horizontal guideline name")
	var offset: Vector2 = options.get("offset", Vector2.ZERO)
	assert(is_finite(offset.x) and is_finite(offset.y), "Point offsets must be finite")
	var hard := bool(options.get("hard", false))
	var priority: float = float(options.get("priority", 0))
	return [
		{"edge":"left", "source_fraction":source.x, "guideline":target.x, "offset":offset.x, "hard":hard, "priority":priority},
		{"edge":"top", "source_fraction":source.y, "guideline":target.y, "offset":offset.y, "hard":hard, "priority":priority}
	]
