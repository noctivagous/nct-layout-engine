/* Preview rendering for palette cards. */
var NCTPaletteThumbnails = (function () {
  var TW = 164; // card content width in css px
  function thumbH(d) { return Math.max(44, Math.min(96, Math.round(TW * d.dh / d.dw))); }
  function drawLayoutThumb(c, r, layout) {
    var t = (layout && layout.type) || "empty";
    var shaded=NCTStudioThemes.get().dimensional;
    if(shaded) {var bg=c.createLinearGradient(0,r.y,0,r.y+r.h);bg.addColorStop(0,'#30333a');bg.addColorStop(1,'#1d2025');c.fillStyle=bg;c.fillRect(r.x,r.y,r.w,r.h);}
    c.setLineDash([4, 3]);
    c.strokeStyle = shaded ? "rgba(120,170,244,0.65)" : "rgba(92,184,92,0.6)"; c.lineWidth = 1;
    c.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
    c.setLineDash([]);
    if (t === 'empty') return;
    var bx = r.x + 5, by = r.y + 5, bw = r.w - 10, bh = r.h - 10;
    function block(x, y, w, h) { c.fillStyle = shaded ? "rgba(74,138,244,0.28)" : "rgba(92,184,92,0.55)"; c.fillRect(bx + x * bw, by + y * bh, w * bw, h * bh); }
    var i, j;
    if (t === 'matrix') {
      var cols=Math.max(1,layout.columns || 3), rows=Math.max(1,layout.rows || 3), gap=3;
      var cell=Math.max(0,Math.min((bw-gap*(cols-1))/cols,(bh-gap*(rows-1))/rows));
      var mx=bx+(bw-(cell*cols+gap*(cols-1)))/2,my=by+(bh-(cell*rows+gap*(rows-1)))/2;
      c.fillStyle=shaded?'rgba(74,138,244,0.28)':'rgba(92,184,92,0.55)';
      for(j=0;j<rows;j++)for(i=0;i<cols;i++)c.fillRect(mx+i*(cell+gap),my+j*(cell+gap),cell,cell);
    }
    else if (t === "columns") { for (i = 0; i < 3; i++) block(i / 3 + 0.02, 0, 0.29, 1); }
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
      if (d.make) { var control=d.make(); NCTControlPresentation.apply(control,d.presentation); NCTControlPresentation.draw(c,control,r,d.presentation,d.label); }
      else drawLayoutThumb(c, r, d.layout);
    } catch (e) { /* leave the well background */ }
  }
  return {draw:drawThumb};
})();
