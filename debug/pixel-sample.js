/* Canvas pixel probes for verifying construction-line colors and dashes.
 * The builder stage is a 2D canvas without preserveDrawingBuffer, but reads
 * issued from the page itself (same task, between frames) see the bitmap.
 *   NCTPixel.at("#stage", 218, 134)            // [r,g,b,a] in CSS px
 *   NCTPixel.sweep("#stage", 218,100, 218,200, 9)
 *   NCTPixel.hits("#stage", 361, 115,145)     // non-backdrop runs + colors
 * Classic script; browser only. */
var NCTPixel = (function () {
  function ctxOf(sel) {
    var cv = typeof sel === "string" ? document.querySelector(sel) : sel;
    if (!cv) throw new Error("Canvas not found: " + sel);
    var r = cv.getBoundingClientRect();
    return { g: cv.getContext("2d"), scale: cv.width / Math.max(1, r.width) };
  }
  function at(sel, x, y) {
    var c = ctxOf(sel);
    try {
      var d = c.g.getImageData(Math.round(x * c.scale), Math.round(y * c.scale), 1, 1).data;
      return [d[0], d[1], d[2], d[3]];
    } catch (e) { return "ERR"; }
  }
  function sweep(sel, x0, y0, x1, y1, n) {
    var out = [];
    for (var i = 0; i < n; i++) {
      var t = n === 1 ? 0 : i / (n - 1);
      out.push(at(sel, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t));
    }
    return out;
  }
  function isBackdrop(px, base) {
    base = base || [36, 49, 39];
    return Math.abs(px[0] - base[0]) < 12 && Math.abs(px[1] - base[1]) < 12 && Math.abs(px[2] - base[2]) < 12;
  }
  // dense vertical scan: returns runs of non-backdrop pixels (dash rhythm)
  // plus each run's average color, for identifying level colors.
  function hits(sel, x, y0, y1) {
    var c = ctxOf(sel), runs = [], cur = null;
    for (var y = y0; y <= y1; y++) {
      var p = at(sel, x, y);
      if (p !== "ERR" && !isBackdrop(p)) {
        if (!cur) cur = { y0: y, y1: y, sum: [0, 0, 0], n: 0 };
        cur.y1 = y; cur.sum[0] += p[0]; cur.sum[1] += p[1]; cur.sum[2] += p[2]; cur.n++;
      } else if (cur) { runs.push(cur); cur = null; }
    }
    if (cur) runs.push(cur);
    return runs.map(function (r) {
      return { y0: r.y0, y1: r.y1, color: [Math.round(r.sum[0] / r.n), Math.round(r.sum[1] / r.n), Math.round(r.sum[2] / r.n)] };
    });
  }
  return { at: at, sweep: sweep, hits: hits, isBackdrop: isBackdrop };
})();
