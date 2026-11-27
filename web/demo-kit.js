/* DemoKit — tiny canvas + assertion helpers for the NCT web demos. Classic script. */
var DemoKit = (function () {
  var INK = "#c2c3c4", DIM = "#8a8d90", ACCENT = "#4a8af4", GOOD = "#3dd68c", BAD = "#ff4a3d";
  var results = [];
  function assert(name, cond, detail) {
    results.push({ name: name, pass: !!cond, detail: detail || "" });
  }
  function reset() { results = []; }
  function summary() {
    var p = results.filter(function (r) { return r.pass; }).length;
    return { pass: p, fail: results.length - p, total: results.length };
  }
  function render(intoId) {
    var box = document.getElementById(intoId || "asserts");
    var s = summary();
    var html = "<div class='sum " + (s.fail ? "fail" : "pass") + "'>" +
      (s.fail ? "FAIL" : "PASS") + " — " + s.pass + "/" + s.total + " checks</div>";
    results.forEach(function (r) {
      html += "<div class='row " + (r.pass ? "pass" : "fail") + "'><span class='badge'>" +
        (r.pass ? "PASS" : "FAIL") + "</span><span class='nm'>" + r.name + "</span>" +
        (r.detail ? "<span class='dt'>" + r.detail + "</span>" : "") + "</div>";
    });
    box.innerHTML = html;
  }
  function ctx2d(id, w, h) {
    var c = document.getElementById(id);
    var dpr = window.devicePixelRatio || 1;
    c.width = w * dpr; c.height = h * dpr;
    c.style.width = w + "px"; c.style.height = h + "px";
    var g = c.getContext("2d");
    g.scale(dpr, dpr);
    g.fillStyle = "#1e1f22"; g.fillRect(0, 0, w, h);
    return g;
  }
  function rect(g, r, fill, stroke, width) {
    if (fill) { g.fillStyle = fill; g.fillRect(r.x, r.y, r.w, r.h); }
    if (stroke) { g.strokeStyle = stroke; g.lineWidth = width || 1; g.strokeRect(r.x + .5, r.y + .5, r.w, r.h); }
  }
  function label(g, text, x, y, color, size, align) {
    g.fillStyle = color || INK;
    g.font = (size || 11) + "px system-ui, sans-serif";
    g.textAlign = align || "left";
    g.fillText(text, x, y);
  }
  function vline(g, x, h, color, dash) {
    g.strokeStyle = color || "rgba(74,138,244,0.35)";
    g.lineWidth = 1;
    g.setLineDash(dash || []);
    g.beginPath(); g.moveTo(x + .5, 0); g.lineTo(x + .5, h); g.stroke();
    g.setLineDash([]);
  }
  function hline(g, y, w, color) {
    g.strokeStyle = color || "rgba(255,255,255,0.12)";
    g.lineWidth = 1;
    g.beginPath(); g.moveTo(0, y + .5); g.lineTo(w, y + .5); g.stroke();
  }
  return { assert: assert, reset: reset, summary: summary, render: render, ctx2d: ctx2d, rect: rect,
    label: label, vline: vline, hline: hline,
    INK: INK, DIM: DIM, ACCENT: ACCENT, GOOD: GOOD, BAD: BAD };
})();
