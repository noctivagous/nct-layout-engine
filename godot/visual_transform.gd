extends RefCounted
## Rendering geometry only. Parent * child applies child first.

static func make(rect: Rect2, origin: Vector2, scale: Vector2 = Vector2.ONE, rotation_degrees: float = 0.0, shear: Vector2 = Vector2.ZERO) -> Transform2D:
	var pivot := rect.position + origin
	var translate := Transform2D(0.0, pivot)
	var scaling := Transform2D(Vector2(scale.x, 0), Vector2(0, scale.y), Vector2.ZERO)
	var skew := Transform2D(Vector2(1, shear.y), Vector2(shear.x, 1), Vector2.ZERO)
	var rotate := Transform2D(deg_to_rad(rotation_degrees), Vector2.ZERO)
	return translate * rotate * skew * scaling * Transform2D(0.0, -pivot)

static func corners(rect: Rect2, matrix: Transform2D) -> Array:
	return [matrix * rect.position, matrix * Vector2(rect.end.x, rect.position.y), matrix * rect.end, matrix * Vector2(rect.position.x, rect.end.y)]

static func bounds(rect: Rect2, matrix: Transform2D) -> Rect2:
	var points := corners(rect, matrix)
	var low: Vector2 = points[0]
	var high: Vector2 = points[0]
	for point in points:
		low = low.min(point)
		high = high.max(point)
	return Rect2(low, high - low)

static func hit_test(rect: Rect2, matrix: Transform2D, point: Vector2) -> Dictionary:
	if absf(matrix.determinant()) < 0.000000001:
		return {"hit": false, "diagnostic": "Non-invertible transform"}
	return {"hit": rect.has_point(matrix.affine_inverse() * point), "diagnostic": ""}
