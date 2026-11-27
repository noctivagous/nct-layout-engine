extends RefCounted
## Merge layered scaffolds into one resolved line set.
## Same line name on both axes: higher `priority` wins; ties keep the first added.
## Mirrors the spec: "scaffold priority (higher integer wins)".

const ScaffoldScript = preload("scaffold.gd")


static func merge(scaffolds: Array):
	var out = ScaffoldScript.create("Merged")
	var prio_v := {}
	var prio_h := {}
	for s in scaffolds:
		var p: int = int(s.get("priority"))
		for k in (s.get("v") as Dictionary).keys():
			if not prio_v.has(k) or p > int(prio_v[k]):
				out.v[k] = (s.get("v") as Dictionary)[k]
				prio_v[k] = p
		for k in (s.get("h") as Dictionary).keys():
			if not prio_h.has(k) or p > int(prio_h[k]):
				out.h[k] = (s.get("h") as Dictionary)[k]
				prio_h[k] = p
	return out


static func resolve_layered(parent_rect: Rect2, scaffolds: Array) -> Dictionary:
	return merge(scaffolds).resolve(parent_rect)
