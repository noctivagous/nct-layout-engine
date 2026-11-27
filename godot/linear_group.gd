extends RefCounted
## Deterministic linear equality group. Terms map variable names to coefficients.
## Hard equations must be consistent; soft equations are accepted in descending
## priority and declaration order only if exactly satisfiable. Stays fill free variables.

const EPS := 0.000000001


static func _solve(rows: Array, count: int) -> Dictionary:
	var matrix := []
	for row in rows:
		matrix.append(row.duplicate())
	var pivot_cols := []
	var pivot_row := 0
	for col in range(count):
		var best := pivot_row
		for r in range(pivot_row, matrix.size()):
			if absf(matrix[r][col]) > absf(matrix[best][col]):
				best = r
		if pivot_row >= matrix.size() or absf(matrix[best][col]) < EPS:
			continue
		var tmp = matrix[pivot_row]
		matrix[pivot_row] = matrix[best]
		matrix[best] = tmp
		var scale: float = matrix[pivot_row][col]
		for j in range(col, count + 1):
			matrix[pivot_row][j] /= scale
		for r in range(matrix.size()):
			if r == pivot_row:
				continue
			var factor: float = matrix[r][col]
			for j in range(col, count + 1):
				matrix[r][j] -= factor * matrix[pivot_row][j]
		pivot_cols.append(col)
		pivot_row += 1
	for r in range(pivot_row, matrix.size()):
		var magnitude := 0.0
		for c in range(count):
			magnitude = maxf(magnitude, absf(matrix[r][c]))
		if magnitude < EPS and absf(matrix[r][count]) >= EPS:
			return {"ok": false}
	var values: Array = []
	values.resize(count)
	values.fill(0.0)
	for r in range(pivot_cols.size()):
		values[pivot_cols[r]] = matrix[r][count]
	return {"ok": true, "values": values, "rank": pivot_cols.size()}


static func solve(variables: Dictionary, equations: Array) -> Dictionary:
	var names: Array = variables.keys()
	names.sort()
	var hard := []
	var soft := []
	for i in range(equations.size()):
		var equation: Dictionary = equations[i]
		var terms = equation.get("terms", {})
		var constant := float(equation.get("constant", 0.0))
		if not (terms is Dictionary) or not is_finite(constant):
			return {"ok": false, "code": "invalid_input", "error": "Invalid equation %d" % i}
		var row: Array = []
		row.resize(names.size() + 1)
		row.fill(0.0)
		for key in terms:
			var index := names.find(key)
			if index < 0 or not is_finite(float(terms[key])):
				return {"ok": false, "code": "invalid_input", "error": "Unknown variable or invalid coefficient: %s" % key}
			row[index] = float(terms[key])
		row[names.size()] = constant
		var entry := {"row": row, "index": i, "priority": float(equation.get("priority", 0.0))}
		if not is_finite(entry["priority"]):
			return {"ok": false, "code": "invalid_input", "error": "Invalid priority"}
		if equation.get("hard", true):
			hard.append(entry)
		else:
			soft.append(entry)
	var rows: Array = hard.map(func(e): return e["row"])
	if not _solve(rows, names.size())["ok"]:
		return {"ok": false, "code": "infeasible", "error": "Inconsistent hard equations"}
	soft.sort_custom(func(a, b): return a["priority"] > b["priority"] if a["priority"] != b["priority"] else a["index"] < b["index"])
	var rejected := []
	for entry in soft:
		var trial := rows.duplicate()
		trial.append(entry["row"])
		if _solve(trial, names.size())["ok"]:
			rows = trial
		else:
			rejected.append(entry["index"])
	var rank: int = _solve(rows, names.size())["rank"]
	for i in range(names.size()):
		var value := float(variables[names[i]])
		if not is_finite(value):
			return {"ok": false, "code": "invalid_input", "error": "Invalid initial value"}
		var row: Array = []
		row.resize(names.size() + 1)
		row.fill(0.0)
		row[i] = 1.0
		row[names.size()] = value
		var trial := rows.duplicate()
		trial.append(row)
		if _solve(trial, names.size())["ok"]:
			rows = trial
	var solution: Dictionary = _solve(rows, names.size())
	var values := {}
	for i in range(names.size()):
		values[names[i]] = solution["values"][i]
	return {"ok": true, "values": values, "underconstrained": rank < names.size(), "rejected_soft": rejected}
