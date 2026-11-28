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
  // Scaffold labels are editor overlays; only actual window and tab chrome
  // consumes content space. The 8px inset is ordinary layout padding.
  function contentTop(L) { return L.layout && L.layout.type === "window" ? 30 : 8 + chromeH(L); }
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
    if (L._contentBounds) return L._contentBounds;
    var top = contentTop(L);
    return { x: L.x + 8, y: L.y + top, w: Math.max(40, L.w - 16), h: Math.max(40, L.h - top - 8) };
  }
  function tabRect(L, i) {
    var tabs = L.layout.tabs, n = Math.max(1, tabs.length);
    var w = (L.w - 16) / n;
    return { x: L.x + 8 + i * w + 1, y: L.y + 8, w: w - 2, h: 22 };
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
    if (p.type === "split") return "split · " + p.axis;
    if (p.type === "baseline") return "baseline · " + (p.interval || 16) + "px · " + n;
    if (p.type === "hstack") return "horizontal stack · " + n;
    if (p.type === "zstack") return "overlay stack · " + n;
    if (p.type === "matrix") return "matrix · " + p.columns + "×" + p.rows + " · " + (p.mode || "scale");
    if (p.type === "flow") return "flow · " + p.align + " · " + n;
    if (p.type === "masonry") return "masonry · " + p.columns + "col · " + n;
    if (p.type === "stagger") return "stagger · " + p.columns + "col · " + n;
    if (p.type === "columns") return "columns · " + p.columns + " · " + n;
    if (p.type === "window") return "window · " + n;
    if (p.type === "tabs") return "tabs · " + (p.tabs[p.tab || 0] || "") + " · " + n;
    return "stack · " + n;
  }
  // square-matrix geometry: uniform square cells. scale mode sizes the cell
  // from the box width; fixed mode uses p.cell and the stored grid counts.
  function matrixGeom(p, bodyW) {
    var gut = p.gutter || 0;
    if (p.mode === "fixed") {
      var cell = Math.max(8, Math.round(p.cell) || 72);
      return { cols: Math.max(1, Math.round(p.columns) || 1),
        rows: Math.max(1, Math.round(p.rows) || 1), cell: cell, fixed: true };
    }
    var cols = Math.max(1, Math.round(p.columns) || 1);
    return { cols: cols, rows: Math.max(1, Math.round(p.rows) || 1),
      cell: Math.max(8, Math.floor((bodyW - gut * (cols - 1)) / cols)), fixed: false };
  }
  // square-matrix placement: row-major walk over base cells; union origins
  // take members spanning their rects, covered cells are skipped. Members
  // beyond capacity keep their order and are flagged hidden (not deleted),
  // so shrinking never loses them and growing restores them in place.
  function matrixRelayout(L, body, mems, p, g) {
    var gut = p.gutter || 0, gap = p.gap || 0;
    var claimed = {}, useU = [];
    (p.unions || []).forEach(function (u) {
      if (!(u.r >= 0 && u.c >= 0 && u.rs > 0 && u.cs > 0 && u.r + u.rs <= g.rows && u.c + u.cs <= g.cols)) return;
      for (var rr = u.r; rr < u.r + u.rs; rr++) for (var cc = u.c; cc < u.c + u.cs; cc++) if (claimed[rr + "," + cc]) return;
      for (var r2 = u.r; r2 < u.r + u.rs; r2++) for (var c2 = u.c; c2 < u.c + u.cs; c2++) claimed[r2 + "," + c2] = 1;
      useU.push(u);
    });
    function unionAt(r, c) {
      for (var i = 0; i < useU.length; i++) { var u = useU[i]; if (u.r === r && u.c === c) return u; }
      return null;
    }
    var mi = 0, maxRow = -1, gr = 0, done = false;
    while (!done) {
      if (g.fixed && gr >= g.rows) break;
      for (var gc = 0; gc < g.cols; gc++) {
        var key = gr + "," + gc, u0 = unionAt(gr, gc);
        if (claimed[key] && !u0) continue;
        if (mi >= mems.length) { done = true; break; }
        var cs = u0 ? u0.cs : 1, rs = u0 ? u0.rs : 1, m = mems[mi++];
        m.x = body.x + gc * (g.cell + gut);
        m.y = body.y + gr * (g.cell + gap);
        m.w = cs * g.cell + (cs - 1) * gut;
        m.h = rs * g.cell + (rs - 1) * gap;
        m._mrow = gr; m._mhidden = false;
        if (gr + rs - 1 > maxRow) maxRow = gr + rs - 1;
      }
      gr++;
      if (gr > mems.length + g.rows) break; // safety: members always consume cells
    }
    for (; mi < mems.length; mi++) { mems[mi]._mhidden = true; }
    var rowsUsed = maxRow >= 0 ? maxRow + 1 : 0;
    var rowsContent = g.fixed ? g.rows : Math.max(g.rows, rowsUsed);
    var visRows = p.fixed ? Math.max(0, Math.floor((body.h + gap) / (g.cell + gap))) : rowsContent;
    mems.forEach(function (m) { if (m._mrow !== undefined && m._mrow >= visRows) m._mhidden = true; });
    return rowsContent > 0 ? rowsContent * g.cell + gap * (rowsContent - 1) : 0;
  }
  function relayout(L, env) {
    var body = bodyOf(L), mems = membersOf(env.items, L), p = L.layout, content = 0;
    if(p.type==='free')return;
    if (p.type === "tabs") {
      var cur = (typeof p.tab === "number") ? p.tab : 0;
      mems = mems.filter(function (m) { return (m.tabPage || 0) === cur; });
    }
    if (!mems.length) {
      if (!p.fixed) {
        if (p.type === "matrix") {
          var mg0 = matrixGeom(p, body.w);
          L.h = contentTop(L) + mg0.rows * mg0.cell + (p.gap || 0) * (mg0.rows - 1) + 8;
        } else L.h = contentTop(L) + 34;
      }
      return;
    }
    if (p.type === "baseline") {
      var interval=Number.isFinite(p.interval) && p.interval>0 ? p.interval : 16, cursor=body.y;
      mems.forEach(function(m) {
        // Canvas text uses this baseline; controls without text use box center.
        var baseline=m.ctl && m.ctl.kind==='text' ? m.ctl.fontSize+2+(m.presentation && m.presentation.labelPosition==='above' ? 16 : 0) : m.h/2;
        var line=body.y+Math.ceil((cursor+baseline-body.y)/interval)*interval;
        m.x=body.x;m.y=line-baseline;m.w=body.w;m._mhidden=false;
        cursor=m.y+m.h+(p.gap||0);
      });
      content=Math.max(0,cursor-body.y-(p.gap||0));
    } else if (p.type === "hstack") {
      var xx=body.x;
      mems.forEach(function(m,i){m.x=xx;m.y=body.y;xx+=m.w+(i<mems.length-1?(p.gap||0):0);m._mhidden=false;});
      content=Math.max.apply(null,mems.map(function(m){return m.h;}));
    } else if (p.type === "zstack") {
      mems.forEach(function(m){m.x=body.x;m.y=body.y;m._mhidden=false;});
      content=Math.max.apply(null,mems.map(function(m){return m.h;}));
    } else if (p.type === "split") {
      mems.forEach(function (m, i) {
        var horizontal = p.axis === "horizontal", count = Math.max(2, mems.length);
        m.x = body.x + (horizontal ? body.w * i / count : 0);
        m.y = body.y + (horizontal ? 0 : body.h * i / count);
        m.w = horizontal ? body.w / count : body.w;
        m.h = horizontal ? body.h : body.h / count;
        m._mhidden = false;
      });
      content = body.h;
    } else if (p.type === "flow") {
      var fl = NCT.FlowScaffold.make_flow("F", p.gutter, p.gap, p.align);
      var bs = fl.layout_children(body, mems.map(function (m) { return { x: m.w, y: m.h }; }));
      bs.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; });
      content = fl.content_height;
    } else if (p.type === "masonry") {
      var cols = Math.max(1, p.columns),
        colW = (body.w - p.gutter * (cols - 1)) / cols;
      var explicitSlots = mems.some(function (m) { return Number.isInteger(m.columnSlot); });
      if (!explicitSlots) {
        var mas = NCT.MasonryScaffold.make_masonry("M", cols, p.gutter, p.gap);
        var ms = mas.layout_children(body, mems.map(function (m) {
          return { x: colW, y: m.h * colW / Math.max(1, m.w) };
        }));
        ms.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; mems[i].w = r.w; mems[i].h = r.h; });
        content = mas.content_height;
      } else {
        // slotted members pin to their drop column, the rest keep the
        // engine's shortest-column flow (same column math, direct rects).
        var mny = [];
        for (var mk = 0; mk < cols; mk++) mny.push(body.y);
        mems.forEach(function (m) {
          var bc = Number.isInteger(m.columnSlot) ? Math.max(0, Math.min(cols - 1, m.columnSlot)) : mny.indexOf(Math.min.apply(null, mny));
          var mhh = m.h * colW / Math.max(1, m.w);
          m.x = body.x + bc * (colW + p.gutter); m.y = mny[bc]; m.w = colW; m.h = mhh;
          mny[bc] += mhh + p.gap;
        });
        content = Math.max.apply(null, mny) - body.y - p.gap;
      }
    } else if (p.type === "stagger") {
      var c2 = Math.max(1, p.columns),
        cw = (body.w - p.gutter * (c2 - 1)) / c2;
      var spans = mems.map(function (m) { return Math.max(1, Math.min(c2, Math.round(m.w / cw))); });
      var staggeredSlots = mems.some(function (m) { return Number.isInteger(m.columnSlot); });
      if (!staggeredSlots) {
        var st = NCT.StaggeredScaffold.make_staggered("S", c2, p.gutter, p.gap);
        var ss = st.layout_children(body,
          mems.map(function (m) { return { x: m.w, y: m.h }; }), spans);
        ss.forEach(function (b, i) { var r = b.layout(body); mems[i].x = r.x; mems[i].y = r.y; mems[i].w = r.w; mems[i].h = r.h; });
        content = st.content_height;
      } else {
        // slotted members pin their span's start column, the rest keep the
        // engine's row flow (same cursor math, direct rects).
        var sy = 0, scol = 0, srowH = 0;
        mems.forEach(function (m, k) {
          var span = spans[k], pin = Number.isInteger(m.columnSlot) ? Math.max(0, Math.min(c2 - 1, m.columnSlot)) : null;
          if (pin !== null) {
            if (scol > pin || pin + span > c2) { sy += srowH + p.gap; scol = 0; srowH = 0; }
            if (pin + span <= c2) scol = pin;
            else if (scol + span > c2) { sy += srowH + p.gap; scol = 0; srowH = 0; }
          } else if (scol + span > c2) { sy += srowH + p.gap; scol = 0; srowH = 0; }
          m.x = body.x + scol * (cw + p.gutter); m.y = body.y + sy;
          m.w = cw * span + p.gutter * (span - 1);
          scol += span; srowH = Math.max(srowH, m.h);
          if (scol >= c2) { sy += srowH + p.gap; scol = 0; srowH = 0; }
        });
        content = sy + srowH - (scol === 0 ? p.gap : 0);
      }
    } else if (p.type === "columns") {
      var c3 = Math.max(1, p.columns), wts = weights(p, c3), ws = wts ? wts.slice() : [];
      while (ws.length < c3) ws.push(1);
      var sc = NCT.Scaffold.create("C").split_columns("c", ws, p.gutter / Math.max(1, body.w));
      var rr = sc.resolve(body), nextY = Array(c3).fill(body.y);
      var explicitSlots=mems.some(function(m){return Number.isInteger(m.columnSlot);});
      var slotFit = (p.mode === "slots" || explicitSlots) && p.fit !== false;
      if (!explicitSlots) {
        var rowY=body.y,rowH=0;
        mems.forEach(function(m,k){var col=k%c3;if(col===0 && k){rowY+=rowH+p.gap;rowH=0;}m.x=rr.v["c"+col+".left"];m.y=rowY;if(slotFit)m.w=Math.max(40,Math.round(rr.v["c"+col+".right"]-m.x));rowH=Math.max(rowH,m.h);});
        content=rowY-body.y+rowH;
      } else mems.forEach(function (m, k) {
        var col = Number.isInteger(m.columnSlot) ? Math.max(0, Math.min(c3-1,m.columnSlot)) : k % c3;
        m.x = rr.v["c" + col + ".left"]; m.y = nextY[col];
        if (slotFit) m.w = Math.max(40, Math.round(rr.v["c" + col + ".right"] - rr.v["c" + col + ".left"]));
        nextY[col] += m.h + p.gap;
      });
      if(explicitSlots) content = Math.max.apply(null,nextY) - body.y - (mems.length ? p.gap : 0);
    } else if (p.type === "matrix") {
      var mg = matrixGeom(p, body.w);
      content = matrixRelayout(L, body, mems, p, mg);
    } else { // stack: exact running offset, full-width members
      var yy = body.y;
      mems.forEach(function (m, i) {
        m.x = body.x; m.y = yy; m.w = body.w; yy += m.h + (i < mems.length - 1 ? p.gap : 0);
      });
      content = yy - body.y;
    }
    if (!p.fixed) L.h = contentTop(L) + content + 8;
    if (env) { if (env.save) env.save(); if (env.refresh) env.refresh(); }
  }
  // Reflow descendants after their parent allocates them, then repeat when a
  // child's intrinsic height changes the parent's own allocation.
  function relayoutTree(root, env) {
    function walk(L, active) {
      if (active.indexOf(L.id) >= 0) return;
      active = active.concat(L.id);
      for (var pass = 0; pass < 3; pass++) {
        var mems = membersOf(env.items, L), before = mems.map(function (m) { return { x:m.x, y:m.y, w:m.w, h:m.h }; });
        relayout(L, { items: env.items });
        mems.forEach(function (m, i) {
          if (!m.layout) return;
          function shift(item, dx, dy) {
            membersOf(env.items, item).forEach(function (child) {
              child.x += dx; child.y += dy;
              if (child.layout) shift(child, dx, dy);
            });
          }
          shift(m, m.x - before[i].x, m.y - before[i].y);
          walk(m, active);
        });
        if (mems.every(function (m, i) { return !m.layout || (m.w === before[i].w && m.h === before[i].h); })) break;
      }
    }
    walk(root, []);
  }
  function resizedRect(rect, handle, dx, dy, snap) {
    var left=rect.x, top=rect.y, right=rect.x+rect.w, bottom=rect.y+rect.h;
    if (handle.indexOf("w") >= 0) left=Math.min(right-60, Math.max(0, snap(rect.x+dx)));
    if (handle.indexOf("e") >= 0) right=Math.max(left+60, snap(rect.x+rect.w+dx));
    if (handle.indexOf("n") >= 0) top=Math.min(bottom-40, Math.max(0, snap(rect.y+dy)));
    if (handle.indexOf("s") >= 0) bottom=Math.max(top+40, snap(rect.y+rect.h+dy));
    return {x:left,y:top,w:right-left,h:bottom-top};
  }
  function columnIndexAt(tracks,x) {
    for (var i=0;i<tracks.length;i++) if(x>=tracks[i].l && x<=tracks[i].r) return i;
    return null;
  }
  // matrix cell under a body-relative point: {r, c, index} into the row-major
  // member order, or null on gutters/outside. Unions shift the final landing
  // cell; the drop preview runs the same placement so the cue stays truthful.
  function matrixCellAt(p, bodyW, x, y) {
    if (!p || p.type !== "matrix") return null;
    var g = matrixGeom(p, bodyW), gut = p.gutter || 0, gap = p.gap || 0;
    var c = Math.floor(x / (g.cell + gut)), r = Math.floor(y / (g.cell + gap));
    if (r < 0 || c < 0 || r >= g.rows || c >= g.cols) return null;
    if (x - c * (g.cell + gut) > g.cell || y - r * (g.cell + gap) > g.cell) return null;
    return { r: r, c: c, index: r * g.cols + c };
  }
  // reading-order insertion index over member rects (layout coords, member
  // order): first member whose row contains the point and whose center is
  // past it, else the first member of a later row, else the end.
  function flowRefIndex(rects, x, y) {
    for (var i = 0; i < rects.length; i++) {
      var m = rects[i];
      if (y <= m.y + m.h * 0.5) {
        if (y >= m.y - m.h * 0.5) { if (x < m.x + m.w / 2) return i; else continue; }
        return i;
      }
    }
    return rects.length;
  }
  // vertical insertion index over member rects for stack boxes.
  function stackRefIndex(rects, y) {
    for (var i = 0; i < rects.length; i++) if (y < rects[i].y + rects[i].h / 2) return i;
    return rects.length;
  }
  return { columnIndexAt:columnIndexAt, matrixCellAt:matrixCellAt, flowRefIndex:flowRefIndex, stackRefIndex:stackRefIndex,
    resizedRect: resizedRect, relayoutTree: relayoutTree, membersOf: membersOf, bodyOf: bodyOf, chromeH: chromeH, contentTop: contentTop, tabRect: tabRect,
    tabIndexAt: tabIndexAt, closeRect: closeRect, summary: summary, relayout: relayout,
    weights: weights, syncWeights: syncWeights, matrixGeom: matrixGeom };
})();
