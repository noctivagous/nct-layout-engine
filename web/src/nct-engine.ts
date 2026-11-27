/**
 * nct-engine — TypeScript port of the NCT guideline layout engine.
 * Mirrors ../godot/*.gd (the Godot platform port) exactly:
 * guideline / scaffold / scaffold_set / element_registry / nbox /
 * flow / masonry / staggered scaffolds.
 * Compiled to a classic script exposing the `NCT` global (see web/ demos).
 */

namespace NCT {
  export interface Rect { x: number; y: number; w: number; h: number }
  export type Spec =
    | { by_pt: number }
    | { from_max_by_pt: number }
    | { by_frac: number }
    | { from_max_by_frac: number };

  export interface GuidelineOpts { growable?: boolean; max_shift?: number }

  export class Guideline {
    axis: "v" | "h";
    spec: Spec;
    growable: boolean;
    max_shift: number;

    constructor(axis: "v" | "h", spec: Spec, opts: GuidelineOpts = {}) {
      const keys = ["by_pt", "from_max_by_pt", "by_frac", "from_max_by_frac"];
      const used = keys.filter((k) => k in (spec as Record<string, number>));
      if (axis !== "v" && axis !== "h") throw new Error("axis must be v|h");
      if (used.length !== 1) throw new Error("spec needs exactly one key");
      this.axis = axis;
      this.spec = { ...spec };
      this.growable = opts.growable ?? false;
      this.max_shift = opts.max_shift ?? Infinity;
    }

    static make(axis: "v" | "h", spec: Spec, opts: GuidelineOpts = {}): Guideline {
      return new Guideline(axis, spec, opts);
    }

    resolve(parent_min: number, parent_size: number): number {
      const s = this.spec as Record<string, number>;
      if ("by_pt" in s) return parent_min + s.by_pt;
      if ("from_max_by_pt" in s) return parent_min + parent_size - s.from_max_by_pt;
      if ("by_frac" in s) return parent_min + parent_size * s.by_frac;
      return parent_min + parent_size * (1 - s.from_max_by_frac);
    }

    request_shift(delta_pt: number): { accepted: boolean; applied: number; clip: boolean } {
      if (!this.growable) return { accepted: false, applied: 0, clip: true };
      const applied = Math.max(-this.max_shift, Math.min(this.max_shift, delta_pt));
      const s = this.spec as Record<string, number>;
      if ("by_pt" in s) s.by_pt += applied;
      else if ("from_max_by_pt" in s) s.from_max_by_pt -= applied;
      else return { accepted: false, applied: 0, clip: true };
      return { accepted: true, applied, clip: false };
    }
  }

  export type EdgeStyle = Partial<Record<"left" | "right" | "top" | "bottom" | "any", string>>;
  export interface BoxStyle { background?: string; corner_radius?: number; border?: string }

  export class Scaffold {
    name: string;
    v: Record<string, Guideline> = {};
    h: Record<string, Guideline> = {};
    edge_style: EdgeStyle | null = null;
    box_style: BoxStyle = {};
    priority = 0;

    constructor(name: string) { this.name = name; }
    static create(name: string): Scaffold { return new Scaffold(name); }

    add_v(line: string, spec: Spec, opts: GuidelineOpts = {}): this {
      this.v[line] = Guideline.make("v", spec, opts);
      return this;
    }
    add_h(line: string, spec: Spec, opts: GuidelineOpts = {}): this {
      this.h[line] = Guideline.make("h", spec, opts);
      return this;
    }
    set_edge_style(style: EdgeStyle | string): this {
      if (typeof style === "string") {
        this.edge_style = { left: style, right: style, top: style, bottom: style };
      } else {
        this.edge_style = { ...style };
      }
      return this;
    }
    set_box_style(style: BoxStyle): this {
      Object.assign(this.box_style, style);
      return this;
    }
    set_priority(p: number): this { this.priority = p; return this; }

    resolve(parent: Rect): { v: Record<string, number>; h: Record<string, number> } {
      const v: Record<string, number> = {};
      const h: Record<string, number> = {};
      for (const k of Object.keys(this.v)) v[k] = this.v[k].resolve(parent.x, parent.w);
      for (const k of Object.keys(this.h)) h[k] = this.h[k].resolve(parent.y, parent.h);
      return { v, h };
    }

    outer_edges(): { left: string; right: string; top: string; bottom: string } {
      const vk = Object.keys(this.v);
      const hk = Object.keys(this.h);
      return {
        left: "left" in this.v ? "left" : vk[0],
        right: "right" in this.v ? "right" : vk[vk.length - 1],
        top: "top" in this.h ? "top" : hk[0],
        bottom: "bottom" in this.h ? "bottom" : hk[hk.length - 1],
      };
    }

    layout_box(parent: Rect): Rect {
      const r = this.resolve(parent);
      const e = this.outer_edges();
      const x1 = r.v[e.left], x2 = r.v[e.right];
      const y1 = r.h[e.top], y2 = r.h[e.bottom];
      return { x: Math.min(x1, x2), y: Math.min(y1, y2), w: Math.abs(x2 - x1), h: Math.abs(y2 - y1) };
    }

    split_columns(prefix: string, weights: number[], gutter_frac = 0): this {
      const total = weights.reduce((a, b) => a + b, 0);
      if (total <= 0) return this;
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

    split_rows(prefix: string, weights: number[], gutter_frac = 0): this {
      const total = weights.reduce((a, b) => a + b, 0);
      if (total <= 0) return this;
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

    apply_fixed_grid(parent: Rect, interval_pt: number, prefix = "fixed"): this {
      const n = Math.floor(parent.w / interval_pt);
      for (let i = 0; i <= n; i++) this.add_v(`${prefix}${i}`, { by_pt: i * interval_pt });
      return this;
    }

    subdivide_grid(prefix: string, cols: number, rows: number,
      col_weights: number[] = [], row_weights: number[] = [], gutter_frac = 0): this {
      const cw = col_weights.length ? [...col_weights] : Array(cols).fill(1);
      const rw = row_weights.length ? [...row_weights] : Array(rows).fill(1);
      this.split_columns(`${prefix}col`, cw, gutter_frac);
      this.split_rows(`${prefix}row`, rw, gutter_frac);
      return this;
    }

    static inset_frame(name: string, inset_pt: number): Scaffold {
      return Scaffold.create(name)
        .add_v("left", { by_pt: inset_pt })
        .add_v("right", { from_max_by_pt: inset_pt })
        .add_h("top", { by_pt: inset_pt })
        .add_h("bottom", { from_max_by_pt: inset_pt });
    }
    static safe_area(inset_pt = 24): Scaffold {
      return Scaffold.inset_frame("SafeArea", inset_pt);
    }
    static columns(name: string, count: number): Scaffold {
      const s = Scaffold.create(name);
      for (let i = 0; i <= count; i++) s.add_v(`c${i}`, { by_frac: i / count });
      s.add_h("top", { by_frac: 0 }).add_h("bottom", { by_frac: 1 });
      return s;
    }
  }

  /** Layered scaffolds: same line name resolves to the highest priority. */
  export class ScaffoldSet {
    static merge(scaffolds: Scaffold[]): Scaffold {
      const out = Scaffold.create("Merged");
      const pv: Record<string, number> = {};
      const ph: Record<string, number> = {};
      for (const s of scaffolds) {
        for (const k of Object.keys(s.v)) {
          if (!(k in pv) || s.priority > pv[k]) { out.v[k] = s.v[k]; pv[k] = s.priority; }
        }
        for (const k of Object.keys(s.h)) {
          if (!(k in ph) || s.priority > ph[k]) { out.h[k] = s.h[k]; ph[k] = s.priority; }
        }
      }
      return out;
    }
    static resolve_layered(parent: Rect, scaffolds: Scaffold[]) {
      return ScaffoldSet.merge(scaffolds).resolve(parent);
    }
  }

  /** Element bounding boxes as named guidelines (offsets relative to parent origin). */
  export class ElementRegistry {
    private boxes: Record<string, { rect: Rect; baseline_frac: number }> = {};
    register_box(id: string, rect: Rect, baseline_frac = 0.8): this {
      this.boxes[id] = { rect, baseline_frac };
      return this;
    }
    clear(): this { this.boxes = {}; return this; }
    has_box(id: string): boolean { return id in this.boxes; }
    emit_into(s: Scaffold, origin: { x: number; y: number } = { x: 0, y: 0 }): Scaffold {
      for (const id of Object.keys(this.boxes)) {
        const { rect, baseline_frac } = this.boxes[id];
        s.add_v(`${id}.left`, { by_pt: rect.x - origin.x });
        s.add_v(`${id}.right`, { by_pt: rect.x + rect.w - origin.x });
        s.add_v(`${id}.centerX`, { by_pt: rect.x + rect.w / 2 - origin.x });
        s.add_h(`${id}.top`, { by_pt: rect.y - origin.y });
        s.add_h(`${id}.bottom`, { by_pt: rect.y + rect.h - origin.y });
        s.add_h(`${id}.centerY`, { by_pt: rect.y + rect.h / 2 - origin.y });
        s.add_h(`${id}.baseline`, { by_pt: rect.y + rect.h * baseline_frac - origin.y });
      }
      return s;
    }
    to_scaffold(name = "Elements"): Scaffold {
      return this.emit_into(Scaffold.create(name));
    }
  }

  /** Paintable box bound to 4 guidelines of one scaffold. */
  export class NBox {
    scaffold: Scaffold;
    edges: { left: string; right: string; top: string; bottom: string };
    style: BoxStyle;
    z: number;
    padding: number;

    constructor(scaffold: Scaffold, left: string, right: string, top: string, bottom: string,
      style: BoxStyle = {}, z = 0, padding = 0) {
      const pairs: Array<[string, Record<string, Guideline>, string]> = [
        ["left", scaffold.v, left], ["right", scaffold.v, right],
        ["top", scaffold.h, top], ["bottom", scaffold.h, bottom],
      ];
      for (const [kind, dict, want] of pairs) {
        if (!(want in dict)) throw new Error(`unknown guideline ${kind}=${want}`);
      }
      this.scaffold = scaffold;
      this.edges = { left, right, top, bottom };
      this.style = { ...style };
      this.z = z;
      this.padding = padding;
    }

    static make(scaffold: Scaffold, left: string, right: string, top: string, bottom: string,
      style: BoxStyle = {}, z = 0, padding = 0): NBox {
      return new NBox(scaffold, left, right, top, bottom, style, z, padding);
    }

    layout(parent: Rect): Rect {
      const r = this.scaffold.resolve(parent);
      const x1 = r.v[this.edges.left], x2 = r.v[this.edges.right];
      const y1 = r.h[this.edges.top], y2 = r.h[this.edges.bottom];
      return {
        x: Math.min(x1, x2) + this.padding,
        y: Math.min(y1, y2) + this.padding,
        w: Math.abs(x2 - x1) - this.padding * 2,
        h: Math.abs(y2 - y1) - this.padding * 2,
      };
    }
  }

  /** Greedy flow/wrap pre-pass. Child sizes come from the text/font engine. */
  export class FlowScaffold extends Scaffold {
    gutter = 0;
    row_gap = 0;
    align: "left" | "center" | "right" = "left";
    content_height = 0;

    static make_flow(name: string, gutter = 0, row_gap = 0,
      align: "left" | "center" | "right" = "left"): FlowScaffold {
      const s = new FlowScaffold(name);
      s.gutter = gutter; s.row_gap = row_gap; s.align = align;
      return s;
    }

    layout_children(parent: Rect, child_sizes: Array<{ x: number; y: number }>): NBox[] {
      this.content_height = 0;
      const boxes: NBox[] = [];
      if (!child_sizes.length) return boxes;
      const avail = parent.w;
      const rows: Array<Array<{ x: number; y: number }>> = [];
      let row: Array<{ x: number; y: number }> = [];
      let row_w = 0;
      for (const s of child_sizes) {
        if (row.length && row_w + this.gutter + s.x > avail) { rows.push(row); row = []; row_w = 0; }
        row.push(s);
        row_w += (row.length > 1 ? this.gutter : 0) + s.x;
      }
      if (row.length) rows.push(row);
      let y = parent.y;
      rows.forEach((members, i) => {
        let row_h = 0, total_w = 0;
        for (const m of members) { row_h = Math.max(row_h, m.y); total_w += m.x; }
        total_w += this.gutter * Math.max(members.length - 1, 0);
        let x = parent.x;
        if (this.align === "center") x += (avail - total_w) / 2;
        else if (this.align === "right") x += avail - total_w;
        this.add_h(`row${i}.top`, { by_pt: y - parent.y });
        this.add_h(`row${i}.bottom`, { by_pt: y - parent.y + row_h });
        for (const m of members) {
          const k = boxes.length;
          this.add_v(`item${k}.left`, { by_pt: x - parent.x });
          this.add_v(`item${k}.right`, { by_pt: x - parent.x + m.x });
          this.add_h(`item${k}.top`, { by_pt: y - parent.y });
          this.add_h(`item${k}.bottom`, { by_pt: y - parent.y + m.y });
          boxes.push(NBox.make(this, `item${k}.left`, `item${k}.right`, `item${k}.top`, `item${k}.bottom`));
          x += m.x + this.gutter;
        }
        y += row_h + this.row_gap;
      });
      this.content_height = y - parent.y - this.row_gap;
      return boxes;
    }
  }

  /** Masonry: variable-height columns, shortest-column placement. */
  export class MasonryScaffold extends Scaffold {
    column_count = 3;
    gutter = 8;
    row_gap = 8;
    content_height = 0;

    static make_masonry(name: string, columns = 3, gutter = 8, row_gap = 8): MasonryScaffold {
      const s = new MasonryScaffold(name);
      s.column_count = Math.max(columns, 1);
      s.gutter = gutter; s.row_gap = row_gap;
      return s;
    }

    layout_children(parent: Rect, child_sizes: Array<{ x: number; y: number }>): NBox[] {
      this.content_height = 0;
      const boxes: NBox[] = [];
      if (!child_sizes.length || this.column_count <= 0) return boxes;
      const col_w = (parent.w - this.gutter * (this.column_count - 1)) / this.column_count;
      for (let c = 0; c < this.column_count; c++) {
        this.add_v(`col${c}.left`, { by_pt: c * (col_w + this.gutter) });
        this.add_v(`col${c}.right`, { by_pt: c * (col_w + this.gutter) + col_w });
      }
      const next_y: number[] = Array(this.column_count).fill(0);
      child_sizes.forEach((sz, k) => {
        let best = 0;
        for (let c = 0; c < this.column_count; c++) if (next_y[c] < next_y[best]) best = c;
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

  /** Device convention: viewport-in, scaffolds-out.
   *  The engine never names devices; Device.pick() maps a viewport rect +
   *  safe insets to a profile, orientation and size class. Orientation is
   *  derived (w < h → portrait). Breakpoints swap scaffold SETS while
   *  guideline names stay stable, so children never know the layout changed.
   *  Layer order (low→high priority): SafeArea < ContentArea < grid < content.
   */
  export interface DeviceSafe { top: number; right: number; bottom: number; left: number }
  export interface DeviceProfile {
    id: string; min_w: number; columns: number; inset_pt: number;
    max_content_w: number; size_class: "compact" | "regular" | "wide";
  }
  export interface DevicePick {
    profile: DeviceProfile;
    orientation: "portrait" | "landscape";
    viewport: Rect;
    content: Rect;      // viewport minus safe insets
    contentArea: Rect;  // content minus profile inset + max-width centering
  }

  export const DEVICE_PROFILES: DeviceProfile[] = [
    { id: "phone", min_w: 0, columns: 4, inset_pt: 16, max_content_w: 640, size_class: "compact" },
    { id: "tablet", min_w: 700, columns: 8, inset_pt: 24, max_content_w: 960, size_class: "regular" },
    { id: "desktop", min_w: 1100, columns: 12, inset_pt: 32, max_content_w: 1200, size_class: "wide" },
  ];
  export const ZERO_SAFE: DeviceSafe = { top: 0, right: 0, bottom: 0, left: 0 };

  export class Device {
    static pick(viewport: Rect, safe: DeviceSafe = ZERO_SAFE,
      profiles: DeviceProfile[] = DEVICE_PROFILES): DevicePick {
      const content = {
        x: viewport.x + safe.left, y: viewport.y + safe.top,
        w: Math.max(0, viewport.w - safe.left - safe.right),
        h: Math.max(0, viewport.h - safe.top - safe.bottom),
      };
      let profile = profiles[0];
      for (const p of profiles) if (viewport.w >= p.min_w) profile = p;
      const inner_w = Math.min(content.w - profile.inset_pt * 2, profile.max_content_w);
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
    static scaffolds(viewport: Rect, safe: DeviceSafe = ZERO_SAFE,
      profiles: DeviceProfile[] = DEVICE_PROFILES): { pick: DevicePick; set: Scaffold } {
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
      const sGrid = Scaffold.columns("Grid" + pick.profile.columns, pick.profile.columns);
      sGrid.set_priority(3);
      return { pick, set: ScaffoldSet.merge([sSafe, sContent, sGrid]) };
    }

    /** Aspect-box rule: clamp to column width, scale height by ratio.
     *  Measurement is an input like text measurement, never a layout mode. */
    static measureImage(natW: number, natH: number, colW: number): { x: number; y: number } {
      if (natW <= 0 || natH <= 0 || colW <= 0) return { x: 0, y: 0 };
      return { x: colW, y: colW * (natH / natW) };
    }
  }

  /** Staggered grid with per-child column spans. */
  export class StaggeredScaffold extends Scaffold {
    column_count = 4;
    gutter = 8;
    row_gap = 8;
    content_height = 0;

    static make_staggered(name: string, columns = 4, gutter = 8, row_gap = 8): StaggeredScaffold {
      const s = new StaggeredScaffold(name);
      s.column_count = Math.max(columns, 1);
      s.gutter = gutter; s.row_gap = row_gap;
      return s;
    }

    layout_children(parent: Rect, child_sizes: Array<{ x: number; y: number }>, spans: number[] = []): NBox[] {
      this.content_height = 0;
      const boxes: NBox[] = [];
      if (!child_sizes.length) return boxes;
      const col_w = (parent.w - this.gutter * (this.column_count - 1)) / this.column_count;
      let y = 0, col = 0, row_h = 0;
      child_sizes.forEach((sz, k) => {
        let span = k < spans.length ? spans[k] : 1;
        span = Math.max(1, Math.min(span, this.column_count));
        if (col + span > this.column_count) { y += row_h + this.row_gap; col = 0; row_h = 0; }
        const w = col_w * span + this.gutter * (span - 1);
        const x = col * (col_w + this.gutter);
        this.add_v(`item${k}.left`, { by_pt: x });
        this.add_v(`item${k}.right`, { by_pt: x + w });
        this.add_h(`item${k}.top`, { by_pt: y });
        this.add_h(`item${k}.bottom`, { by_pt: y + sz.y });
        boxes.push(NBox.make(this, `item${k}.left`, `item${k}.right`, `item${k}.top`, `item${k}.bottom`));
        row_h = Math.max(row_h, sz.y);
        col += span;
        if (col >= this.column_count) { y += row_h + this.row_gap; col = 0; row_h = 0; }
      });
      this.content_height = y + row_h;
      return boxes;
    }
  }
}
