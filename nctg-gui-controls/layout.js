/* NCT layout widgets — scaffold-driven auto-arrange of member controls.
 * Pure bridge between builder items and the NCT engine. Classic script.
 * Usage: NCTLayout.relayout(L, env) where env = { items, byId, save, refresh }.
 * membersOf / bodyOf / summary helpers shared by hit-testing and inspector. */
var NCTLayout = (function () {
  function membersOf(items, L) {
    return (L.members || []).map(function (id) {
      return items.filter(function (i) { return i.id === id; })[0];
    }).filter(Boolean);
  }
  function chromeH(L) { return (L.layout && L.layout.type === "tabs") ? 26 : 0; }
  // per-track weights for columns boxes (edited by gutter-divider drags).
  // Returns the validated array or null (→ equal tracks).
  function weights(p, cols) {
    if (!p.weights || !Array.isArray(p.weights) || p.weights.length !== cols) return null;
    for (var i = 0; i < cols; i++) if (!isFinite(p.weights[i]) || p.weights[i] <= 0) return null;
    return p.weights;
  }
  // keep weights aligned with the column count (pad with 1s / truncate)
  function syncWeights(p) {
    var cols = Math.max(1, p.columns || 1);
    if (!p.weights) return;
    var w = p.weights.slice(0, cols);
    while (w.length < cols) w.push(1);
    p.weights = w.every(function (x) { return isFinite(x) && x > 0; }) ? w : null;
  }
  function bodyOf(L) {
    var top = 30 + chromeH(L);
    return { x: L.x + 8, y: L.y + top, w: Math.max(40, L.w - 16), h: Math.max(40, L.h - top - 8) };
  }
  function tabRect(L, i) {
    var tabs = L.layout.tabs, n = Math.max(1, tabs.length);
    var w = (L.w - 16) / n;
    return { x: L.x + 8 + i * w + 1, y: L.y + 31, w: w - 2, h: 22 };
  }
  function tabIndexAt(L, lx, ly) {
    var tabs = L.layout.tabs;
    for (var i = 0; i < tabs.length; i++) {
      var r = tabRect(L, i);
      if (lx >= r.x && lx <= r.x + r.w && ly >= r.y && ly <= r.y + r.h) return i;
    }
    return -1;
  }
  function closeRect(L) { return { x: L.x + L.w - 26, y: L.y + 3, w: 18, h: 18 }; }
  function summary(L) {
    var p = L.layout, n = (L.members || []).length;
    if (p.type === "flow") return "flow · " + p.align + " · " + n;
    if (p.type === "masonry") return "masonry · " + p.columns + "col · " + n;
    if (p.type === "stagger") return "stagger · " + p.columns + "col · " + n;
    if (p.type === "columns") return "columns · " + p.columns + " · " + n;
    if (p.type === "window") return "window · " + n;
    if (p.type === "tabs") return "tabs · " + (p.tabs[p.tab || 0] || "") + " · " + n;
    return "stack · " + n;
  }
  function relayout(L, env) {
    var body = bodyOf(L), mems = membersOf(env.items, L), p = L.layout, content = 0;
    if (p.type === "tabs") {
      var cur = (typeof p.tab === "number") ? p.tab : 0;
      mems = mems.filter(function (m) { return (m.tabPage || 0) === cur; });
    }
    if (!mems.length) { if (!p.fixed) L.h = 64 + chromeH(L); return; }
    if (p.type === "flow") {
      var fl = NCT.FlowScaffold.make_flow("F", p.gutter, p.gap, p.align);
      var bs = fl.layout_children(body, mems.map(function (m) { return { x: m.w, y: m.h }; }));
      bs.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; });
      content = fl.content_height;
    } else if (p.type === "masonry") {
      var cols = Math.max(1, p.columns),
        colW = (body.w - p.gutter * (cols - 1)) / cols;
      var mas = NCT.MasonryScaffold.make_masonry("M", cols, p.gutter, p.gap);
      var ms = mas.layout_children(body, mems.map(function (m) {
        return { x: colW, y: m.h * colW / Math.max(1, m.w) };
      }));
      ms.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; mems[i].w = r.w; mems[i].h = r.h; });
      content = mas.content_height;
    } else if (p.type === "stagger") {
      var c2 = Math.max(1, p.columns),
        cw = (body.w - p.gutter * (c2 - 1)) / c2;
      var spans = mems.map(function (m) { return Math.max(1, Math.min(c2, Math.round(m.w / cw))); });
      var st = NCT.StaggeredScaffold.make_staggered("S", c2, p.gutter, p.gap);
      var ss = st.layout_children(body,
        mems.map(function (m) { return { x: m.w, y: m.h }; }), spans);
      ss.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; mems[i].w = r.w; mems[i].h = r.h; });
      content = st.content_height;
    } else if (p.type === "columns") {
      var c3 = Math.max(1, p.columns), wts = weights(p, c3), ws = wts ? wts.slice() : [];
      while (ws.length < c3) ws.push(1);
      var sc = NCT.Scaffold.create("C").split_columns("c", ws, p.gutter / Math.max(1, body.w));
      var rr = sc.resolve(body), y = body.y, col = 0, rowH = 0;
      var slotFit = p.mode === "slots" && p.fit !== false;
      mems.forEach(function (m, k) {
        if (col >= c3) { y += rowH + p.gap; col = 0; rowH = 0; }
        m.x = rr.v["c" + col + ".left"]; m.y = y;
        if (slotFit) m.w = Math.max(40, Math.round(rr.v["c" + col + ".right"] - rr.v["c" + col + ".left"]));
        rowH = Math.max(rowH, m.h); col++;
      });
      content = (y - body.y) + rowH;
    } else { // stack: exact running offset, full-width members
      var yy = body.y;
      mems.forEach(function (m, i) {
        m.x = body.x; m.y = yy; m.w = body.w; yy += m.h + (i < mems.length - 1 ? p.gap : 0);
      });
      content = yy - body.y;
    }
    if (!p.fixed) L.h = 30 + chromeH(L) + content + 8;
    if (env) { if (env.save) env.save(); if (env.refresh) env.refresh(); }
  }
  return { membersOf: membersOf, bodyOf: bodyOf, chromeH: chromeH, tabRect: tabRect,
    tabIndexAt: tabIndexAt, closeRect: closeRect, summary: summary, relayout: relayout,
    weights: weights, syncWeights: syncWeights };
})();
