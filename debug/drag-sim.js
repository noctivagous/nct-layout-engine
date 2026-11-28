/* Synthetic pointer drags against the builder #stage canvas.
 * Coordinates are canvas pixels: layout = canvas - {x: stage.x, y: stage.y}
 * with stage at {x:40, y:30} by default (read window.NCTG.stage live).
 *   await NCTDragSim.click("#stage", 104, 66);            // selectOnly
 *   await NCTDragSim.drag("#stage", [194,184], [[280,150],[446,104]]);
 * Each entry resolves after the events dispatch; callers wait as needed.
 * Classic script; browser only. */
var NCTDragSim = (function () {
  function canvas(sel) {
    var cv = typeof sel === "string" ? document.querySelector(sel) : sel;
    if (!cv) throw new Error("Canvas not found: " + sel);
    return cv;
  }
  function fire(cv, type, x, y) {
    var r = cv.getBoundingClientRect();
    cv.dispatchEvent(new PointerEvent(type, {
      pointerId: 42, isPrimary: true,
      clientX: r.left + x, clientY: r.top + y,
      bubbles: true, cancelable: true
    }));
  }
  function wait(ms) { return new Promise(function (res) { setTimeout(res, ms); }); }
  async function click(sel, x, y, settle) {
    var cv = canvas(sel);
    fire(cv, "pointerdown", x, y); await wait(80);
    fire(cv, "pointerup", x, y); await wait(settle == null ? 250 : settle);
  }
  async function drag(sel, from, via, settle) {
    var cv = canvas(sel);
    fire(cv, "pointerdown", from[0], from[1]); await wait(80);
    for (var i = 0; i < via.length; i++) {
      fire(cv, "pointermove", via[i][0], via[i][1]); await wait(80);
    }
    await wait(120);
  }
  async function drop(sel, from, via, to, settle) {
    await drag(sel, from, via);
    canvas(sel); // re-resolve after layout shifts
    var cv = canvas(sel);
    fire(cv, "pointerup", to[0], to[1]); await wait(settle == null ? 300 : settle);
  }
  return { fire: fire, wait: wait, click: click, drag: drag, drop: drop };
})();
