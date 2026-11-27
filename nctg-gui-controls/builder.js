/* NCTG GUI Builder — palette + resizable stage + arrange/play.
 * Stage chrome (columns, content area, profile) comes from the NCT engine. */
(function () {
  var K = Studio;
  var canvas = document.getElementById("stage"), wrap = document.getElementById("wrap");
  var g = canvas.getContext("2d"), DPR = window.devicePixelRatio || 1;
  var STORE = "nctg-builder-v1", SNAP = 8;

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
      var arr = JSON.parse(localStorage.getItem(STORE) || "null");
      if (Array.isArray(arr)) arr.forEach(function (d) { if (kindOf(d.kind)) place(d.kind, d.x, d.y, d.w, d.h, true); });
    } catch (e) { /* ignore */ }
  }
  function place(kind, x, y, w, h, quiet) {
    var def = kindOf(kind);
    var it = { id: ++uid, kind: kind, label: def.label, x: sn(x), y: sn(y),
      w: Math.max(60, w || def.dw), h: Math.max(40, h || def.dh), ctl: def.make() };
    items.push(it); selected = it;
    if (!quiet) save();
    refreshInspector();
    return it;
  }

  function fit() {
    var r = wrap.getBoundingClientRect();
    canvas.width = r.width * DPR; canvas.height = r.height * DPR;
    canvas.style.width = r.width + "px"; canvas.style.height = r.height + "px";
  }
  new ResizeObserver(fit).observe(wrap); fit();

  function stageRect() { return { x: stage.x, y: stage.y, w: stage.w, h: stage.h }; }
  function device() { return NCT.Device.pick({ x: 0, y: 0, w: stage.w, h: stage.h }); }

  var last = performance.now();
  function frame(now) {
    var dt = Math.min(0.05, (now - last) / 1000); last = now;
    items.forEach(function (it) { if (it.ctl.tick) it.ctl.tick(dt, now / 1000); });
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
      g.fillStyle = "rgba(74,138,244,0.07)"; g.fillRect(x1, st.y, x2 - x1, st.h);
      g.fillStyle = "rgba(74,138,244,0.5)"; g.font = "9px system-ui"; g.textAlign = "left";
      g.fillText(String(i + 1), x1 + 3, st.y + 12);
    }
    // content-area inset box (engine frame)
    var fr = NCT.Scaffold.inset_frame("C", 16).layout_box(st);
    g.strokeStyle = "rgba(74,138,244,0.4)"; g.strokeRect(fr.x, fr.y, fr.w, fr.h);
    // instances (no cards — controls sit on the sheet like hardware)
    items.forEach(function (it) {
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      it.ctl.draw(g, r);
      if (it === selected) {
        g.strokeStyle = "#4a8af4"; g.lineWidth = 1.5;
        g.strokeRect(r.x - 3, r.y - 3, r.w + 6, r.h + 6);
        if (mode === "arrange") {
          g.fillStyle = "#4a8af4";
          g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
        }
      }
    });
    // stage resize handle
    g.fillStyle = "#3a3c3f";
    g.fillRect(st.x + st.w - 10, st.y + st.h - 10, 10, 10);
    // status
    var over = items.some(function (it) { return it.x + it.w > st.w + 1 || it.y + it.h > st.h + 1; });
    document.getElementById("status").textContent =
      pick.profile.id + " " + pick.orientation + " · " + pick.profile.columns + " cols · " +
      items.length + " controls · " + (over ? "OVERFLOW" : "layout ok");
  }

  function toStage(p) {
    var r = canvas.getBoundingClientRect();
    return { x: p.x - r.left - stage.x, y: p.y - r.top - stage.y };
  }
  function hit(p) {
    for (var i = items.length - 1; i >= 0; i--) {
      var it = items[i], r = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
      if (K.contains(r, p)) return it;
    }
    return null;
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
      if (it) {
        selected = it;
        var ir = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
        if (p.x >= ir.x + ir.w - 4 && p.y >= ir.y + ir.h - 4) drag = { t: "resize", it: it };
        else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y };
      } else { selected = null; drag = null; }
      refreshInspector();
    } else if (selected || hit(p)) {
      var t = selected && K.contains({ x: stage.x + selected.x, y: stage.y + selected.y, w: selected.w, h: selected.h }, p) ? selected : hit(p);
      if (t) { selected = t; if (t.ctl.down) { drag = { t: "use", it: t }; t.ctl.down({ x: stage.x + t.x, y: stage.y + t.y, w: t.w, h: t.h }, p); } refreshInspector(); }
    }
  });
  canvas.addEventListener("pointermove", function (e) {
    if (!drag) return;
    var r = canvas.getBoundingClientRect(), p = { x: e.clientX - r.left, y: e.clientY - r.top };
    if (drag.t === "stage") {
      stage.w = Math.max(320, sn(p.x - stage.x)); stage.h = Math.max(240, sn(p.y - stage.y)); save();
    } else if (drag.t === "move") {
      drag.it.x = Math.max(0, sn(p.x - stage.x - drag.dx));
      drag.it.y = Math.max(0, sn(p.y - stage.y - drag.dy)); save(); refreshInspector();
    } else if (drag.t === "resize") {
      drag.it.w = Math.max(60, sn(p.x - stage.x - drag.it.x));
      drag.it.h = Math.max(40, sn(p.y - stage.y - drag.it.y)); save(); refreshInspector();
    } else if (drag.t === "use" && drag.it.ctl.move) {
      drag.it.ctl.move({ x: stage.x + drag.it.x, y: stage.y + drag.it.y, w: drag.it.w, h: drag.it.h }, p);
    }
  });
  window.addEventListener("pointerup", function () { drag = null; document.getElementById("ghost").style.display = "none"; });

  // palette: click to place, drag with ghost to drop
  var pal = document.getElementById("pal"), ghost = document.getElementById("ghost"), gKind = null, gDown = null;
  KINDS.forEach(function (d) {
    var el = document.createElement("div");
    el.className = "card"; el.innerHTML = "<b></b><span></span>";
    el.querySelector("b").textContent = d.label;
    el.querySelector("span").textContent = d.dw + "×" + d.dh;
    el.addEventListener("pointerdown", function (e) { gKind = d.kind; gDown = { x: e.clientX, y: e.clientY }; });
    pal.appendChild(el);
  });
  var palHead = document.createElement("h2"); palHead.textContent = "CONTROL PALETTE";
  pal.insertBefore(palHead, pal.firstChild);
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
        place(gKind, Math.max(0, s.x - d2.dw / 2), Math.max(0, s.y - 20), d2.dw, d2.dh);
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
    if (!selected) {
      insp.innerHTML += "<div class='hint'>Arrange: drag controls to move, corner to resize, stage handle to grow the window.<br><br>Play: use the controls for real.<br><br>Click a palette card to place.</div>";
      return;
    }
    var it = selected;
    insp.innerHTML += "<div style='font-weight:700;margin-bottom:4px'>" + it.label + "</div>";
    [["x", 0, 1200], ["y", 0, 900], ["w", 60, 700], ["h", 40, 500]].forEach(function ([k, mn, mx]) {
      var max = k === "x" ? stage.w : k === "y" ? stage.h : mx;
      var lab = document.createElement("label");
      lab.innerHTML = "<span style='width:14px'>" + k.toUpperCase() + "</span>";
      var nm = document.createElement("input");
      nm.type = "number"; nm.value = Math.round(it[k]);
      var rg = makeSlider(mn, max, it[k], function (v) { it[k] = Math.round(v); nm.value = Math.round(it[k]); save(); });
      nm.addEventListener("change", function () { it[k] = Math.max(mn, +nm.value || mn); rg._set(it[k]); save(); });
      lab.appendChild(rg); lab.appendChild(nm); insp.appendChild(lab);
    });
    [["Duplicate", function () { place(it.kind, it.x + 16, it.y + 16, it.w, it.h); }],
      ["Delete", function () { items.splice(items.indexOf(it), 1); selected = null; save(); refreshInspector(); }],
      ["Front", function () { items.splice(items.indexOf(it), 1); items.push(it); save(); }]].forEach(function ([t, fn]) {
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
  document.getElementById("bReset").addEventListener("click", function () {
    items = []; selected = null;
    [["fader", 24, 24, 90, 270], ["knob", 130, 24, 110, 140], ["vu", 260, 24, 64, 200],
     ["smr", 340, 24, 150, 44], ["pad", 340, 90, 110, 130],
     ["tr", 24, 310, 500, 220], ["adsr", 540, 310, 340, 210]].forEach(function (s) {
      place(s[0], s[1], s[2], s[3], s[4], true);
    });
    save(); selected = null; refreshInspector();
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
      items.splice(items.indexOf(selected), 1); selected = null; save(); refreshInspector();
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

  load();
  if (!items.length) document.getElementById("bReset").click();
  refreshInspector();
  requestAnimationFrame(frame);
})();
