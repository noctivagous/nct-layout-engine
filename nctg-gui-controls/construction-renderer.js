/* Construction guides for layout scaffolds, independent of builder state. */
var NCTConstructionRenderer = (function () {
  // interior construction lines: what this box allows, drawn under members.
  // columnar boxes show track dividers + gutter bands; matrix shows its grid
  // (+ union outlines); flow/stack show one slot cell per member, nested
  // layouts included. Every box draws its own lines, colored and dashed by
  // nesting level so subnode structure reads at a glance.
  var CONSTR_LEVELS = [
    { track: "rgba(92,184,92,0.06)", gut: "rgba(92,184,92,0.10)", div: "rgba(123,224,123,0.55)", edge: "rgba(92,184,92,0.35)", union: "#7be07b", slot: "rgba(92,184,92,0.45)", dash: [4, 3] },
    { track: "rgba(94,196,210,0.06)", gut: "rgba(94,196,210,0.12)", div: "rgba(140,220,235,0.60)", edge: "rgba(94,196,210,0.40)", union: "#8ce8f5", slot: "rgba(94,196,210,0.50)", dash: [7, 3] },
    { track: "rgba(168,140,235,0.07)", gut: "rgba(168,140,235,0.13)", div: "rgba(200,175,245,0.60)", edge: "rgba(168,140,235,0.42)", union: "#c9aef7", slot: "rgba(168,140,235,0.50)", dash: [2, 3] },
    { track: "rgba(230,180,90,0.07)", gut: "rgba(230,180,90,0.13)", div: "rgba(245,205,130,0.60)", edge: "rgba(230,180,90,0.42)", union: "#f5cd82", slot: "rgba(230,180,90,0.50)", dash: [8, 3, 2, 3] }
  ];
  function drawConstruction(g, it, st, env) {
    var bodyOf=env.bodyOf, treeAncestors=env.treeAncestors, trackGeom=env.trackGeom, memsOf=env.memsOf;
    var b = bodyOf(it);
    var p = it.layout, k, lv = treeAncestors(it).length, cs = CONSTR_LEVELS[lv % CONSTR_LEVELS.length];
    g.save(); g.beginPath(); g.rect(st.x + b.x, st.y + b.y, b.w, b.h); g.clip();
    if (p.type === "columns" || p.type === "masonry" || p.type === "stagger") {
      var tg = trackGeom(it);
      if (tg) {
        for (k = 0; k < tg.tracks.length; k++) {
          g.fillStyle = cs.track;
          g.fillRect(st.x + tg.tracks[k].l, st.y + b.y, tg.tracks[k].r - tg.tracks[k].l, b.h);
        }
        g.setLineDash(cs.dash);
        for (k = 0; k < tg.guts.length; k++) {
          var gu = tg.guts[k];
          g.fillStyle = cs.gut;
          g.fillRect(st.x + gu.l, st.y + b.y, Math.max(0, gu.r - gu.l), b.h);
          g.strokeStyle = cs.div; g.lineWidth = 1;
          g.beginPath(); g.moveTo(st.x + gu.c + .5, st.y + b.y); g.lineTo(st.x + gu.c + .5, st.y + b.y + b.h); g.stroke();
          g.strokeStyle = cs.edge;
          g.beginPath(); g.moveTo(st.x + gu.r + .5, st.y + b.y); g.lineTo(st.x + gu.r + .5, st.y + b.y + b.h); g.stroke();
        }
        g.setLineDash([]);
        // subnode slot cells: one outline per member, like flow/stack.
        var cg = p.gap || 0;
        g.setLineDash(cs.dash);
        g.strokeStyle = cs.slot; g.lineWidth = 1;
        memsOf(it).forEach(function (m) {
          g.strokeRect(st.x + m.x - cg / 2 + .5, st.y + m.y - cg / 2 + .5, m.w + cg - 1, m.h + cg - 1);
        });
        g.setLineDash([]);
      }
    } else if (p.type === "matrix") {
      var mg = NCTLayout.matrixGeom(p, b.w), gut = p.gutter || 0, gapm = p.gap || 0;
      g.strokeStyle = cs.edge; g.lineWidth = 1;
      if (lv > 0) g.setLineDash(cs.dash); // top-level grid stays solid as before
      g.beginPath();
      for (k = 0; k <= mg.cols; k++) {
        var lx = st.x + b.x + k * (mg.cell + gut) - (k ? gut : 0) + .5;
        g.moveTo(lx, st.y + b.y); g.lineTo(lx, st.y + b.y + b.h);
      }
      for (k = 0; k <= mg.rows; k++) {
        var ly = st.y + b.y + k * (mg.cell + gapm) - (k ? gapm : 0) + .5;
        g.moveTo(st.x + b.x, ly); g.lineTo(st.x + b.x + b.w, ly);
      }
      g.stroke(); g.setLineDash([]);
      // union outlines
      (p.unions || []).forEach(function (u) {
        g.strokeStyle = cs.union; g.lineWidth = 2; g.setLineDash([]);
        g.strokeRect(st.x + b.x + u.c * (mg.cell + gut) + .5, st.y + b.y + u.r * (mg.cell + gapm) + .5,
          u.cs * mg.cell + (u.cs - 1) * gut - 1, u.rs * mg.cell + (u.rs - 1) * gapm - 1);
      });
    } else if (p.type === "baseline") {
      var interval=Number.isFinite(p.interval)&&p.interval>0?p.interval:16;
      g.strokeStyle='rgba(115,167,245,.32)';g.lineWidth=1;g.setLineDash([2,3]);g.beginPath();
      for(var by=0;by<=b.h;by+=interval){g.moveTo(st.x+b.x,st.y+b.y+by+.5);g.lineTo(st.x+b.x+b.w,st.y+b.y+by+.5);}
      g.stroke();g.setLineDash([]);
    } else if (p.type === "flow" || p.type === "stack" || p.type === "hstack" || p.type === "zstack") {
      var gap = p.gap || 0;
      g.setLineDash(cs.dash);
      g.strokeStyle = cs.slot; g.lineWidth = 1;
      memsOf(it).forEach(function (m) {
        g.strokeRect(st.x + m.x - gap / 2 + .5, st.y + m.y - gap / 2 + .5, m.w + gap - 1, m.h + gap - 1);
      });
      g.setLineDash([]);
    }
    g.restore();
  }
  return {draw:drawConstruction};
})();
