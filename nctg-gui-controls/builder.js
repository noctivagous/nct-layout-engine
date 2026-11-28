/* NCTG GUI Builder — palette + resizable stage + arrange/play.
 * Stage chrome (columns, content area, profile) comes from the NCT engine. */
(function () {
  var K = Studio;
  var canvas = document.getElementById("stage"), wrap = document.getElementById("wrap");
  var g = canvas.getContext("2d"), DPR = window.devicePixelRatio || 1;
  var STORE = "nctg-builder-v2", SNAP = 8;
  var presetId = "starter";
  function storeKey() { return STORE + ":" + presetId; }

  var KINDS = [
    { kind: "fader", label: "Tall Fader", dw: 90, dh: 270, make: function () { return K.Fader("GAIN", function (v) { return v < 0.03 ? "-inf" : (v * 80 - 60).toFixed(1); }); } },
    { kind: "knob", label: "Knob", dw: 110, dh: 140, make: function () { return K.Knob("CUTOFF", function (v) { return Math.round(v * 127); }, 0); } },
    { kind: "knobDet", label: "Knob Detent", dw: 110, dh: 140, make: function () { return K.Knob("MODE", function (v) { return Math.round(v * 11); }, 12); } },
    { kind: "vu", label: "VU Meter", dw: 64, dh: 200, make: function () { return K.VU("BUS"); } },
    { kind: "smr", label: "Solo/Mute/Rec", dw: 150, dh: 44, make: function () { return K.SMR(); } },
    { kind: "trim", label: "Trim", dw: 220, dh: 56, make: function () { return K.Trim("PAN"); } },
    { kind: "segs", label: "Segmented", dw: 280, dh: 52, make: function () { return K.Seg(["SINE", "SAW", "SQR", "NOISE"], false); } },
    { kind: "segm", label: "Segmented N", dw: 280, dh: 52, make: function () { return K.Seg(["C", "E", "G", "Bb"], true); } },
    { kind: "pad", label: "Drum Pad", dw: 110, dh: 130, make: function () { return K.Pad("KICK"); } },
    { kind: "tr", label: "TR Sequencer", dw: 520, dh: 220, make: function () { return K.TR(6, 16); } },
    { kind: "adsr", label: "ADSR", dw: 420, dh: 200, make: function () { return K.ADSR(); } },
    { kind: "eq", label: "EQ Curve", dw: 420, dh: 200, make: function () { return K.EQ(); } },
    { kind: "wave", label: "Wave Scrub", dw: 340, dh: 110, make: function () { return K.Wave(); } },
    { kind: "scrub", label: "Value Scrub", dw: 200, dh: 64, make: function () { return K.Scrub("RATE", 20, 2000, " Hz"); } },
    { kind: "jog", label: "Jog Wheel", dw: 150, dh: 170, make: function () { return K.Jog(); } },
  { kind: "flowbox", label: "Flow Box", dw: 420, dh: 190, layout: { type: "flow", gutter: 8, gap: 10, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "masonrybox", label: "Masonry Box", dw: 420, dh: 260, layout: { type: "masonry", columns: 3, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "staggerbox", label: "Stagger Box", dw: 460, dh: 220, layout: { type: "stagger", columns: 4, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "columnsbox", label: "Columns Box", dw: 460, dh: 240, layout: { type: "columns", columns: 3, gutter: 12, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "stackbox", label: "Stack Box", dw: 300, dh: 260, layout: { type: "stack", gutter: 0, gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "windowbox", label: "Window", dw: 360, dh: 260, layout: { type: "window", gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "tabsbox", label: "Tabs", dw: 460, dh: 240, layout: { type: "tabs", tabs: ["EDIT", "MIX", "MOD", "FX"], tab: 0, gutter: 8, gap: 8, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "headline", label: "Headline", dw: 420, dh: 64, make: function () { return K.TextBlock("Guideline Gazette", true); }, group: "PRINT" },
  { kind: "bodytext", label: "Body Text", dw: 300, dh: 150, make: function () { return K.TextBlock("Every element on this page is attached to a named guideline. Layout is measurement plus lines — nothing else.", false); }, group: "PRINT" },
  { kind: "imagewell", label: "Image Well", dw: 320, dh: 180, make: function () { return K.ImageWell("16:9", "IMAGE"); }, group: "PRINT" },
  ];
  function kindOf(k) { return KINDS.filter(function (d) { return d.kind === k; })[0]; }

  var stage = { x: 40, y: 30, w: 900, h: 640 };
  var items = [], selected = null, mode = "arrange", snap = true, uid = 0;
  var drag = null, cascade = 0;

  function sn(v) { return snap ? Math.round(v / SNAP) * SNAP : Math.round(v); }
  function save() {
    try {
      localStorage.setItem(STORE, JSON.stringify(items.map(function (it) {
        return { kind: it.kind, x: it.x, y: it.y, w: it.w, h: it.h };
      })));
    } catch (e) { /* ignore */ }
  }
  function load() {
    try {
      var doc = JSON.parse(localStorage.getItem(storeKey()) || "null");
      if (doc && doc.stage) { stage.w = doc.stage.w; stage.h = doc.stage.h; }
      var arr = doc && doc.items ? doc.items : doc;
      if (!Array.isArray(arr) || !arr.length) return false;
      // pass 1: layouts + free items; pass 2: children (parents must exist)
      var fresh = [];
      arr.forEach(function (d) {
        if (!kindOf(d.kind)) { fresh.push(null); return; }
        if (d.parentIdx != null && d.parentIdx >= 0) { fresh.push(null); return; } // pass 2
        var it = place(d.kind, d.x, d.y, d.w, d.h, true);
        if (d.props && it.layout) it.layout = d.props;
        if (d.text !== undefined && it.ctl) it.ctl.text = d.text;
        if (d.aspect !== undefined && it.ctl) it.ctl.aspect = d.aspect;
        fresh.push(it);
      });
      // children grouped by parent, placed in reading order so the reflow
      // reproduces the saved arrangement instead of document order
      var kids = [];
      arr.forEach(function (d, i) {
        if (!kindOf(d.kind) || d.parentIdx == null || d.parentIdx < 0) return;
        kids.push({ d: d, i: i });
      });
      kids.sort(function (a, b) {
        if (a.d.parentIdx !== b.d.parentIdx) return a.d.parentIdx - b.d.parentIdx;
        if ((a.d.y || 0) !== (b.d.y || 0)) return (a.d.y || 0) - (b.d.y || 0);
        return (a.d.x || 0) - (b.d.x || 0);
      });
      kids.forEach(function (k) {
        var d = k.d;
        var L = fresh[d.parentIdx];
        if (!L || !L.members) return;
        var nc = place(d.kind, d.x, d.y, d.w, d.h, true, { parent: L.id, text: d.text, aspect: d.aspect });
        if (nc && d.tabPage) nc.tabPage = d.tabPage;
      });
      items.forEach(function (it) { if (it.members) relayout(it); });
      return true;
    } catch (e) { return false; }
  }
  function place(kind, x, y, w, h, quiet, extra) {
    var def = kindOf(kind);
    extra = extra || {};
    var it = { id: ++uid, kind: kind, label: def.label, x: sn(x), y: sn(y),
      w: Math.max(60, w || def.dw), h: Math.max(40, h || def.dh),
      ctl: def.make ? def.make() : null,
      layout: def.layout ? JSON.parse(JSON.stringify(def.layout)) : null,
      members: def.layout ? [] : null,
      parent: extra.parent || null };
    if (extra.text !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.text = extra.text;
    if (extra.aspect !== undefined && it.ctl && it.ctl.kind === "image") it.ctl.aspect = extra.aspect;
    items.push(it); selected = it;
    if (it.parent) { var L = byId(it.parent); if (L && L.members) { L.members.push(it.id); relayout(L); } }
    if (!quiet) save();
    refreshInspector();
    return it;
  }
  function byId(id) { return items.filter(function (i) { return i.id === id; })[0] || null; }
  function parentLayoutOf(it) { return it.parent == null ? null : byId(it.parent); }
  function visibleChild(it) {
    if (!it.parent) return true;
    var L = byId(it.parent);
    if (!L || !L.layout || L.layout.type !== "tabs") return true;
    return (it.tabPage || 0) === (L.layout.tab || 0);
  }
  // scene trees: collapsed state, top-level items, ancestor chain
  var collapsedTree = {};
  function treeRoots() { return items.filter(function (it) { return it.parent == null; }); }
  function treeAncestors(it) {
    var chain = [], cur = it;
    while (cur && cur.parent != null) { cur = byId(cur.parent); if (cur) chain.unshift(cur.id); else break; }
    return chain;
  }
  function treeNodeEl(it, depth) {
    var kids = it.layout ? memsOf(it) : [];
    var row = document.createElement("div");
    row.className = "tnode" + (selected === it ? " sel" : "") + (visibleChild(it) ? "" : " dim");
    row.style.paddingLeft = (4 + depth * 14) + "px";
    var tw = document.createElement("span");
    tw.className = "tw"; tw.textContent = kids.length ? (collapsedTree[it.id] ? "▸" : "▾") : "·";
    if (kids.length) {
      tw.addEventListener("click", function (e) {
        e.stopPropagation();
        if (collapsedTree[it.id]) delete collapsedTree[it.id]; else collapsedTree[it.id] = 1;
        refreshInspector();
      });
    }
    row.appendChild(tw);
    var lb = document.createElement("span"); lb.className = "tlabel"; lb.textContent = it.label; row.appendChild(lb);
    var kd = document.createElement("span"); kd.className = "tkind";
    kd.textContent = it.tabPage ? it.kind + " ·p" + it.tabPage : it.kind;
    row.appendChild(kd);
    row.addEventListener("click", function () { selected = it; refreshInspector(); });
    return { row: row, kids: kids };
  }
  function appendTree(box, list, depth, forceOpen) {
    list.forEach(function (it) {
      var n = treeNodeEl(it, depth);
      box.appendChild(n.row);
      if (n.kids.length && (forceOpen || !collapsedTree[it.id])) appendTree(box, n.kids, depth + 1, forceOpen);
    });
  }
  function refreshScene() {
    var alive = {};
    items.forEach(function (it) { alive[it.id] = 1; });
    Object.keys(collapsedTree).forEach(function (id) { if (!alive[id]) delete collapsedTree[id]; });
    if (selected) treeAncestors(selected).forEach(function (id) { delete collapsedTree[id]; });
    var sec = document.createElement("div");
    sec.innerHTML = "<h2>SCENE</h2>";
    var lab = document.createElement("label");
    lab.innerHTML = "<span style='width:44px'>Canvas</span>";
    var sel = document.createElement("select");
    PRESETS.forEach(function (P) {
      var o = document.createElement("option");
      o.value = P.id; o.textContent = P.label; if (P.id === presetId) o.selected = true;
      sel.appendChild(o);
    });
    sel.addEventListener("change", function () { if (sel.value !== presetId) switchPreset(sel.value); });
    lab.appendChild(sel); sec.appendChild(lab);
    var h1 = document.createElement("div"); h1.className = "tsub"; h1.textContent = "CANVAS TREE"; sec.appendChild(h1);
    var box1 = document.createElement("div"); box1.className = "treebox";
    appendTree(box1, treeRoots(), 0, false);
    sec.appendChild(box1);
    var h2 = document.createElement("div"); h2.className = "tsub"; h2.textContent = "OBJECT TREE"; sec.appendChild(h2);
    var box2 = document.createElement("div"); box2.className = "treebox";
    if (!selected) {
      var em = document.createElement("div"); em.className = "hint";
      em.textContent = "No selection — select a control or layout to see its tree.";
      box2.appendChild(em);
    } else if (selected.layout) {
      appendTree(box2, memsOf(selected), 0, true);
    } else {
      box2.appendChild(treeNodeEl(selected, 0).row);
    }
    sec.appendChild(box2);
    insp.appendChild(sec);
  }
  function deleteItem(it) {
    if (it.layout) memsOf(it).forEach(function (m) { m.parent = null; });
    if (it.parent) { var PL = byId(it.parent); items.splice(items.indexOf(it), 1); if (PL) relayout(PL); }
    else items.splice(items.indexOf(it), 1);
    if (selected === it) selected = null;
    save(); refreshInspector();
  }
  function save() {
    try {
      var idx = {}; items.forEach(function (it, i) { idx[it.id] = i; });
      localStorage.setItem(storeKey(), JSON.stringify({
        stage: { w: stage.w, h: stage.h },
        items: items.map(function (it) {
          var d = { kind: it.kind, x: it.x, y: it.y, w: it.w, h: it.h,
            parentIdx: it.parent == null ? -1 : idx[it.parent],
            tabPage: it.tabPage || 0 };
          if (it.layout) d.props = it.layout;
          if (it.ctl && it.ctl.kind === "text") d.text = it.ctl.text;
          if (it.ctl && it.ctl.kind === "image") d.aspect = it.ctl.aspect;
          return d;
        })
      }));
    } catch (e) { /* ignore */ }
  }

  function fit() {
    var r = wrap.getBoundingClientRect();
    var cw = Math.max(r.width, stage.x + stage.w + 40), ch = Math.max(r.height, stage.y + stage.h + 40);
    canvas.width = cw * DPR; canvas.height = ch * DPR;
    canvas.style.width = cw + "px"; canvas.style.height = ch + "px";
  }
  new ResizeObserver(fit).observe(wrap); fit();

  function stageRect() { return { x: stage.x, y: stage.y, w: stage.w, h: stage.h }; }
  function device() { return NCT.Device.pick({ x: 0, y: 0, w: stage.w, h: stage.h }); }

  /* ---- layout widgets live in layout.js (NCTLayout); thin local wrappers ---- */
  function bodyOf(L) { return NCTLayout.bodyOf(L); }
  function memsOf(L) { return NCTLayout.membersOf(items, L); }
  // moving a layout frame carries its contents along by the same delta
  function carryMembers(L, dx, dy) {
    if (!dx && !dy) return;
    memsOf(L).forEach(function (m) {
      m.x = Math.max(0, m.x + dx); m.y = Math.max(0, m.y + dy);
      if (m.layout) carryMembers(m, dx, dy);
    });
  }
  // shared track geometry for columnar boxes (layout coords).
  // columns tracks come from the scaffold (honors weights); masonry/stagger are uniform.
  function trackGeom(L) {
    var p = L.layout;
    if (p.type !== "columns" && p.type !== "masonry" && p.type !== "stagger") return null;
    var b = bodyOf(L), cols = Math.max(1, p.columns || 1), gut = p.gutter || 0;
    var tracks = [], guts = [], k;
    if (p.type === "columns") {
      var wts = NCTLayout.weights(p, cols), ws = wts ? wts.slice() : [];
      while (ws.length < cols) ws.push(1);
      var rr = NCT.Scaffold.create("C").split_columns("c", ws, gut / Math.max(1, b.w)).resolve(b);
      for (k = 0; k < cols; k++) tracks.push({ l: rr.v["c" + k + ".left"], r: rr.v["c" + k + ".right"] });
    } else {
      var cw = (b.w - gut * (cols - 1)) / cols;
      for (k = 0; k < cols; k++) tracks.push({ l: b.x + k * (cw + gut), r: b.x + k * (cw + gut) + cw });
    }
    for (k = 1; k < cols; k++) {
      var gl = tracks[k - 1].r, gr = tracks[k].l;
      guts.push({ l: gl, r: gr, c: (gl + gr) / 2 });
    }
    return { body: b, tracks: tracks, guts: guts };
  }
  // gutter divider under a canvas point? → {k (1-based), } or null
  function dividerAt(L, p) {
    var g = trackGeom(L);
    if (!g) return null;
    var b = g.body;
    if (p.y < stage.y + b.y || p.y > stage.y + b.y + b.h) return null;
    for (var k = 0; k < g.guts.length; k++) {
      if (Math.abs(p.x - stage.x - g.guts[k].c) <= 5) return { k: k + 1 };
    }
    return null;
  }
  // drag a gutter divider: columns adjusts neighbor track weights,
  // masonry/stagger adjust the shared gutter.
  function dragDivider(d, p) {
    var L = d.it, lp = L.layout, tg = trackGeom(L);
    if (!tg) return;
    var X = p.x - stage.x - tg.body.x; // body-rel target for the divider center
    if (lp.type === "columns") {
      var cols = tg.tracks.length, gut = lp.gutter || 0, k = d.k, i;
      var ws0 = tg.tracks.map(function (t) { return t.r - t.l; });
      var W = tg.body.w - gut * (cols - 1), sumL = 0;
      for (i = 0; i < k; i++) sumL += ws0[i];
      var minW = 24;
      var lo = (k - 1) * gut + gut / 2 + minW * k;
      var hi = tg.body.w - (cols - k - 1) * gut - gut / 2 - minW * (cols - k);
      X = Math.max(lo, Math.min(hi, X));
      var wantL = X - (k - 1) * gut - gut / 2, wantR = W - wantL;
      var s0 = wantL / sumL, s1 = wantR / (W - sumL);
      lp.weights = ws0.map(function (w, j) { return Math.max(8, Math.round(w * (j < k ? s0 : s1))); });
    } else {
      var cur = tg.guts[d.k - 1], g0 = lp.gutter || 0;
      var g1 = Math.max(0, Math.min(40, Math.round(g0 + (X - (cur.c - tg.body.x)))));
      if (g1 === g0) return;
      lp.gutter = g1;
    }
    relayout(L); save();
  }
  // interior construction lines: what this box allows, drawn under members.
  // columnar boxes show track dividers + gutter bands; flow/stack show slot cells.
  function drawConstruction(g, it, st) {
    var b = bodyOf(it);
    var p = it.layout, k;
    g.save(); g.beginPath(); g.rect(st.x + b.x, st.y + b.y, b.w, b.h); g.clip();
    if (p.type === "columns" || p.type === "masonry" || p.type === "stagger") {
      var tg = trackGeom(it);
      if (tg) {
        for (k = 0; k < tg.tracks.length; k++) {
          g.fillStyle = "rgba(92,184,92,0.06)";
          g.fillRect(st.x + tg.tracks[k].l, st.y + b.y, tg.tracks[k].r - tg.tracks[k].l, b.h);
        }
        g.setLineDash([4, 3]);
        for (k = 0; k < tg.guts.length; k++) {
          var gu = tg.guts[k];
          g.fillStyle = "rgba(92,184,92,0.10)";
          g.fillRect(st.x + gu.l, st.y + b.y, Math.max(0, gu.r - gu.l), b.h);
          g.strokeStyle = "rgba(123,224,123,0.55)"; g.lineWidth = 1;
          g.beginPath(); g.moveTo(st.x + gu.c + .5, st.y + b.y); g.lineTo(st.x + gu.c + .5, st.y + b.y + b.h); g.stroke();
          g.strokeStyle = "rgba(92,184,92,0.35)";
          g.beginPath(); g.moveTo(st.x + gu.r + .5, st.y + b.y); g.lineTo(st.x + gu.r + .5, st.y + b.y + b.h); g.stroke();
        }
        g.setLineDash([]);
      }
    } else if (p.type === "flow" || p.type === "stack") {
      var gap = p.gap || 0;
      g.setLineDash([4, 3]);
      g.strokeStyle = "rgba(92,184,92,0.45)"; g.lineWidth = 1;
      memsOf(it).forEach(function (m) {
        if (m.layout) return;
        g.strokeRect(st.x + m.x - gap / 2 + .5, st.y + m.y - gap / 2 + .5, m.w + gap - 1, m.h + gap - 1);
      });
      g.setLineDash([]);
    }
    g.restore();
  }
  function layoutSummary(L) { return NCTLayout.summary(L); }
  function relayout(L) { NCTLayout.relayout(L, { items: items }); }

  var last = performance.now();
  function frame(now) {
    var dt = Math.min(0.05, (now - last) / 1000); last = now;
    items.forEach(function (it) { if (it.ctl && it.ctl.tick) it.ctl.tick(dt, now / 1000); });
    draw();
    requestAnimationFrame(frame);
  }

  function draw() {
    var W = canvas.width / DPR, H = canvas.height / DPR;
    g.setTransform(DPR, 0, 0, DPR, 0, 0);
    g.fillStyle = "#121214"; g.fillRect(0, 0, W, H);
    // dotted backdrop
    g.fillStyle = "rgba(255,255,255,0.05)";
    for (var dx = 8; dx < W; dx += 24) for (var dy = 8; dy < H; dy += 24) g.fillRect(dx, dy, 1, 1);
    var st = stageRect(), pick = device();
    // stage body
    g.fillStyle = "#1e1f22"; g.fillRect(st.x, st.y, st.w, st.h);
    // engine column overlay: columns preset resolved on the stage rect
    var cols = NCT.Scaffold.columns("G", pick.profile.columns);
    var rr = cols.resolve(st);
    for (var i = 0; i < pick.profile.columns; i++) {
      var x1 = rr.v["c" + i], x2 = rr.v["c" + (i + 1)];
      g.fillStyle = "rgba(92,184,92,0.07)"; g.fillRect(x1, st.y, x2 - x1, st.h);
      g.fillStyle = "rgba(92,184,92,0.5)"; g.font = "9px system-ui"; g.textAlign = "left";
      g.fillText(String(i + 1), x1 + 3, st.y + 12);
    }
    // content-area inset box (engine frame)
    var fr = NCT.Scaffold.inset_frame("C", 16).layout_box(st);
    g.strokeStyle = "rgba(92,184,92,0.4)"; g.strokeRect(fr.x, fr.y, fr.w, fr.h);
    // layout widgets first (dashed scaffold frames), then controls on top
    items.forEach(function (it) {
      if (!it.layout) return;
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      g.setLineDash([6, 4]);
      g.strokeStyle = it === selected ? "#5cb85c" : "rgba(92,184,92,0.45)";
      g.lineWidth = it === selected ? 2 : 1.5;
      g.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
      g.setLineDash([]);
      g.fillStyle = it === selected ? "#152012" : "#15171c";
      g.fillRect(r.x, r.y, r.w, 24);
      K.T(g, it.label.toUpperCase() + "  ·  " + layoutSummary(it), r.x + 8, r.y + 16, 10, "#7be07b", "left", true);
      if (it.layout.type === "window") {
        var cr = NCTLayout.closeRect(it);
        var cx = st.x + cr.x, cy = st.y + cr.y;
        g.fillStyle = "#3a2020"; g.fillRect(cx, cy, cr.w, cr.h);
        g.strokeStyle = "#7a3a3a"; g.strokeRect(cx + .5, cy + .5, cr.w - 1, cr.h - 1);
        K.T(g, "✕", cx + cr.w / 2, cy + 13, 10, "#e08a8a", "center", true);
      }
      if (it.layout.type === "tabs") {
        it.layout.tabs.forEach(function (t, i) {
          var tr = NCTLayout.tabRect(it, i);
          var tx = st.x + tr.x, ty = st.y + tr.y;
          var on = i === (it.layout.tab || 0);
          g.fillStyle = on ? "#1e3a1e" : "#202224";
          g.beginPath(); g.roundRect(tx, ty, tr.w, tr.h, 4); g.fill();
          if (on) { g.strokeStyle = "#5cb85c"; g.strokeRect(tx + .5, ty + .5, tr.w - 1, tr.h - 1); }
          K.T(g, t, tx + tr.w / 2, ty + 15, 10, on ? "#7be07b" : "#8a8d90", "center");
        });
      }
      drawConstruction(g, it, st);
      if (!it.members.length) K.T(g, "drop controls here — they auto-arrange", r.x + 8, r.y + 30 + NCTLayout.chromeH(it) + 22, 11, "#5a5c5e");
      if (it === selected && mode === "arrange") {
        g.fillStyle = "#5cb85c";
        g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
      }
    });
    items.forEach(function (it) {
      if (it.layout || !it.ctl || !visibleChild(it)) return;
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      var PL = it.parent != null ? byId(it.parent) : null;
      if (PL && PL.layout && PL.layout.fixed) {
        var bb = bodyOf(PL);
        g.save(); g.beginPath(); g.rect(st.x + bb.x, st.y + bb.y, bb.w, bb.h); g.clip();
        it.ctl.draw(g, r);
        g.restore();
      } else it.ctl.draw(g, r);
      if (it === selected) {
        g.strokeStyle = "#5cb85c"; g.lineWidth = 1.5;
        g.strokeRect(r.x - 3, r.y - 3, r.w + 6, r.h + 6);
        if (mode === "arrange") {
          g.fillStyle = "#5cb85c";
          g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
        }
      }
    });
    // stage resize handle
    g.fillStyle = "#3a3c3f";
    g.fillRect(st.x + st.w - 10, st.y + st.h - 10, 10, 10);
    // status
    var over = items.some(function (it) {
      if (!visibleChild(it)) return false;
      return it.x + it.w > st.w + 1 || it.y + it.h > st.h + 1;
    });
    document.getElementById("status").textContent =
      pick.profile.id + " " + pick.orientation + " · " + pick.profile.columns + " cols · " +
      items.length + " controls · " + (over ? "OVERFLOW" : "layout ok");
  }

  function toStage(p) {
    var r = canvas.getBoundingClientRect();
    return { x: p.x - r.left - stage.x, y: p.y - r.top - stage.y };
  }
  function hit(p) {
    // layout headers first (always grabbable), then topmost item, then layout bodies
    for (var i = items.length - 1; i >= 0; i--) {
      var L = items[i];
      if (!L.layout) continue;
      if (K.contains({ x: stage.x + L.x, y: stage.y + L.y, w: L.w, h: 24 }, p)) return L;
    }
    for (var j = items.length - 1; j >= 0; j--) {
      var it = items[j];
      if (it.layout || !visibleChild(it)) continue;
      var r = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
      if (K.contains(r, p)) return it;
    }
    for (var k = items.length - 1; k >= 0; k--) {
      var L2 = items[k];
      if (!L2.layout) continue;
      var rb = { x: stage.x + L2.x, y: stage.y + L2.y, w: L2.w, h: L2.h };
      if (K.contains(rb, p)) return L2;
    }
    return null;
  }
  function layoutAt(p, exclude) {
    for (var i = items.length - 1; i >= 0; i--) {
      var L = items[i];
      if (!L.layout || L === exclude) continue;
      var b = bodyOf(L);
      var r = { x: stage.x + b.x, y: stage.y + b.y, w: b.w, h: Math.max(b.h, 40) };
      if (K.contains(r, p)) return L;
    }
    return null;
  }
  function adopt(it, L) {
    if (it.parent) { var old = byId(it.parent); if (old && old.members) { old.members = old.members.filter(function (id) { return id !== it.id; }); relayout(old); } }
    it.parent = L ? L.id : null;
    it.tabPage = 0;
    if (L) { L.members.push(it.id); if (L.layout.type === "tabs") it.tabPage = L.layout.tab || 0; }
    if (L) relayout(L);
    save(); refreshInspector();
  }
  function onHandle(p) {
    return p.x >= stage.x + stage.w - 14 && p.y >= stage.y + stage.h - 14;
  }

  canvas.addEventListener("pointerdown", function (e) {
    try { canvas.setPointerCapture(e.pointerId); } catch (err) { /* synthetic events */ }
    var r = canvas.getBoundingClientRect(), p = { x: e.clientX - r.left, y: e.clientY - r.top };
    if (mode === "arrange") {
      if (onHandle(p)) { drag = { t: "stage" }; return; }
      var it = hit(p);
      if (it && it.layout && it.layout.type === "window") {
        var cr = NCTLayout.closeRect(it);
        if (p.x >= stage.x + cr.x && p.x <= stage.x + cr.x + cr.w && p.y >= stage.y + cr.y && p.y <= stage.y + cr.y + cr.h) {
          deleteItem(it); return;
        }
      }
      if (it && it.layout && it.layout.type === "tabs") {
        var ti = NCTLayout.tabIndexAt(it, p.x - stage.x, p.y - stage.y);
        if (ti >= 0) {
          it.layout.tab = ti; selected = it;
          relayout(it); save(); refreshInspector(); drag = null; return;
        }
      }
      if (it) {
        selected = it;
        var ir = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
        if (p.x >= ir.x + ir.w - 4 && p.y >= ir.y + ir.h - 4) {
          drag = { t: "resize", it: it };
        } else if (it.layout) {
          var dv = dividerAt(it, p);
          if (dv) drag = { t: "divider", it: it, k: dv.k };
          else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y };
        } else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y };
      } else { selected = null; drag = null; }
      refreshInspector();
    } else if (selected || hit(p)) {
      var t = selected && K.contains({ x: stage.x + selected.x, y: stage.y + selected.y, w: selected.w, h: selected.h }, p) ? selected : hit(p);
      if (t && t.layout && t.layout.type === "tabs") {
        var ti2 = NCTLayout.tabIndexAt(t, p.x - stage.x, p.y - stage.y);
        if (ti2 >= 0) { t.layout.tab = ti2; selected = t; relayout(t); save(); refreshInspector(); }
        drag = null; return;
      }
      if (t) { selected = t; if (t.ctl && t.ctl.down) { drag = { t: "use", it: t }; t.ctl.down({ x: stage.x + t.x, y: stage.y + t.y, w: t.w, h: t.h }, p); } refreshInspector(); }
    }
  });
  canvas.addEventListener("pointermove", function (e) {
    var r = canvas.getBoundingClientRect(), p = { x: e.clientX - r.left, y: e.clientY - r.top };
    if (!drag) {
      if (mode !== "arrange") { canvas.style.cursor = ""; return; }
      var hov = false;
      for (var hi = 0; hi < items.length; hi++) {
        if (items[hi].layout && dividerAt(items[hi], p)) { hov = true; break; }
      }
      canvas.style.cursor = hov ? "ew-resize" : "";
      return;
    }
    if (drag.t === "divider") { dragDivider(drag, p); return; }
    if (drag.t === "stage") {
      stage.w = Math.max(320, sn(p.x - stage.x)); stage.h = Math.max(240, sn(p.y - stage.y)); fit(); save();
    } else if (drag.t === "move") {
      var nx = Math.max(0, sn(p.x - stage.x - drag.dx));
      var ny = Math.max(0, sn(p.y - stage.y - drag.dy));
      if (drag.it.layout) carryMembers(drag.it, nx - drag.it.x, ny - drag.it.y);
      drag.it.x = nx; drag.it.y = ny; save(); refreshInspector();
    } else if (drag.t === "resize") {
      drag.it.w = Math.max(60, sn(p.x - stage.x - drag.it.x));
      if (!drag.it.layout) drag.it.h = Math.max(40, sn(p.y - stage.y - drag.it.y));
      if (drag.it.layout) relayout(drag.it);
      else if (drag.it.parent) { var PL = byId(drag.it.parent); if (PL) relayout(PL); }
      save(); refreshInspector();
    } else if (drag.t === "use" && drag.it.ctl && drag.it.ctl.move) {
      drag.it.ctl.move({ x: stage.x + drag.it.x, y: stage.y + drag.it.y, w: drag.it.w, h: drag.it.h }, p);
    }
  });
  window.addEventListener("pointerup", function (e) {
    if (drag && drag.t === "move" && !drag.it.layout && mode === "arrange") {
      var r = canvas.getBoundingClientRect();
      var p = { x: (e.clientX || 0) - r.left, y: (e.clientY || 0) - r.top };
      var L = layoutAt(p, null);
      if (L && L.id !== drag.it.parent) adopt(drag.it, L);
      else if (!L && drag.it.parent) adopt(drag.it, null);
      else if (drag.it.parent) { var PL = byId(drag.it.parent); if (PL) { relayout(PL); save(); refreshInspector(); } }
    }
    if (drag && drag.t === "divider") { save(); refreshInspector(); }
    drag = null; document.getElementById("ghost").style.display = "none";
  });

  // palette: click to place, drag with ghost to drop.
  // Each card shows a thumbnail preview rendered by the control's own draw().
  var pal = document.getElementById("pal"), ghost = document.getElementById("ghost"), gKind = null, gDown = null;
  var lastGroup = "";
  var TW = 164; // card content width in css px
  function thumbH(d) { return Math.max(44, Math.min(96, Math.round(TW * d.dh / d.dw))); }
  function drawLayoutThumb(c, r, layout) {
    var t = (layout && layout.type) || "flow";
    c.setLineDash([4, 3]);
    c.strokeStyle = "rgba(92,184,92,0.6)"; c.lineWidth = 1;
    c.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
    c.setLineDash([]);
    var bx = r.x + 5, by = r.y + 5, bw = r.w - 10, bh = r.h - 10;
    function block(x, y, w, h) { c.fillStyle = "rgba(92,184,92,0.55)"; c.fillRect(bx + x * bw, by + y * bh, w * bw, h * bh); }
    var i, j;
    if (t === "columns") { for (i = 0; i < 3; i++) block(i / 3 + 0.02, 0, 0.29, 1); }
    else if (t === "masonry") { block(0, 0, 0.3, 0.55); block(0.35, 0, 0.3, 0.35); block(0.7, 0, 0.3, 0.6); block(0, 0.62, 0.3, 0.38); block(0.35, 0.42, 0.3, 0.58); block(0.7, 0.67, 0.3, 0.33); }
    else if (t === "stagger") { for (j = 0; j < 3; j++) for (i = 0; i < 4; i++) block(i / 4 + (j % 2 ? 0.05 : 0.01), j / 3 + 0.03, 0.2, 0.27); }
    else if (t === "stack") { block(0, 0, 1, 0.2); block(0, 0.27, 1, 0.2); block(0, 0.54, 1, 0.2); block(0, 0.81, 1, 0.19); }
    else if (t === "window") { c.fillStyle = "#1e3a1e"; c.fillRect(bx, by, bw, 8); block(0, 0.3, 0.45, 0.65); block(0.55, 0.3, 0.45, 0.65); }
    else if (t === "tabs") {
      for (i = 0; i < 4; i++) {
        c.fillStyle = i === 0 ? "#1e3a1e" : "#202224";
        var tw = bw / 4; c.fillRect(bx + i * tw + 1, by, tw - 2, 10);
      }
      block(0, 0.32, 1, 0.64);
    }
    else { block(0, 0, 0.45, 0.28); block(0.5, 0, 0.5, 0.28); block(0, 0.36, 0.3, 0.28); block(0.35, 0.36, 0.65, 0.28); block(0, 0.72, 1, 0.28); }
  }
  function drawThumb(cv, d) {
    var TH = thumbH(d);
    cv.width = TW * 2; cv.height = TH * 2;
    cv.style.height = TH + "px";
    var c = cv.getContext("2d");
    c.setTransform(2, 0, 0, 2, 0, 0);
    c.fillStyle = "#0f0f10"; c.fillRect(0, 0, TW, TH);
    var pad = 7;
    var s = Math.min((TW - pad * 2) / d.dw, (TH - pad * 2) / d.dh);
    var w = Math.max(4, d.dw * s), h = Math.max(4, d.dh * s);
    var r = { x: (TW - w) / 2, y: (TH - h) / 2, w: w, h: h };
    try {
      if (d.make) d.make().draw(c, r);
      else drawLayoutThumb(c, r, d.layout);
    } catch (e) { /* leave the well background */ }
  }
  KINDS.forEach(function (d) {
    var grp = d.group || "CONTROL PALETTE";
    if (grp !== lastGroup) {
      var hh = document.createElement("h2"); hh.textContent = grp; pal.appendChild(hh); lastGroup = grp;
    }
    var el = document.createElement("div");
    el.className = "card"; el.innerHTML = "<b></b><canvas class=\"thumb\"></canvas><span></span>";
    el.querySelector("b").textContent = d.label;
    drawThumb(el.querySelector("canvas"), d);
    el.querySelector("span").textContent = d.dw + "×" + d.dh;
    el.addEventListener("pointerdown", function (e) { gKind = d.kind; gDown = { x: e.clientX, y: e.clientY }; });
    pal.appendChild(el);
  });
  // re-render once webfonts arrive so thumb labels use the real typefaces
  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(function () {
      var cards = pal.querySelectorAll(".card");
      Array.prototype.forEach.call(cards, function (card, i) {
        if (KINDS[i]) drawThumb(card.querySelector("canvas"), KINDS[i]);
      });
    });
  }
  window.addEventListener("pointermove", function (e) {
    if (!gKind || !gDown) return;
    if (Math.hypot(e.clientX - gDown.x, e.clientY - gDown.y) < 6) return;
    var d = KINDS.filter(function (k) { return k.kind === gKind; })[0];
    ghost.style.display = "block";
    ghost.style.width = d.dw + "px"; ghost.style.height = d.dh + "px";
    ghost.style.left = (e.clientX - d.dw / 2) + "px"; ghost.style.top = (e.clientY - 20) + "px";
  });
  window.addEventListener("pointerup", function (e) {
    if (gKind && ghost.style.display === "block") {
      var r = canvas.getBoundingClientRect();
      if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) {
        var s = toStage({ x: e.clientX, y: e.clientY });
        var d2 = KINDS.filter(function (k) { return k.kind === gKind; })[0];
        var it2 = place(gKind, Math.max(0, s.x - d2.dw / 2), Math.max(0, s.y - 20), d2.dw, d2.dh);
        if (it2 && !it2.layout) {
          var L2 = layoutAt({ x: e.clientX - r.left, y: e.clientY - r.top }, null);
          if (L2) adopt(it2, L2);
        }
      }
    }
    gKind = null; gDown = null; ghost.style.display = "none";
  }, true);
  pal.addEventListener("click", function (e) {
    var card = e.target.closest(".card");
    if (!card || ghost.style.display === "block") return;
    var idx = Array.prototype.indexOf.call(pal.querySelectorAll(".card"), card);
    var d = KINDS[idx];
    cascade = (cascade + 1) % 10;
    place(d.kind, 24 + cascade * 20, 24 + cascade * 20, d.dw, d.dh);
  });

  /* ---- our own slider: inset well, accent fill, fader-cap thumb ---- */
  function makeSlider(min, max, value, onInput) {
    var el = document.createElement("div");
    el.className = "nct-slider"; el.tabIndex = 0;
    el.setAttribute("role", "slider");
    el.innerHTML = '<div class="nct-fill"></div><div class="nct-thumb"></div>';
    var fill = el.firstChild, thumb = el.lastChild, val = value;
    function render() {
      var f = (val - min) / Math.max(1e-9, max - min);
      el.setAttribute("aria-valuenow", Math.round(val));
      fill.style.width = "calc(" + (f * 100) + "% - 4px)";
      thumb.style.left = "calc(" + (f * 100) + "% - 9px)";
    }
    function set(v, fire) {
      val = Math.max(min, Math.min(max, v)); render();
      if (fire !== false) onInput(val);
    }
    function fromEvent(e) {
      var r = el.getBoundingClientRect();
      set(min + (e.clientX - r.left) / Math.max(1, r.width) * (max - min));
    }
    var dragging = false;
    el.addEventListener("pointerdown", function (e) {
      dragging = true;
      try { el.setPointerCapture(e.pointerId); } catch (err) { /* synthetic */ }
      fromEvent(e);
    });
    el.addEventListener("pointermove", function (e) { if (dragging) fromEvent(e); });
    el.addEventListener("pointerup", function () { dragging = false; });
    el.addEventListener("keydown", function (e) {
      var step = (max - min) / 100;
      if (e.key === "ArrowLeft" || e.key === "ArrowDown") { set(val - step); e.preventDefault(); }
      if (e.key === "ArrowRight" || e.key === "ArrowUp") { set(val + step); e.preventDefault(); }
    });
    el._set = function (v) { val = Math.max(min, Math.min(max, v)); render(); };
    render();
    return el;
  }

  // inspector
  var insp = document.getElementById("insp");
  function refreshInspector() {
    insp.innerHTML = "<h2>INSPECTOR</h2>";
    refreshScene();
    if (!selected) {
      var hm = document.createElement("div"); hm.className = "hint";
      hm.innerHTML = "Arrange: drag controls to move, corner to resize, stage handle to grow the window.<br><br>Play: use the controls for real.<br><br>Click a palette card to place.";
      insp.appendChild(hm);
      return;
    }
    var it = selected;
    var ttl = document.createElement("div");
    ttl.style.cssText = "font-weight:700;margin-bottom:4px"; ttl.textContent = it.label;
    insp.appendChild(ttl);
    function numRow(labelText, min, max, get, set) {
      var lab = document.createElement("label");
      lab.innerHTML = "<span style='width:44px'>" + labelText + "</span>";
      var nm = document.createElement("input");
      nm.type = "number"; nm.value = Math.round(get());
      var rg = makeSlider(min, max, get(), function (v) { set(Math.round(v)); nm.value = Math.round(get()); save(); refreshInspector(); });
      nm.addEventListener("change", function () { set(Math.max(min, +nm.value || min)); rg._set(get()); save(); refreshInspector(); });
      lab.appendChild(rg); lab.appendChild(nm); insp.appendChild(lab);
    }
    if (it.layout) {
      numRow("X", 0, 1200, function () { return it.x; }, function (v) { var d = v - it.x; it.x = v; memsOf(it).forEach(function (m) { m.x += d; }); });
      numRow("Y", 0, 900, function () { return it.y; }, function (v) { var d = v - it.y; it.y = v; memsOf(it).forEach(function (m) { m.y += d; }); });
      numRow("W", 120, 1200, function () { return it.w; }, function (v) { it.w = v; relayout(it); });
      var p = it.layout;
      var sm = document.createElement("div"); sm.className = "hint";
      sm.textContent = layoutSummary(it) + (p.fixed ? " · fixed height" : " · auto height");
      insp.appendChild(sm);
      var labM = document.createElement("label");
      labM.innerHTML = "<span style='width:44px'>Mode</span>";
      var segM = document.createElement("div"); segM.style.cssText = "display:flex;flex:1;gap:2px";
      [["stack", "Stack"], ["slots", "Slots"]].forEach(function (a) {
        var b = document.createElement("button");
        b.textContent = a[1]; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + ((p.mode || "stack") === a[0] ? "background:#5cb85c;color:#fff;" : "");
        b.addEventListener("click", function () {
          p.mode = a[0];
          if (a[0] === "slots") { p.fixed = true; if (p.fit === undefined) p.fit = true; }
          else { p.fixed = false; }
          if (p.type === "columns") NCTLayout.syncWeights(p);
          relayout(it); save(); refreshInspector();
        });
        segM.appendChild(b);
      });
      labM.appendChild(segM); insp.appendChild(labM);
      var labS = document.createElement("label");
      labS.innerHTML = "<span style='width:44px'>Size</span>";
      var segS = document.createElement("div"); segS.style.cssText = "display:flex;flex:1;gap:2px";
      [["auto", "Auto"], ["fixed", "Fixed"]].forEach(function (a) {
        var b2 = document.createElement("button");
        var isF = a[0] === "fixed";
        b2.textContent = a[1]; b2.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (!!p.fixed === isF ? "background:#5cb85c;color:#fff;" : "");
        b2.addEventListener("click", function () { p.fixed = isF; relayout(it); save(); refreshInspector(); });
        segS.appendChild(b2);
      });
      labS.appendChild(segS); insp.appendChild(labS);
      if ((p.mode || "stack") === "slots") {
        var labF = document.createElement("label");
        labF.innerHTML = "<span style='width:44px'>Fit</span>";
        var segF = document.createElement("div"); segF.style.cssText = "display:flex;flex:1;gap:2px";
        [["fit", "Fit"], ["free", "Free"]].forEach(function (a) {
          var b3 = document.createElement("button");
          var isFit = a[0] === "fit";
          b3.textContent = a[1]; b3.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + ((p.fit !== false) === isFit ? "background:#5cb85c;color:#fff;" : "");
          b3.addEventListener("click", function () { p.fit = isFit; relayout(it); save(); refreshInspector(); });
          segF.appendChild(b3);
        });
        labF.appendChild(segF); insp.appendChild(labF);
      }
      if (p.type === "window") {
        var labT = document.createElement("label");
        labT.innerHTML = "<span style='width:44px'>Title</span>";
        var txT = document.createElement("input");
        txT.type = "text"; txT.value = it.label;
        txT.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#e8e8e8;padding:4px 6px;font-size:12px";
        txT.addEventListener("change", function () { it.label = txT.value || it.label; save(); refreshInspector(); });
        labT.appendChild(txT); insp.appendChild(labT);
      }
      if (p.type === "tabs") {
        var labTabs = document.createElement("label");
        labTabs.innerHTML = "<span style='width:44px'>Tabs</span>";
        var txTabs = document.createElement("input");
        txTabs.type = "text"; txTabs.value = p.tabs.join(", ");
        txTabs.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#e8e8e8;padding:4px 6px;font-size:12px";
        txTabs.addEventListener("change", function () {
          p.tabs = txTabs.value.split(",").map(function (s) { return s.trim().slice(0, 12); }).filter(Boolean).slice(0, 8);
          if (!p.tabs.length) p.tabs = ["A"];
          p.tab = Math.min(p.tab || 0, p.tabs.length - 1);
          relayout(it); save(); refreshInspector();
        });
        labTabs.appendChild(txTabs); insp.appendChild(labTabs);
      }
      if (p.columns !== undefined && p.type !== "window" && p.type !== "stack") numRow("Cols", 1, 6, function () { return p.columns; }, function (v) { p.columns = v; NCTLayout.syncWeights(p); relayout(it); });
      if (p.fixed) numRow("H", 80, 1200, function () { return it.h; }, function (v) { it.h = v; relayout(it); });
      if (p.type !== "window" && p.type !== "stack") numRow("Gutter", 0, 32, function () { return p.gutter || 0; }, function (v) { p.gutter = v; relayout(it); });
      numRow("Gap", 0, 32, function () { return p.gap || 0; }, function (v) { p.gap = v; relayout(it); });
      if (p.type === "flow" || p.type === "tabs") {
        var lab = document.createElement("label");
        lab.innerHTML = "<span style='width:44px'>Align</span>";
        var seg = document.createElement("div"); seg.style.cssText = "display:flex;flex:1;gap:2px";
        ["left", "center", "right"].forEach(function (a) {
          var b = document.createElement("button");
          b.textContent = a; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (p.align === a ? "background:#5cb85c;color:#fff;" : "");
          b.addEventListener("click", function () { p.align = a; relayout(it); save(); refreshInspector(); });
          seg.appendChild(b);
        });
        lab.appendChild(seg); insp.appendChild(lab);
      }
    } else {
      [["x", 0, 1200], ["y", 0, 900], ["w", 60, 700], ["h", 40, 500]].forEach(function ([k, mn, mx]) {
        var max = k === "x" ? stage.w : k === "y" ? stage.h : mx;
        numRow(k.toUpperCase(), mn, max, function () { return it[k]; }, function (v) {
          it[k] = v; if (it.parent) { var PL = byId(it.parent); if (PL) relayout(PL); }
        });
      });
      if (it.ctl && it.ctl.kind === "text") {
        var lab = document.createElement("label");
        lab.innerHTML = "<span style='width:44px'>Text</span>";
        var tx = document.createElement("input");
        tx.type = "text"; tx.value = it.ctl.text;
        tx.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#c8cacc;padding:4px 6px;font-size:12px";
        tx.addEventListener("change", function () { it.ctl.text = tx.value; save(); });
        lab.appendChild(tx); insp.appendChild(lab);
      }
      if (it.ctl && it.ctl.kind === "image") {
        var lab2 = document.createElement("label");
        lab2.innerHTML = "<span style='width:44px'>Ratio</span>";
        var seg2 = document.createElement("div"); seg2.style.cssText = "display:flex;flex:1;gap:2px";
        ["16:9", "4:3", "1:1"].forEach(function (a) {
          var b = document.createElement("button");
          b.textContent = a; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (it.ctl.aspect === a ? "background:#5cb85c;color:#fff;" : "");
          b.addEventListener("click", function () {
            it.ctl.aspect = a;
            it.h = Math.max(40, Math.round(it.w / { "16:9": 16 / 9, "4:3": 4 / 3, "1:1": 1 }[a]));
            save(); refreshInspector();
          });
          seg2.appendChild(b);
        });
        lab2.appendChild(seg2); insp.appendChild(lab2);
      }
      if (it.parent) {
        var rel = document.createElement("button");
        rel.textContent = "Release from layout";
        rel.addEventListener("click", function () { adopt(it, null); });
        insp.appendChild(rel);
      }
    }
    var btns = [["Duplicate", function () {
      var c = place(it.kind, it.x + 16, it.y + 16, it.w, it.h, false,
        { text: it.ctl && it.ctl.text, aspect: it.ctl && it.ctl.aspect });
      if (it.parent) { var L = byId(it.parent); if (L && L.members) adopt(c, L); }
    }],
      ["Delete", function () { deleteItem(it); }],
      ["Front", function () { items.splice(items.indexOf(it), 1); items.push(it); save(); }]];
    if (it.layout) btns.push(["Release all", function () {
      memsOf(it).forEach(function (m) { m.parent = null; }); it.members = []; relayout(it); save(); refreshInspector();
    }]);
    btns.forEach(function ([t, fn]) {
      var b = document.createElement("button"); b.textContent = t;
      b.addEventListener("click", function () { fn(); refreshInspector(); });
      insp.appendChild(b);
    });
  }

  // bar
  function setMode(m) {
    mode = m;
    document.getElementById("mArrange").classList.toggle("on", m === "arrange");
    document.getElementById("mPlay").classList.toggle("on", m === "play");
  }
  document.getElementById("mArrange").addEventListener("click", function () { setMode("arrange"); });
  document.getElementById("mPlay").addEventListener("click", function () { setMode("play"); });
  var PRESETS = NCTPresets;
  function rigApi() { return { place: place, stage: stage }; }
  function switchPreset(id) {
    save();
    presetId = id;
    items = []; selected = null; uid = 0;
    var P = PRESETS.filter(function (p) { return p.id === id; })[0];
    document.getElementById("presetBtn").textContent = "Load: " + P.label + " ▾";
    if (!load()) { P.rig(rigApi()); save(); }
    fit(); selected = null; refreshInspector();
  }
  var presetMenu = document.getElementById("presetMenu");
  PRESETS.forEach(function (P) {
    var b = document.createElement("button");
    b.textContent = P.label; b.dataset.pid = P.id;
    b.addEventListener("click", function () { presetMenu.hidden = true; switchPreset(P.id); });
    presetMenu.appendChild(b);
  });
  document.getElementById("presetBtn").addEventListener("click", function (e) {
    e.stopPropagation();
    presetMenu.hidden = !presetMenu.hidden;
    Array.prototype.forEach.call(presetMenu.children, function (b) {
      b.classList.toggle("cur", b.dataset.pid === presetId);
    });
  });
  document.addEventListener("click", function () { presetMenu.hidden = true; });
  document.getElementById("bReset").addEventListener("click", function () {
    items = []; selected = null; uid = 0;
    PRESETS.filter(function (p) { return p.id === presetId; })[0].rig(rigApi());
    fit(); save(); selected = null; refreshInspector();
  });
  document.getElementById("bClear").addEventListener("click", function () {
    items = []; selected = null; save(); refreshInspector();
  });
  document.getElementById("bExport").addEventListener("click", function () {
    var blob = new Blob([localStorage.getItem(STORE) || "[]"], { type: "application/json" });
    var a = document.createElement("a");
    a.href = URL.createObjectURL(blob); a.download = "nctg-gui.json"; a.click();
    URL.revokeObjectURL(a.href);
  });
  document.getElementById("bImport").addEventListener("click", function () {
    document.getElementById("fImport").click();
  });
  document.getElementById("fImport").addEventListener("change", function (e) {
    var f = e.target.files[0]; if (!f) return;
    var rd = new FileReader();
    rd.onload = function () {
      try {
        var arr = JSON.parse(String(rd.result));
        if (Array.isArray(arr)) {
          items = []; selected = null;
          arr.forEach(function (d) { if (kindOf(d.kind)) place(d.kind, d.x, d.y, d.w, d.h, true); });
          selected = null; save(); refreshInspector();
        }
      } catch (err) { /* ignore */ }
    };
    rd.readAsText(f); e.target.value = "";
  });
  window.addEventListener("keydown", function (e) {
    var tag = (e.target && e.target.tagName) || "";
    if (tag === "INPUT") return;
    if (!selected) return;
    if (e.key === "Delete" || e.key === "Backspace") {
      deleteItem(selected);
    } else if (e.key.indexOf("Arrow") === 0) {
      e.preventDefault();
      var d = e.shiftKey ? 8 : 1;
      if (e.key === "ArrowLeft") selected.x = Math.max(0, selected.x - d);
      if (e.key === "ArrowRight") selected.x += d;
      if (e.key === "ArrowUp") selected.y = Math.max(0, selected.y - d);
      if (e.key === "ArrowDown") selected.y += d;
      save(); refreshInspector();
    }
  });

  if (!load()) { PRESETS[0].rig(rigApi()); save(); }
  fit(); selected = null; refreshInspector();
  window.NCTG = { get items() { return items; }, get stage() { return stage; } };
  requestAnimationFrame(frame);
})();
