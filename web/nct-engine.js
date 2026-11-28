"use strict";
/**
 * nct-engine — TypeScript port of the NCT guideline layout engine.
 * Mirrors ../godot/*.gd (the Godot platform port) exactly:
 * guideline / scaffold / scaffold_set / element_registry / nbox /
 * flow / masonry / staggered scaffolds.
 * Compiled to a classic script exposing the `NCT` global (see web/ demos).
 */
var NCT;
(function (NCT) {
    class Guideline {
        constructor(axis, spec, opts = {}) {
            const keys = ["by_pt", "from_max_by_pt", "by_frac", "from_max_by_frac"];
            const used = keys.filter((k) => k in spec);
            if (axis !== "v" && axis !== "h")
                throw new Error("axis must be v|h");
            if (used.length !== 1)
                throw new Error("spec needs exactly one key");
            this.axis = axis;
            this.spec = { ...spec };
            this.growable = opts.growable ?? false;
            this.max_shift = opts.max_shift ?? Infinity;
        }
        static make(axis, spec, opts = {}) {
            return new Guideline(axis, spec, opts);
        }
        resolve(parent_min, parent_size) {
            const s = this.spec;
            if ("by_pt" in s)
                return parent_min + s.by_pt;
            if ("from_max_by_pt" in s)
                return parent_min + parent_size - s.from_max_by_pt;
            if ("by_frac" in s)
                return parent_min + parent_size * s.by_frac;
            return parent_min + parent_size * (1 - s.from_max_by_frac);
        }
        request_shift(delta_pt) {
            if (!this.growable)
                return { accepted: false, applied: 0, clip: true };
            const applied = Math.max(-this.max_shift, Math.min(this.max_shift, delta_pt));
            const s = this.spec;
            if ("by_pt" in s)
                s.by_pt += applied;
            else if ("from_max_by_pt" in s)
                s.from_max_by_pt -= applied;
            else
                return { accepted: false, applied: 0, clip: true };
            return { accepted: true, applied, clip: applied !== delta_pt };
        }
    }
    NCT.Guideline = Guideline;
    class Scaffold {
        constructor(name) {
            this.v = {};
            this.h = {};
            this.edge_style = null;
            this.box_style = {};
            this.priority = 0;
            this.name = name;
        }
        static create(name) { return new Scaffold(name); }
        add_v(line, spec, opts = {}) {
            this.v[line] = Guideline.make("v", spec, opts);
            return this;
        }
        add_h(line, spec, opts = {}) {
            this.h[line] = Guideline.make("h", spec, opts);
            return this;
        }
        set_edge_style(style) {
            if (typeof style === "string") {
                this.edge_style = { left: style, right: style, top: style, bottom: style };
            }
            else {
                this.edge_style = { ...style };
            }
            return this;
        }
        set_box_style(style) {
            Object.assign(this.box_style, style);
            return this;
        }
        set_priority(p) { this.priority = p; return this; }
        resolve(parent) {
            const v = {};
            const h = {};
            for (const k of Object.keys(this.v))
                v[k] = this.v[k].resolve(parent.x, parent.w);
            for (const k of Object.keys(this.h))
                h[k] = this.h[k].resolve(parent.y, parent.h);
            return { v, h };
        }
        outer_edges() {
            const vk = Object.keys(this.v);
            const hk = Object.keys(this.h);
            return {
                left: "left" in this.v ? "left" : vk[0],
                right: "right" in this.v ? "right" : vk[vk.length - 1],
                top: "top" in this.h ? "top" : hk[0],
                bottom: "bottom" in this.h ? "bottom" : hk[hk.length - 1],
            };
        }
        layout_box(parent) {
            const r = this.resolve(parent);
            const e = this.outer_edges();
            const x1 = r.v[e.left], x2 = r.v[e.right];
            const y1 = r.h[e.top], y2 = r.h[e.bottom];
            return { x: Math.min(x1, x2), y: Math.min(y1, y2), w: Math.abs(x2 - x1), h: Math.abs(y2 - y1) };
        }
        split_columns(prefix, weights, gutter_frac = 0) {
            const total = weights.reduce((a, b) => a + b, 0);
            if (total <= 0)
                return this;
            const gutter_total = gutter_frac * Math.max(weights.length - 1, 0);
            let x = 0;
            weights.forEach((w, i) => {
                const frac = (w / total) * (1 - gutter_total);
                this.add_v(`${prefix}${i}.left`, { by_frac: x });
                x += frac;
                this.add_v(`${prefix}${i}.right`, { by_frac: x });
                x += gutter_frac;
            });
            return this;
        }
        split_rows(prefix, weights, gutter_frac = 0) {
            const total = weights.reduce((a, b) => a + b, 0);
            if (total <= 0)
                return this;
            const gutter_total = gutter_frac * Math.max(weights.length - 1, 0);
            let y = 0;
            weights.forEach((w, i) => {
                const frac = (w / total) * (1 - gutter_total);
                this.add_h(`${prefix}${i}.top`, { by_frac: y });
                y += frac;
                this.add_h(`${prefix}${i}.bottom`, { by_frac: y });
                y += gutter_frac;
            });
            return this;
        }
        apply_fixed_grid(parent, interval_pt, prefix = "fixed") {
            if (!Number.isFinite(interval_pt) || interval_pt <= 0)
                throw new Error("interval must be positive and finite");
            const n = Math.floor(parent.w / interval_pt);
            for (let i = 0; i <= n; i++)
                this.add_v(`${prefix}${i}`, { by_pt: i * interval_pt });
            return this;
        }
        subdivide_grid(prefix, cols, rows, col_weights = [], row_weights = [], gutter_frac = 0) {
            const cw = col_weights.length ? [...col_weights] : Array(cols).fill(1);
            const rw = row_weights.length ? [...row_weights] : Array(rows).fill(1);
            this.split_columns(`${prefix}col`, cw, gutter_frac);
            this.split_rows(`${prefix}row`, rw, gutter_frac);
            return this;
        }
        static inset_frame(name, inset_pt) {
            return Scaffold.create(name)
                .add_v("left", { by_pt: inset_pt })
                .add_v("right", { from_max_by_pt: inset_pt })
                .add_h("top", { by_pt: inset_pt })
                .add_h("bottom", { from_max_by_pt: inset_pt });
        }
        static safe_area(inset_pt = 24) {
            return Scaffold.inset_frame("SafeArea", inset_pt);
        }
        static columns(name, count) {
            const s = Scaffold.create(name);
            for (let i = 0; i <= count; i++)
                s.add_v(`c${i}`, { by_frac: i / count });
            s.add_h("top", { by_frac: 0 }).add_h("bottom", { by_frac: 1 });
            return s;
        }
    }
    NCT.Scaffold = Scaffold;
    /** Layered scaffolds: same line name resolves to the highest priority. */
    class ScaffoldSet {
        static merge(scaffolds) {
            const out = Scaffold.create("Merged");
            const pv = {};
            const ph = {};
            for (const s of scaffolds) {
                for (const k of Object.keys(s.v)) {
                    if (!(k in pv) || s.priority > pv[k]) {
                        out.v[k] = s.v[k];
                        pv[k] = s.priority;
                    }
                }
                for (const k of Object.keys(s.h)) {
                    if (!(k in ph) || s.priority > ph[k]) {
                        out.h[k] = s.h[k];
                        ph[k] = s.priority;
                    }
                }
            }
            return out;
        }
        static resolve_layered(parent, scaffolds) {
            return ScaffoldSet.merge(scaffolds).resolve(parent);
        }
    }
    NCT.ScaffoldSet = ScaffoldSet;
    /** Exact-equality group; accepted soft equations are lexicographic, not least squares. */
    class LinearGroup {
        static solveRows(rows, count) {
            const m = rows.map(row => [...row]), pivots = [], eps = 1e-9;
            let p = 0;
            for (let c = 0; c < count && p < m.length; c++) {
                let best = p;
                for (let r = p + 1; r < m.length; r++)
                    if (Math.abs(m[r][c]) > Math.abs(m[best][c]))
                        best = r;
                if (Math.abs(m[best][c]) < eps)
                    continue;
                [m[p], m[best]] = [m[best], m[p]];
                const scale = m[p][c];
                for (let j = c; j <= count; j++)
                    m[p][j] /= scale;
                for (let r = 0; r < m.length; r++)
                    if (r !== p) {
                        const factor = m[r][c];
                        for (let j = c; j <= count; j++)
                            m[r][j] -= factor * m[p][j];
                    }
                pivots.push(c);
                p++;
            }
            for (let r = p; r < m.length; r++)
                if (m[r].slice(0, count).every(v => Math.abs(v) < eps) && Math.abs(m[r][count]) >= eps)
                    return { ok: false, values: [], rank: pivots.length };
            const values = Array(count).fill(0);
            pivots.forEach((c, r) => values[c] = m[r][count]);
            return { ok: true, values, rank: pivots.length };
        }
        static solve(variables, equations) {
            const names = Object.keys(variables).sort();
            if (names.some(n => !Number.isFinite(variables[n])))
                return { ok: false, code: "invalid_input", error: "Invalid initial value" };
            const hard = [], soft = [];
            for (let i = 0; i < equations.length; i++) {
                const eq = equations[i], row = Array(names.length + 1).fill(0);
                if (!eq.terms || !Number.isFinite(eq.constant) || !Number.isFinite(eq.priority ?? 0))
                    return { ok: false, code: "invalid_input", error: `Invalid equation ${i}` };
                for (const [name, coefficient] of Object.entries(eq.terms)) {
                    const index = names.indexOf(name);
                    if (index < 0 || !Number.isFinite(coefficient))
                        return { ok: false, code: "invalid_input", error: `Unknown variable or invalid coefficient: ${name}` };
                    row[index] = coefficient;
                }
                row[names.length] = eq.constant;
                if (eq.hard ?? true)
                    hard.push(row);
                else
                    soft.push({ row, priority: eq.priority ?? 0, index: i });
            }
            let rows = hard;
            if (!this.solveRows(rows, names.length).ok)
                return { ok: false, code: "infeasible", error: "Inconsistent hard equations" };
            soft.sort((a, b) => b.priority - a.priority || a.index - b.index);
            const rejected_soft = [];
            for (const entry of soft) {
                const trial = [...rows, entry.row];
                if (this.solveRows(trial, names.length).ok)
                    rows = trial;
                else
                    rejected_soft.push(entry.index);
            }
            const rank = this.solveRows(rows, names.length).rank;
            names.forEach((name, i) => {
                const row = Array(names.length + 1).fill(0);
                row[i] = 1;
                row[names.length] = variables[name];
                const trial = [...rows, row];
                if (this.solveRows(trial, names.length).ok)
                    rows = trial;
            });
            const solved = this.solveRows(rows, names.length), values = Object.create(null);
            names.forEach((name, i) => values[name] = solved.values[i]);
            return { ok: true, values, underconstrained: rank < names.length, rejected_soft };
        }
    }
    NCT.LinearGroup = LinearGroup;
    class LayoutHost {
        constructor(placement, overflow = "clip", max_passes = 3) {
            this.placement = placement;
            this.overflow = overflow;
            this.max_passes = max_passes;
            this.children = [];
            this.parent = null;
            this.dirty = true;
            this.cached = null;
            this.cachedAvailable = "";
            this.shrink_callback = null;
        }
        mark_dirty() { this.dirty = true; if (this.parent && !this.parent.dirty)
            this.parent.mark_dirty(); }
        add(id, measure) {
            this.children.push({ id, measure });
            this.mark_dirty();
            return this;
        }
        add_host(id, host) {
            if (host.parent)
                throw new Error("Nested host already has an owner");
            for (let p = this; p; p = p.parent)
                if (p === host)
                    throw new Error("Nested hosts cannot form a cycle");
            host.parent = this;
            this.children.push({ id, host });
            this.mark_dirty();
            return this;
        }
        layout(available) {
            const key = JSON.stringify([available.width, available.height]);
            if (!this.dirty && this.cached && key === this.cachedAvailable)
                return structuredClone(this.cached);
            if ([available.width, available.height].some(v => v !== null && (!Number.isFinite(v) || v < 0)))
                return { ok: false, error: "Invalid available size" };
            const ids = new Set();
            for (const child of this.children) {
                if (!child.id || ids.has(child.id))
                    return { ok: false, error: "Duplicate or empty child id" };
                ids.add(child.id);
            }
            let proposals = Object.create(null);
            for (const child of this.children)
                proposals[child.id] = { ...available };
            const diagnostics = [];
            let converged = false, result = null;
            let nested = Object.create(null);
            const limit = Math.max(1, Math.floor(this.max_passes));
            for (let pass = 0; pass < limit; pass++) {
                const measured = Object.create(null);
                nested = Object.create(null);
                for (const child of this.children) {
                    let m;
                    if (child.host) {
                        const sub = child.host.layout(proposals[child.id]);
                        if (!sub.ok)
                            return sub;
                        nested[child.id] = sub;
                        m = { size: sub.size, baseline: null };
                        diagnostics.push(...sub.diagnostics.map(d => `${child.id}: ${d}`));
                    }
                    else
                        m = child.measure({ ...proposals[child.id] });
                    if (!m?.size || !Number.isFinite(m.size.x) || !Number.isFinite(m.size.y) || m.size.x < 0 || m.size.y < 0 ||
                        (m.baseline != null && !Number.isFinite(m.baseline)))
                        return { ok: false, error: `Invalid measurement for ${child.id}` };
                    measured[child.id] = m;
                }
                result = this.placement({ ...available }, measured);
                if (!result?.size || !result.content_bounds)
                    return { ok: false, error: "Placement must return size and content_bounds" };
                let changed = false;
                const vp = result.viewport ?? { x: 0, y: 0, w: result.size.x, h: result.size.y };
                const bounds = result.content_bounds;
                const exceeds = bounds.x < vp.x || bounds.y < vp.y || bounds.x + bounds.w > vp.x + vp.w || bounds.y + bounds.h > vp.y + vp.h;
                const shrinkNext = this.overflow === "shrink" && exceeds && this.shrink_callback ? this.shrink_callback({ ...available }, measured, result) : {};
                for (const child of this.children) {
                    const next = shrinkNext[child.id] ?? result.next_available?.[child.id];
                    if (next && (next.width !== proposals[child.id].width || next.height !== proposals[child.id].height)) {
                        proposals[child.id] = { ...next };
                        changed = true;
                    }
                }
                if (!changed) {
                    converged = true;
                    break;
                }
            }
            if (!result)
                return { ok: false, error: "Invalid pass limit" };
            if (!converged)
                diagnostics.push(`Measurement did not converge within ${limit} passes`);
            let policy = this.overflow;
            if (!["clip", "scroll", "shrink", "expand"].includes(policy)) {
                diagnostics.push(`Unsupported overflow policy '${policy}'; using clip`);
                policy = "clip";
            }
            let viewport = result.viewport ?? { x: 0, y: 0, w: result.size.x, h: result.size.y };
            const content = result.content_bounds;
            if (policy === "expand") {
                const x = Math.min(viewport.x, content.x), y = Math.min(viewport.y, content.y);
                viewport = { x, y, w: Math.max(viewport.x + viewport.w, content.x + content.w) - x, h: Math.max(viewport.y + viewport.h, content.y + content.h) - y };
                result.size = { x: viewport.w, y: viewport.h };
            }
            const overflows = content.x < viewport.x || content.y < viewport.y || content.x + content.w > viewport.x + viewport.w || content.y + content.h > viewport.y + viewport.h;
            if (policy === "shrink" && overflows)
                diagnostics.push(this.shrink_callback ? "Shrink could not fit content; clipping remaining overflow" : "Shrink requires a measurement policy; clipping remaining overflow");
            const x = Math.min(viewport.x, content.x), y = Math.min(viewport.y, content.y);
            const scroll_bounds = policy === "scroll" ? { x, y, w: Math.max(viewport.x + viewport.w, content.x + content.w) - x,
                h: Math.max(viewport.y + viewport.h, content.y + content.h) - y } : null;
            const output = { ...result, ok: true, diagnostics, converged, overflow: policy, overflows, clip_rect: { ...viewport }, scroll_bounds, nested };
            this.cached = structuredClone(output);
            this.cachedAvailable = key;
            this.dirty = false;
            return output;
        }
    }
    NCT.LayoutHost = LayoutHost;
    class LayoutTemplate {
        constructor(measure_callback, build_callback) {
            this.measure_callback = measure_callback;
            this.build_callback = build_callback;
        }
        measure(data, available) {
            const m = this.measure_callback(data, { ...available });
            if (!m?.size || !Number.isFinite(m.size.x) || !Number.isFinite(m.size.y) || m.size.x < 0 || m.size.y < 0)
                throw new Error("Invalid template measurement");
            return m;
        }
        instantiate(id, data, bounds, depth = 0) {
            if (!id || id.includes("/"))
                throw new Error("Template IDs must be nonempty and contain no slash");
            if (depth >= 32)
                throw new Error("Template nesting limit exceeded");
            const built = this.build_callback({ ...bounds }, data);
            if (!built?.scaffold || !Array.isArray(built.slots))
                throw new Error("Template build requires scaffold and slots");
            const records = [], used = new Set();
            for (const slot of built.slots) {
                if (!slot.id || slot.id.includes("/") || used.has(slot.id))
                    throw new Error(`Invalid or duplicate slot ID: ${slot.id}`);
                used.add(slot.id);
                const rect = NBox.make(built.scaffold, slot.left, slot.right, slot.top, slot.bottom).layout(bounds);
                const childData = Object.prototype.hasOwnProperty.call(slot, "data") ? slot.data : data;
                records.push({ id: `${id}/${slot.id}`, rect, tag: slot.tag ?? "", binding: slot.binding ?? "", data: childData });
                if (slot.template) {
                    const nested = slot.template.instantiate(slot.id, childData, rect, depth + 1);
                    for (const child of nested.slots)
                        records.push({ ...child, id: `${id}/${child.id}` });
                }
            }
            return { id, rect: { ...bounds }, slots: records };
        }
        repeat_flow(parent, items, item_width, gutter = 0, row_gap = 0) {
            if (!Number.isFinite(item_width) || item_width < 0)
                throw new Error("Invalid item width");
            const seen = new Set(), sizes = items.map(item => {
                if (!item.id || item.id.includes("/") || seen.has(item.id))
                    throw new Error(`Invalid or duplicate instance ID: ${item.id}`);
                seen.add(item.id);
                return this.measure(item.data, { width: item_width, height: null }).size;
            });
            const flow = FlowScaffold.make_flow("TemplateRepeat", gutter, row_gap), boxes = flow.layout_children(parent, sizes);
            return { instances: items.map((item, i) => this.instantiate(item.id, item.data, boxes[i].layout(parent))), content_height: flow.content_height };
        }
        repeat_tree(parent, nodes, indent = 20, gap = 0) {
            if (!Number.isFinite(indent) || indent < 0 || !Number.isFinite(gap) || gap < 0)
                throw new Error("Invalid tree spacing");
            const instances = [], slotIds = new Set(), scaffold = Scaffold.create("TemplateTree");
            let y = parent.y;
            const visit = (siblings, prefix, depth) => {
                if (!siblings.length)
                    return;
                if (depth >= 32)
                    throw new Error("Tree nesting limit exceeded");
                const seen = new Set();
                for (const node of siblings) {
                    if (!node.id || node.id.includes("/") || seen.has(node.id))
                        throw new Error(`Invalid or duplicate sibling ID: ${node.id}`);
                    seen.add(node.id);
                    const path = prefix ? `${prefix}/${node.id}` : node.id;
                    const width = Math.max(0, parent.w - indent * depth), m = this.measure(node.data, { width, height: null });
                    const line = `item${instances.length}`;
                    scaffold.add_v(`${line}.left`, { by_pt: indent * depth }).add_v(`${line}.right`, { by_pt: indent * depth + width })
                        .add_h(`${line}.top`, { by_pt: y - parent.y }).add_h(`${line}.bottom`, { by_pt: y - parent.y + m.size.y });
                    const rect = NBox.make(scaffold, `${line}.left`, `${line}.right`, `${line}.top`, `${line}.bottom`).layout(parent);
                    const inst = this.instantiate(node.id, node.data, rect);
                    inst.id = path;
                    inst.depth = depth;
                    if (prefix)
                        inst.slots = inst.slots.map(slot => ({ ...slot, id: `${prefix}/${slot.id}` }));
                    for (const slot of inst.slots) {
                        if (slotIds.has(slot.id))
                            throw new Error(`Duplicate tree slot path: ${slot.id}`);
                        slotIds.add(slot.id);
                    }
                    instances.push(inst);
                    y += m.size.y + gap;
                    if (node.expanded !== false)
                        visit(node.children ?? [], path, depth + 1);
                }
            };
            visit(nodes, "", 0);
            return { instances, scaffold, content_height: Math.max(0, y - parent.y - (instances.length ? gap : 0)) };
        }
    }
    NCT.LayoutTemplate = LayoutTemplate;
    /** Geometry and diagnostics only; the host applies the returned clipping rectangle. */
    class LayoutContainer {
        constructor(bounds, overflow = "clip") {
            this.bounds = bounds;
            this.overflow = overflow;
            this.items = [];
            this.guidelines = { v: {}, h: {} };
        }
        set_guidelines(resolved) {
            this.guidelines = { v: { ...resolved.v }, h: { ...resolved.h } };
            return this;
        }
        add(id, rect, attachments = [], sizing = {}) {
            this.items.push({ id, rect: { ...rect }, attachments: attachments.map(a => ({ ...a })), sizing: { ...sizing } });
            return this;
        }
        static edge(r, edge) {
            switch (edge) {
                case "left": return r.x;
                case "right": return r.x + r.w;
                case "centerX": return r.x + r.w / 2;
                case "top": return r.y;
                case "bottom": return r.y + r.h;
                case "centerY": return r.y + r.h / 2;
            }
        }
        layout() {
            const warnings = [];
            let policy = this.overflow;
            if (!["clip", "overlap", "scroll"].includes(policy)) {
                warnings.push(`Unsupported overflow policy '${policy}'; using clip`);
                policy = "clip";
            }
            const byId = new Map();
            for (const item of this.items) {
                if (!item.id || byId.has(item.id))
                    return { ok: false, error: `Duplicate or empty element id: ${item.id}`, warnings };
                byId.set(item.id, item);
            }
            const deps = new Map(), valid = new Map();
            const xEdges = ["left", "right", "centerX"], yEdges = ["top", "bottom", "centerY"];
            for (const item of this.items) {
                const ds = [], as = [];
                for (const a of item.attachments) {
                    const axis = xEdges.includes(a.edge) ? "v" : "h";
                    if (!xEdges.includes(a.edge) && !yEdges.includes(a.edge)) {
                        warnings.push(`${item.id}: invalid edge ${a.edge}`);
                        continue;
                    }
                    // edge selects the axis; source_fraction overrides its usual 0/0.5/1 position.
                    if (a.source_fraction !== undefined && !Number.isFinite(a.source_fraction)) {
                        warnings.push(`${item.id}: invalid source fraction`);
                        continue;
                    }
                    if (a.guideline) {
                        if (!Object.prototype.hasOwnProperty.call(this.guidelines[axis], a.guideline)) {
                            warnings.push(`${item.id}: missing guideline ${a.guideline}`);
                            continue;
                        }
                    }
                    else {
                        if (!a.target || !byId.has(a.target)) {
                            warnings.push(`${item.id}: missing reference ${a.target ?? ""}`);
                            continue;
                        }
                        if (!a.target_edge || !((xEdges.includes(a.edge) && xEdges.includes(a.target_edge)) ||
                            (yEdges.includes(a.edge) && yEdges.includes(a.target_edge)))) {
                            warnings.push(`${item.id}: invalid or mismatched edges ${a.edge} and ${a.target_edge}`);
                            continue;
                        }
                        if (!ds.includes(a.target))
                            ds.push(a.target);
                    }
                    as.push(a);
                }
                deps.set(item.id, ds);
                valid.set(item.id, as);
            }
            const order = [], done = new Set();
            while (order.length < this.items.length) {
                let progressed = false;
                for (const item of this.items) {
                    if (!done.has(item.id) && deps.get(item.id).every(d => done.has(d))) {
                        done.add(item.id);
                        order.push(item.id);
                        progressed = true;
                    }
                }
                if (!progressed) {
                    const blocked = this.items.filter(i => !done.has(i.id)).map(i => i.id);
                    const reaches = (start, current, seen) => {
                        for (const next of deps.get(current)) {
                            if (next === start)
                                return true;
                            if (!seen.has(next)) {
                                seen.add(next);
                                if (reaches(start, next, seen))
                                    return true;
                            }
                        }
                        return false;
                    };
                    const cycle = blocked.filter(id => reaches(id, id, new Set([id])));
                    return { ok: false, error: `Dependency cycle: ${cycle.join(", ")}`, cycle, blocked, warnings };
                }
            }
            const boxes = Object.create(null);
            for (const id of order) {
                const item = byId.get(id), rect = { ...item.rect };
                for (const axis of ["x", "y"]) {
                    const names = axis === "x" ? xEdges : yEdges, sizeKey = axis === "x" ? "w" : "h";
                    const min = item.sizing[`min_${axis}`] ?? 0, max = item.sizing[`max_${axis}`] ?? Infinity;
                    const preferred = item.sizing[`preferred_${axis}`] ?? rect[sizeKey];
                    if (!Number.isFinite(min) || min < 0 || Number.isNaN(max) || max < min || !Number.isFinite(preferred) || preferred < 0)
                        return { ok: false, error: `${id}: invalid ${axis} sizing`, warnings };
                    const constraints = valid.get(id).map((a, i) => ({ a, i })).filter(({ a }) => names.includes(a.edge))
                        .sort((l, r) => Number(!!r.a.hard) - Number(!!l.a.hard) || (r.a.priority ?? 0) - (l.a.priority ?? 0) || l.i - r.i)
                        .map(({ a }) => ({ factor: a.source_fraction ?? (a.edge === names[0] ? 0 : a.edge === names[1] ? 1 : 0.5),
                        value: (a.guideline ? this.guidelines[axis === "x" ? "v" : "h"][a.guideline] : LayoutContainer.edge(boxes[a.target], a.target_edge)) + (a.offset ?? 0), hard: !!a.hard }));
                    let length = Math.max(min, Math.min(max, preferred)), origin = rect[axis];
                    if (constraints.length) {
                        const first = constraints[0], second = constraints.find(c => c.factor !== first.factor);
                        if (second)
                            length = Math.max(min, Math.min(max, (second.value - first.value) / (second.factor - first.factor)));
                        origin = first.value - first.factor * length;
                    }
                    for (const c of constraints) {
                        if (Math.abs(origin + c.factor * length - c.value) > 1e-5 * Math.max(1, Math.abs(c.value))) {
                            if (c.hard)
                                return { ok: false, error: `${id}: unsatisfied hard ${axis} attachment`, warnings };
                            warnings.push(`${id}: unsatisfied soft ${axis} attachment`);
                        }
                    }
                    rect[axis] = origin;
                    rect[sizeKey] = length;
                }
                boxes[id] = rect;
            }
            let content_bounds = { x: this.bounds.x, y: this.bounds.y, w: 0, h: 0 };
            if (this.items.length) {
                content_bounds = { ...boxes[this.items[0].id] };
                for (const item of this.items.slice(1)) {
                    const r = boxes[item.id], x = Math.min(content_bounds.x, r.x), y = Math.min(content_bounds.y, r.y);
                    content_bounds = { x, y, w: Math.max(content_bounds.x + content_bounds.w, r.x + r.w) - x,
                        h: Math.max(content_bounds.y + content_bounds.h, r.y + r.h) - y };
                }
            }
            return { ok: true, boxes, order, content_bounds, overflow: policy,
                clip_rect: policy === "clip" ? { ...this.bounds } : null, warnings };
        }
    }
    NCT.LayoutContainer = LayoutContainer;
    /** Element bounding boxes as named guidelines (offsets relative to parent origin). */
    class ElementRegistry {
        constructor() {
            this.boxes = {};
        }
        register_box(id, rect, baseline_frac = 0.5, baseline_offset) {
            this.boxes[id] = { rect, baseline_frac, baseline_offset };
            return this;
        }
        clear() { this.boxes = {}; return this; }
        has_box(id) { return id in this.boxes; }
        emit_into(s, origin = { x: 0, y: 0 }) {
            for (const id of Object.keys(this.boxes)) {
                const { rect, baseline_frac, baseline_offset } = this.boxes[id];
                s.add_v(`${id}.left`, { by_pt: rect.x - origin.x });
                s.add_v(`${id}.right`, { by_pt: rect.x + rect.w - origin.x });
                s.add_v(`${id}.centerX`, { by_pt: rect.x + rect.w / 2 - origin.x });
                s.add_h(`${id}.top`, { by_pt: rect.y - origin.y });
                s.add_h(`${id}.bottom`, { by_pt: rect.y + rect.h - origin.y });
                s.add_h(`${id}.centerY`, { by_pt: rect.y + rect.h / 2 - origin.y });
                s.add_h(`${id}.baseline`, { by_pt: rect.y + (baseline_offset ?? rect.h * baseline_frac) - origin.y });
            }
            return s;
        }
        to_scaffold(name = "Elements") {
            return this.emit_into(Scaffold.create(name));
        }
    }
    NCT.ElementRegistry = ElementRegistry;
    /** Paintable box bound to 4 guidelines of one scaffold. */
    class NBox {
        constructor(scaffold, left, right, top, bottom, style = {}, z = 0, padding = 0) {
            const pairs = [
                ["left", scaffold.v, left], ["right", scaffold.v, right],
                ["top", scaffold.h, top], ["bottom", scaffold.h, bottom],
            ];
            for (const [kind, dict, want] of pairs) {
                if (!(want in dict))
                    throw new Error(`unknown guideline ${kind}=${want}`);
            }
            this.scaffold = scaffold;
            this.edges = { left, right, top, bottom };
            this.style = { ...style };
            this.z = z;
            this.padding = padding;
        }
        static make(scaffold, left, right, top, bottom, style = {}, z = 0, padding = 0) {
            return new NBox(scaffold, left, right, top, bottom, style, z, padding);
        }
        layout(parent) {
            const r = this.scaffold.resolve(parent);
            const x1 = r.v[this.edges.left], x2 = r.v[this.edges.right];
            const y1 = r.h[this.edges.top], y2 = r.h[this.edges.bottom];
            return {
                x: Math.min(x1, x2) + this.padding,
                y: Math.min(y1, y2) + this.padding,
                w: Math.max(0, Math.abs(x2 - x1) - this.padding * 2),
                h: Math.max(0, Math.abs(y2 - y1) - this.padding * 2),
            };
        }
    }
    NCT.NBox = NBox;
    class BaselineGrid {
        static make(parent, interval, origin = 0, prefix = "baseline") {
            if (!Number.isFinite(interval) || interval <= 0 || !Number.isFinite(origin))
                throw new Error("Invalid baseline grid interval or origin");
            const grid = Scaffold.create("BaselineGrid"), first = Math.ceil(-origin / interval), last = Math.floor((parent.h - origin) / interval);
            for (let i = first; i <= last; i++)
                grid.add_h(`${prefix}${i}`, { by_pt: origin + i * interval });
            return grid;
        }
        static snap(position, parent_min, interval, origin = 0) {
            if (![position, parent_min, interval, origin].every(Number.isFinite) || interval <= 0)
                throw new Error("Invalid baseline snap input");
            return parent_min + origin + Math.floor((position - parent_min - origin) / interval + 0.5) * interval;
        }
    }
    NCT.BaselineGrid = BaselineGrid;
    /** Greedy flow/wrap pre-pass. Child sizes come from the text/font engine. */
    class FlowScaffold extends Scaffold {
        constructor() {
            super(...arguments);
            this.gutter = 0;
            this.row_gap = 0;
            this.align = "left";
            this.content_height = 0;
        }
        static make_flow(name, gutter = 0, row_gap = 0, align = "left") {
            const s = new FlowScaffold(name);
            s.gutter = gutter;
            s.row_gap = row_gap;
            s.align = align;
            return s;
        }
        layout_children(parent, child_sizes, baselines = [], cross_align = "top") {
            this.content_height = 0;
            for (const k of Object.keys(this.v))
                if (/^(item|col|row)\d+\./.test(k))
                    delete this.v[k];
            for (const k of Object.keys(this.h))
                if (/^(item|row)\d+\./.test(k))
                    delete this.h[k];
            const boxes = [];
            if (!child_sizes.length)
                return boxes;
            if (cross_align !== "top" && cross_align !== "baseline")
                throw new Error("cross_align must be top or baseline");
            baselines.forEach((b, i) => { if (i < child_sizes.length && b != null && (!Number.isFinite(b) || b < 0 || b > child_sizes[i].y))
                throw new Error("baseline must be between zero and child height"); });
            const avail = parent.w;
            const rows = [];
            let row = [];
            let row_w = 0;
            for (const [index, s] of child_sizes.entries()) {
                if (row.length && row_w + this.gutter + s.x > avail) {
                    rows.push(row);
                    row = [];
                    row_w = 0;
                }
                row.push({ size: s, index });
                row_w += (row.length > 1 ? this.gutter : 0) + s.x;
            }
            if (row.length)
                rows.push(row);
            let y = parent.y;
            rows.forEach((members, i) => {
                let row_h = 0, total_w = 0, ascent = 0, descent = 0;
                for (const m of members) {
                    const b = baselines[m.index] ?? m.size.y / 2;
                    ascent = Math.max(ascent, b);
                    descent = Math.max(descent, m.size.y - b);
                    row_h = Math.max(row_h, m.size.y);
                    total_w += m.size.x;
                }
                if (cross_align === "baseline")
                    row_h = ascent + descent;
                total_w += this.gutter * Math.max(members.length - 1, 0);
                let x = parent.x;
                if (this.align === "center")
                    x += (avail - total_w) / 2;
                else if (this.align === "right")
                    x += avail - total_w;
                this.add_v(`row${i}.left`, { by_pt: x - parent.x });
                this.add_v(`row${i}.right`, { by_pt: x - parent.x + total_w });
                this.add_h(`row${i}.top`, { by_pt: y - parent.y });
                this.add_h(`row${i}.bottom`, { by_pt: y - parent.y + row_h });
                if (cross_align === "baseline")
                    this.add_h(`row${i}.baseline`, { by_pt: y - parent.y + ascent });
                for (const member of members) {
                    const m = member.size, base = baselines[member.index] ?? m.y / 2;
                    const item_y = cross_align === "baseline" ? y + ascent - base : y;
                    const k = boxes.length;
                    this.add_v(`item${k}.left`, { by_pt: x - parent.x });
                    this.add_v(`item${k}.right`, { by_pt: x - parent.x + m.x });
                    this.add_h(`item${k}.top`, { by_pt: item_y - parent.y });
                    this.add_h(`item${k}.bottom`, { by_pt: item_y - parent.y + m.y });
                    boxes.push(NBox.make(this, `item${k}.left`, `item${k}.right`, `item${k}.top`, `item${k}.bottom`));
                    x += m.x + this.gutter;
                }
                y += row_h + this.row_gap;
            });
            this.content_height = y - parent.y - this.row_gap;
            return boxes;
        }
    }
    NCT.FlowScaffold = FlowScaffold;
    /** Greedy lines of caller-shaped fragments; caller chooses legal break boundaries. */
    class TextLineScaffold extends FlowScaffold {
        static make_text_lines(name, gap = 0, line_gap = 0) {
            const s = new TextLineScaffold(name);
            s.gutter = gap;
            s.row_gap = line_gap;
            return s;
        }
        layout_fragments(parent, fragments) {
            for (const key of Object.keys(this.h))
                if (/^line\d+\./.test(key))
                    delete this.h[key];
            for (const key of Object.keys(this.v))
                if (/^line\d+\./.test(key))
                    delete this.v[key];
            const boxes = this.layout_children(parent, fragments.map(f => f.size), fragments.map(f => f.baseline ?? null), "baseline");
            for (const key of Object.keys(this.h)) {
                const match = /^row(\d+)\.(top|bottom|baseline)$/.exec(key);
                if (match)
                    this.h[`line${match[1]}.${match[2]}`] = this.h[key];
            }
            for (const key of Object.keys(this.v)) {
                const match = /^row(\d+)\.(left|right)$/.exec(key);
                if (match)
                    this.v[`line${match[1]}.${match[2]}`] = this.v[key];
            }
            return boxes;
        }
    }
    NCT.TextLineScaffold = TextLineScaffold;
    /** Masonry: variable-height columns, shortest-column placement. */
    class MasonryScaffold extends Scaffold {
        constructor() {
            super(...arguments);
            this.column_count = 3;
            this.gutter = 8;
            this.row_gap = 8;
            this.content_height = 0;
        }
        static make_masonry(name, columns = 3, gutter = 8, row_gap = 8) {
            const s = new MasonryScaffold(name);
            s.column_count = Math.max(columns, 1);
            s.gutter = gutter;
            s.row_gap = row_gap;
            return s;
        }
        layout_children(parent, child_sizes) {
            this.content_height = 0;
            for (const k of Object.keys(this.v))
                if (/^(item|col)\d+\./.test(k))
                    delete this.v[k];
            for (const k of Object.keys(this.h))
                if (/^(item|row)\d+\./.test(k))
                    delete this.h[k];
            const boxes = [];
            if (!child_sizes.length || this.column_count <= 0)
                return boxes;
            const col_w = Math.max(0, (parent.w - this.gutter * (this.column_count - 1)) / this.column_count);
            for (let c = 0; c < this.column_count; c++) {
                this.add_v(`col${c}.left`, { by_pt: c * (col_w + this.gutter) });
                this.add_v(`col${c}.right`, { by_pt: c * (col_w + this.gutter) + col_w });
            }
            const next_y = Array(this.column_count).fill(0);
            child_sizes.forEach((sz, k) => {
                let best = 0;
                for (let c = 0; c < this.column_count; c++)
                    if (next_y[c] < next_y[best])
                        best = c;
                const scale = sz.x > 0 ? col_w / sz.x : 1;
                const hh = sz.y * scale;
                const y = next_y[best];
                const x = best * (col_w + this.gutter);
                this.add_v(`item${k}.left`, { by_pt: x });
                this.add_v(`item${k}.right`, { by_pt: x + col_w });
                this.add_h(`item${k}.top`, { by_pt: y });
                this.add_h(`item${k}.bottom`, { by_pt: y + hh });
                boxes.push(NBox.make(this, `item${k}.left`, `item${k}.right`, `item${k}.top`, `item${k}.bottom`));
                next_y[best] = y + hh + this.row_gap;
            });
            this.content_height = Math.max(0, Math.max(...next_y) - this.row_gap);
            return boxes;
        }
    }
    NCT.MasonryScaffold = MasonryScaffold;
    NCT.DEVICE_PROFILES = [
        { id: "phone", min_w: 0, columns: 4, inset_pt: 16, max_content_w: 640, size_class: "compact" },
        { id: "tablet", min_w: 700, columns: 8, inset_pt: 24, max_content_w: 960, size_class: "regular" },
        { id: "desktop", min_w: 1100, columns: 12, inset_pt: 32, max_content_w: 1200, size_class: "wide" },
    ];
    NCT.ZERO_SAFE = { top: 0, right: 0, bottom: 0, left: 0 };
    class Device {
        static pick(viewport, safe = NCT.ZERO_SAFE, profiles = NCT.DEVICE_PROFILES) {
            const content = {
                x: viewport.x + safe.left, y: viewport.y + safe.top,
                w: Math.max(0, viewport.w - safe.left - safe.right),
                h: Math.max(0, viewport.h - safe.top - safe.bottom),
            };
            let profile = profiles[0];
            for (const p of profiles)
                if (viewport.w >= p.min_w)
                    profile = p;
            const inner_w = Math.max(0, Math.min(content.w - profile.inset_pt * 2, profile.max_content_w));
            const cx = content.x + (content.w - inner_w) / 2;
            return {
                profile,
                orientation: viewport.w < viewport.h ? "portrait" : "landscape",
                viewport,
                content,
                contentArea: { x: cx, y: content.y, w: Math.max(0, inner_w), h: content.h },
            };
        }
        /** Scaffold stack for a viewport: safe → content → grid. Priorities ascend. */
        static scaffolds(viewport, safe = NCT.ZERO_SAFE, profiles = NCT.DEVICE_PROFILES) {
            const pick = Device.pick(viewport, safe, profiles);
            const sSafe = Scaffold.create("SafeArea")
                .add_v("left", { by_pt: pick.content.x - viewport.x })
                .add_v("right", { from_max_by_pt: viewport.w - (pick.content.x + pick.content.w - viewport.x) })
                .add_h("top", { by_pt: pick.content.y - viewport.y })
                .add_h("bottom", { from_max_by_pt: viewport.h - (pick.content.y + pick.content.h - viewport.y) });
            sSafe.set_priority(1);
            const sContent = Scaffold.create("ContentArea")
                .add_v("left", { by_pt: pick.contentArea.x - viewport.x })
                .add_v("right", { from_max_by_pt: viewport.w - (pick.contentArea.x + pick.contentArea.w - viewport.x) })
                .add_h("top", { by_pt: pick.contentArea.y - viewport.y })
                .add_h("bottom", { from_max_by_pt: viewport.h - (pick.contentArea.y + pick.contentArea.h - viewport.y) });
            sContent.set_priority(2);
            const sGrid = Scaffold.create("Grid" + pick.profile.columns);
            for (let i = 0; i <= pick.profile.columns; i++)
                sGrid.add_v(`c${i}`, { by_pt: pick.contentArea.x - viewport.x + pick.contentArea.w * i / pick.profile.columns });
            sGrid.set_priority(3);
            return { pick, set: ScaffoldSet.merge([sSafe, sContent, sGrid]) };
        }
        /** Aspect-box rule: clamp to column width, scale height by ratio.
         *  Measurement is an input like text measurement, never a layout mode. */
        static measureImage(natW, natH, colW) {
            if (natW <= 0 || natH <= 0 || colW <= 0)
                return { x: 0, y: 0 };
            return { x: colW, y: colW * (natH / natW) };
        }
    }
    NCT.Device = Device;
    /** Staggered grid with per-child column spans. */
    class StaggeredScaffold extends Scaffold {
        constructor() {
            super(...arguments);
            this.column_count = 4;
            this.gutter = 8;
            this.row_gap = 8;
            this.content_height = 0;
        }
        static make_staggered(name, columns = 4, gutter = 8, row_gap = 8) {
            const s = new StaggeredScaffold(name);
            s.column_count = Math.max(columns, 1);
            s.gutter = gutter;
            s.row_gap = row_gap;
            return s;
        }
        layout_children(parent, child_sizes, spans = []) {
            this.content_height = 0;
            for (const k of Object.keys(this.v))
                if (/^(item|col)\d+\./.test(k))
                    delete this.v[k];
            for (const k of Object.keys(this.h))
                if (/^(item|row)\d+\./.test(k))
                    delete this.h[k];
            const boxes = [];
            if (!child_sizes.length)
                return boxes;
            const col_w = Math.max(0, (parent.w - this.gutter * (this.column_count - 1)) / this.column_count);
            let y = 0, col = 0, row_h = 0;
            child_sizes.forEach((sz, k) => {
                let span = k < spans.length ? spans[k] : 1;
                span = Math.max(1, Math.min(span, this.column_count));
                if (col + span > this.column_count) {
                    y += row_h + this.row_gap;
                    col = 0;
                    row_h = 0;
                }
                const w = col_w * span + this.gutter * (span - 1);
                const x = col * (col_w + this.gutter);
                this.add_v(`item${k}.left`, { by_pt: x });
                this.add_v(`item${k}.right`, { by_pt: x + w });
                this.add_h(`item${k}.top`, { by_pt: y });
                this.add_h(`item${k}.bottom`, { by_pt: y + sz.y });
                boxes.push(NBox.make(this, `item${k}.left`, `item${k}.right`, `item${k}.top`, `item${k}.bottom`));
                row_h = Math.max(row_h, sz.y);
                col += span;
                if (col >= this.column_count) {
                    y += row_h + this.row_gap;
                    col = 0;
                    row_h = 0;
                }
            });
            this.content_height = y + row_h - (col === 0 ? this.row_gap : 0);
            return boxes;
        }
    }
    NCT.StaggeredScaffold = StaggeredScaffold;
})(NCT || (NCT = {}));
