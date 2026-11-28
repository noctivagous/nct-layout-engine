/* nctg studio — canvas control kit. Real instrument controls, no cards.
 * Every control draws itself inside a rect handed to it by the NCT engine;
 * pointer handling is per-control hit regions. Classic script. */
var Studio = (function () {
  var INK = "#c8cacc", DIM = "#8a8d90", ACC = "#5cb85c", GOOD = "#3dd68c",
    WARN = "#f2c94c", BAD = "#ff4a3d";

  var UI = '"Inter","IBM Plex Sans",Arial,sans-serif';
  var MONO = '"JetBrains Mono","IBM Plex Mono","Courier New",monospace';
  var DISP = '"Space Grotesk","Archivo",Arial,sans-serif';
  function T(g, txt, x, y, size, color, align, bold, mono) {
    if (g.__nctHiddenLabel && typeof txt === "string" && (txt === g.__nctHiddenLabel || txt.indexOf(g.__nctHiddenLabel + " ") === 0)) return;
    g.fillStyle = color || DIM;
    g.font = (bold ? "600 " : "") + (size || 10) + "px " + (mono ? MONO : UI);
    try { g.letterSpacing = "0px"; } catch (e) { /* older canvas */ }
    g.textAlign = align || "left"; g.textBaseline = "alphabetic";
    g.fillText(txt, x, y);
  }
  function TM(g, txt, x, y, size, color, align) { T(g, txt, x, y, size, color, align, false, true); }
  function panel(g, r, title, sub) {
    var grad = g.createLinearGradient(0, r.y, 0, r.y + r.h);
    grad.addColorStop(0, "#232527"); grad.addColorStop(1, "#1a1b1d");
    g.fillStyle = grad;
    g.beginPath(); g.roundRect(r.x, r.y, r.w, r.h, 8); g.fill();
    g.strokeStyle = "#000"; g.lineWidth = 1.5; g.stroke();
    // corner screws
    g.fillStyle = "#0c0c0d";
    [[r.x + 9, r.y + 9], [r.x + r.w - 9, r.y + 9], [r.x + 9, r.y + r.h - 9], [r.x + r.w - 9, r.y + r.h - 9]]
      .forEach(function (p) { g.beginPath(); g.arc(p[0], p[1], 3, 0, 7); g.fill(); });
    g.fillStyle = INK;
    g.font = "600 11px " + DISP;
    try { g.letterSpacing = "2px"; } catch (e) { /* older canvas */ }
    g.textAlign = "left"; g.textBaseline = "alphabetic";
    g.fillText(title.toUpperCase(), r.x + 14, r.y + 22);
    try { g.letterSpacing = "0px"; } catch (e) { /* older canvas */ }
    if (sub) T(g, sub, r.x + 14, r.y + 36, 10, DIM);
    return { x: r.x + 14, y: r.y + 46, w: r.w - 28, h: r.h - 56 };
  }
  function contains(r, p) { return p.x >= r.x && p.x <= r.x + r.w && p.y >= r.y && p.y <= r.y + r.h; }

  function theme() { return NCTStudioThemes.get(); }
  function box(g, r, radius, top, bottom, stroke) {
    var t=theme(), w=Math.max(0,r.w), h=Math.max(0,r.h), rad=Math.max(0,Math.min(radius,w/2,h/2));
    if (!w || !h) return;
    g.beginPath();g.roundRect(r.x,r.y,w,h,rad);
    if (t.dimensional && bottom) {var fill=g.createLinearGradient(0,r.y,0,r.y+h);fill.addColorStop(0,top);fill.addColorStop(1,bottom);g.fillStyle=fill;} else g.fillStyle=top;
    g.fill();if(stroke){g.strokeStyle=stroke;g.lineWidth=1;g.stroke();}
    if(t.dimensional && w>4 && h>4){g.fillStyle='rgba(255,255,255,.10)';g.fillRect(r.x+2,r.y+1,w-4,1);}
  }
  function well(g,r) { box(g,r,4,theme().well,null,'#08090a'); }
  function valueText(g,txt,x,y) { TM(g,String(txt),x,y,10,theme().accentText,'center'); }

  /* ---- fader: vertical drag 0..1 ---- */
  function Fader(label, fmt) {
    var v = 0.7;
    return {
      kind: "fader", label: label, get: function () { return v; }, set: function (n) { if(Number.isFinite(n))v=Math.max(0,Math.min(1,n)); },
      snapshot:function(){return {value:v};},restore:function(s){if(s && Number.isFinite(s.value))this.set(s.value);},
      draw: function (g, r) {
        var t=theme(), sx=r.x+r.w/2, width=Math.min(36,Math.max(14,r.w*.55));
        var track={x:sx-width/2,y:r.y+2,w:width,h:Math.max(0,r.h-4)};
        well(g,track);
        g.fillStyle=t.dimensional?'#292d31':'#555e68';g.fillRect(sx-1,track.y+4,2,Math.max(0,track.h-8));
        var capH=Math.min(34,Math.max(12,track.h*.25)),cy=track.y+(1-v)*track.h;
        var cap={x:track.x+2,y:Math.max(track.y,Math.min(track.y+track.h-capH,cy-capH/2)),w:Math.max(0,width-4),h:capH};
        box(g,cap,3,t.dimensional?'#43484d':'#646e79',t.dimensional?'#222529':null,t.border);
        g.fillStyle=t.dimensional?'#111':'#d1d8de';g.fillRect(cap.x+5,cap.y+cap.h/2,Math.max(0,cap.w-10),1);
        T(g,label+'  '+fmt(v),sx,r.y-6,10,t.muted,'center');
      },
      down: function (r, p) { this.move(r, p); return true; },
      move: function (r, p) { v = Math.max(0, Math.min(1, 1 - (p.y - r.y) / r.h)); }
    };
  }

  /* ---- knob: vertical drag rotary ---- */
  function Knob(label, fmt, detents, endless) {
    var v = 0.65;
    return {
      kind: "knob", label: label, get: function () { return v; },
      snapshot:function(){return {value:v};},restore:function(s){if(s && Number.isFinite(s.value))v=endless?s.value:Math.max(0,Math.min(1,s.value));},
      draw: function (g, r) {
        var t=theme(), c={x:r.x+r.w/2,y:r.y+r.h/2-6},rad=Math.max(2,Math.min(r.w,r.h-24)/2-3);
        var normalized=endless?((v%1)+1)%1:v;
        var vv=detents?Math.round(normalized*detents)/detents:normalized;
        if(t.dimensional){g.save();g.shadowColor='rgba(0,0,0,.65)';g.shadowBlur=7;g.shadowOffsetY=3;}
        var fill=t.surface;
        if(t.dimensional){fill=g.createRadialGradient(c.x-rad*.35,c.y-rad*.4,1,c.x,c.y,rad*1.3);fill.addColorStop(0,'#555c63');fill.addColorStop(.45,'#303438');fill.addColorStop(1,'#191b1d');}
        g.fillStyle=fill;g.beginPath();g.arc(c.x,c.y,rad,0,Math.PI*2);g.fill();g.strokeStyle=t.border;g.lineWidth=1;g.stroke();if(t.dimensional)g.restore();
        for(var i=0;i<=24;i++){var a=(-240+i*300/24)*Math.PI/180;g.fillStyle=i/24<=vv?t.accent:'#22262a';g.beginPath();g.arc(c.x+Math.cos(a)*rad*.78,c.y+Math.sin(a)*rad*.78,Math.max(1,rad*.035),0,Math.PI*2);g.fill();}
        g.fillStyle=t.well;g.beginPath();g.arc(c.x,c.y,rad*.62,0,Math.PI*2);g.fill();g.strokeStyle='#08090a';g.stroke();
        var b=(-240+vv*300)*Math.PI/180;g.beginPath();g.moveTo(c.x+Math.cos(b)*rad*.2,c.y+Math.sin(b)*rad*.2);g.lineTo(c.x+Math.cos(b)*rad*.52,c.y+Math.sin(b)*rad*.52);g.strokeStyle=t.accentText;g.lineWidth=2;g.stroke();
        T(g,label,c.x,r.y+r.h-12,9,t.muted,'center');valueText(g,fmt(vv),c.x,r.y+r.h);
      },
      down: function (r, p) { this._y = p.y; this._v = v; return true; },
      move: function (r, p) { var next=this._v+(this._y-p.y)/160;v=endless?next:Math.max(0,Math.min(1,next)); }
    };
  }

  /* ---- VU: animated ---- */
  function VU(label) {
    var lvl = 0.5, peak = 0, pt = 0;
    return {
      kind: "vu", label: label,
      tick: function (dt, t) {
        lvl += (Math.random() - 0.5) * 0.3;
        lvl = Math.max(0.08, Math.min(1, lvl * 0.94 + 0.06 * Math.abs(Math.sin(t * 2.1))));
        if (lvl > peak) { peak = lvl; pt = 1.2; } else { pt -= dt; if (pt <= 0) peak = Math.max(peak - dt * 0.8, lvl); }
      },
      draw: function (g, r) {
        var t=theme();well(g,r);
        var h = r.h * lvl;
        var gg = g.createLinearGradient(0, r.y + r.h, 0, r.y);
        gg.addColorStop(0, "#1a5a2a"); gg.addColorStop(0.7, "#7ab82a"); gg.addColorStop(1, "#f2c94c");
        g.fillStyle = gg; g.fillRect(r.x + 2, r.y + r.h - h, r.w - 4, h);
        g.fillStyle = BAD; g.fillRect(r.x + 2, r.y + r.h * (1 - peak), r.w - 4, 2);
        T(g, label, r.x + r.w / 2, r.y + r.h + 16, 9, DIM, "center");
      },
      down: function () { return false; }, move: function () { }
    };
  }

  /* ---- SMR triple gate ---- */
  function SMR() {
    var s = { S: false, M: false, R: false };
    var cols = { S: "#f2c94c", M: "#9a9c9e", R: "#ff4a3d" };
    return {
      kind: "smr", get: function () { return s; },
      snapshot:function(){return {S:s.S,M:s.M,R:s.R};},restore:function(v){if(v && ['S','M','R'].every(function(k){return typeof v[k]==='boolean';}))s={S:v.S,M:v.M,R:v.R};},
      draw: function (g, r) {
        var bw = r.w / 3;
        ["S", "M", "R"].forEach(function (k, i) {
          var b = { x: r.x + i * bw + 2, y: r.y, w: bw - 4, h: r.h };
          var t=theme();
          box(g,b,3,s[k]?cols[k]:(t.dimensional?'#383c40':t.surface),!s[k]&&t.dimensional?'#202326':null,s[k]?cols[k]:t.border);
          T(g,k,b.x+b.w/2,b.y+b.h/2+4,11,s[k]?'#101317':t.muted,'center',true);
        });
      },
      down: function (r, p) {
        var i = Math.max(0, Math.min(2, Math.floor((p.x - r.x) / (r.w / 3))));
        var k = ["S", "M", "R"][i]; s[k] = !s[k]; return true;
      },
      move: function () { }
    };
  }

  /* ---- trim: horizontal mini slider ---- */
  function Trim(label) {
    var v = 0.5;
    return {
      kind: "trim", label: label, get: function () { return v; },
      snapshot:function(){return {value:v};},restore:function(s){if(s && Number.isFinite(s.value))v=Math.max(0,Math.min(1,s.value));},
      draw: function (g, r) {
        var t=theme(), y=r.y+r.h/2, x=r.x+8, w=Math.max(0,r.w-16);
        well(g,{x:x,y:y-3,w:w,h:6});
        g.fillStyle=t.accentDark;g.fillRect(x+2,y-2,Math.max(0,(w-4)*v),4);
        box(g,{x:x+w*v-8,y:y-12,w:16,h:24},3,t.dimensional?'#50565c':'#68737d',t.dimensional?'#262a2e':null,t.border);
        T(g,label+' '+((v*24-12).toFixed(1)),r.x,r.y-4,9,t.muted);
      },
      down: function (r, p) { this.move(r, p); return true; },
      move: function (r, p) { v = Math.max(0, Math.min(1, (p.x - r.x) / r.w)); }
    };
  }

  /* ---- segmented ---- */
  function Seg(options, multi) {
    var sel = multi ? options.map(function (_, i) { return i === 0; }) : 1;
    return {
      kind: "seg", get: function () { return sel; },
      snapshot:function(){return {selection:Array.isArray(sel)?sel.slice():sel};},
      restore:function(s){if(!s)return;if(multi && Array.isArray(s.selection))sel=options.map(function(_,i){return !!s.selection[i];});else if(!multi && Number.isInteger(s.selection))sel=Math.max(0,Math.min(options.length-1,s.selection));},
      get options() { return options.slice(); },
      set options(o) {
        if (!Array.isArray(o) || !o.length) return;
        options = o.slice(0, 16);
        if (multi) sel = options.map(function (_, i) { return !!sel[i]; });
        else sel = Math.max(0, Math.min(options.length - 1, sel | 0));
      },
      draw: function (g, r) {
        var t=theme(),bw=r.w/options.length;
        well(g,r);
        options.forEach(function(o,i){
          var on=multi?sel[i]:sel===i,b={x:r.x+i*bw+1,y:r.y+1,w:Math.max(0,bw-2),h:Math.max(0,r.h-2)};
          box(g,b,3,on?(t.dimensional?'#355f99':t.accentDark):(t.dimensional?'#303438':t.surface),on&&t.dimensional?'#1d355b':t.dimensional?'#1d2023':null,on?t.accent:'#151719');
          TM(g,o,b.x+b.w/2,b.y+b.h/2+4,10,on?t.accentText:t.muted,'center');
        });
      },
      down: function (r, p) {
        var i = Math.max(0, Math.min(options.length - 1, Math.floor((p.x - r.x) / (r.w / options.length))));
        if (multi) sel[i] = !sel[i]; else sel = i;
        return true;
      },
      move: function () { }
    };
  }

  /* ---- drum pad: velocity from strike height ---- */
  function Pad(label) {
    var hot = 0, vel = 0.8;
    return {
      kind: "pad", label: label,
      tick: function (dt) { hot = Math.max(0, hot - dt * 3); },
      draw: function (g, r) {
        var s = Math.min(r.w, r.h - 18), x = r.x + (r.w - s) / 2;
        var t=theme();
        box(g,{x:x,y:r.y,w:s,h:s},6,hot>0?t.accentDark:t.well,null,hot>0?t.accent:t.border);
        var pad=Math.min(s/3,8+(1-vel)*6);
        box(g,{x:x+pad,y:r.y+pad,w:s-pad*2,h:s-pad*2},4,hot>0?t.accent:(t.dimensional?'#484d52':t.surface),t.dimensional?'#292d30':null,t.border);
        T(g, label, r.x + r.w / 2, r.y + s + 14, 9, DIM, "center");
      },
      down: function (r, p) {
        var s = Math.min(r.w, r.h - 18);
        vel = 1 - Math.abs(p.y - (r.y + s / 2)) / (s / 2) * 0.5; hot = 1; return true;
      },
      move: function () { }
    };
  }

  /* ---- TR sequencer: click cells, rolling playhead ---- */
  function TR(rows, cols_) {
    var steps = cols_ || 16, grid = [], head = 0, acc = 0;
    for (var r = 0; r < rows; r++) { grid.push([]); for (var c = 0; c < steps; c++) grid[r].push(Math.random() > 0.78 ? 1 : 0); }
    var names = ["KCK", "SNR", "CLP", "HAT", "OPN", "TOM", "PRC", "FX"];
    return {
      kind: "tr", get head() { return head; },
      snapshot:function(){return {rows:rows,steps:steps,grid:grid.map(function(row){return row.slice();})};},
      restore:function(s){if(!s || !Number.isInteger(s.rows) || !Number.isInteger(s.steps) || s.rows<1 || s.rows>8 || s.steps<4 || s.steps>32 || !Array.isArray(s.grid) || s.grid.length!==s.rows || !s.grid.every(function(row){return Array.isArray(row)&&row.length===s.steps;}))return;this.setDims(s.rows,s.steps);grid=s.grid.map(function(row){return row.map(function(v){return v?1:0;});});},
      get rows() { return rows; }, get steps() { return steps; },
      setDims: function (nr, ns) {
        nr = Math.max(1, Math.min(8, Math.round(nr))); ns = Math.max(4, Math.min(32, Math.round(ns)));
        var ng = [], rr, cc;
        for (rr = 0; rr < nr; rr++) { ng.push([]); for (cc = 0; cc < ns; cc++) ng[rr].push(grid[rr] && grid[rr][cc] ? 1 : 0); }
        grid = ng; rows = nr; steps = ns;
        if (head >= ns) head = 0;
      },
      tick: function (dt) { acc += dt; if (acc > 0.16) { acc = 0; head = (head + 1) % steps; } },
      draw: function (g, r) {
        var lw = 44, cw = (r.w - lw) / steps, ch = Math.min(22, (r.h - 14) / rows);
        for (var ri = 0; ri < rows; ri++) {
          T(g, names[ri % names.length], r.x + lw - 4, r.y + ri * (ch + 2) + ch - 6, 9, DIM, "right");
          for (var c = 0; c < steps; c++) {
            var cell = { x: r.x + lw + c * cw + 1, y: r.y + ri * (ch + 2), w: cw - 2, h: ch };
            var t=theme();box(g,cell,2,grid[ri][c]?t.accentDark:t.well,t.dimensional?'#15191f':null,grid[ri][c]?t.accent:'#24272b');
            if (grid[ri][c] && cell.w>6 && cell.h>6) { g.fillStyle=t.accent; g.fillRect(cell.x+3,cell.y+3,cell.w-6,cell.h-6); }
            if (c === head) { g.strokeStyle = "rgba(74,138,244,0.7)"; g.strokeRect(cell.x, cell.y, cell.w, cell.h); }
          }
        }
      },
      down: function (r, p) {
        var lw = 44, cw = (r.w - lw) / steps, ch = Math.min(22, (r.h - 14) / rows);
        var ri = Math.floor((p.y - r.y) / (ch + 2)), ci = Math.floor((p.x - r.x - lw) / cw);
        if (ri >= 0 && ri < rows && ci >= 0 && ci < steps) grid[ri][ci] ^= 1;
        return true;
      },
      move: function () { }
    };
  }

  /* ---- ADSR: draggable envelope ---- */
  function ADSR() {
    var pts = [{ x: 0, y: 1 }, { x: 0.18, y: 0.15 }, { x: 0.38, y: 0.62 }, { x: 0.72, y: 0.62 }, { x: 1, y: 1 }];
    var drag = -1;
    return {
      kind: "adsr",
      snapshot:function(){return {points:pts.map(function(p){return {x:p.x,y:p.y};})};},
      restore:function(s){if(s && Array.isArray(s.points) && s.points.length===5 && s.points.every(function(p,i){return p && Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1&&(!i || p.x>=s.points[i-1].x);}))pts=s.points.map(function(p){return {x:p.x,y:p.y};});},
      draw: function (g, r) {
        g.fillStyle = "#0f0f10"; g.fillRect(r.x, r.y, r.w, r.h);
        g.strokeStyle = "#1e1f21";
        for (var i = 1; i < 8; i++) {
          g.beginPath(); g.moveTo(r.x + i * r.w / 8, r.y); g.lineTo(r.x + i * r.w / 8, r.y + r.h); g.stroke();
        }
        var P = pts.map(function (p) { return { x: r.x + p.x * r.w, y: r.y + p.y * r.h }; });
        g.beginPath(); g.moveTo(P[0].x, P[0].y);
        for (var j = 1; j < P.length; j++) g.lineTo(P[j].x, P[j].y);
        g.lineTo(P[4].x, r.y + r.h); g.lineTo(P[0].x, r.y + r.h); g.closePath();
        g.fillStyle = "rgba(74,138,244,0.14)"; g.fill();
        g.beginPath(); g.moveTo(P[0].x, P[0].y);
        for (var k = 1; k < P.length; k++) g.lineTo(P[k].x, P[k].y);
        g.strokeStyle = theme().accent; g.lineWidth = 2; g.stroke();
        ["A", "D", "S", "R"].forEach(function (L, i) { T(g, L, P[i + 1].x, P[i + 1].y - 8, 9, "#91baff", "center"); });
        P.forEach(function (p, i) {
          g.fillStyle = i === 0 ? "#151517" : "#1d355b";
          g.beginPath(); g.arc(p.x, p.y, 6, 0, 7); g.fill();
          g.strokeStyle = "#91baff"; g.stroke();
        });
      },
      down: function (r, p) { drag = this.pick(r, p); return true; },
      pick: function (r, p) {
        var best = -1, bd = 1e9;
        pts.forEach(function (q, i) {
          var d = Math.hypot(r.x + q.x * r.w - p.x, r.y + q.y * r.h - p.y);
          if (d < bd) { bd = d; best = i; }
        });
        return bd < 20 ? best : -1;
      },
      move: function (r, p) {
        if (drag <= 0) return;
        var nx = Math.max(0, Math.min(1, (p.x - r.x) / r.w));
        var ny = Math.max(0, Math.min(1, (p.y - r.y) / r.h));
        nx = Math.max(pts[drag - 1].x + 0.02, Math.min(drag < pts.length - 1 ? pts[drag + 1].x - 0.02 : 1, nx));
        pts[drag] = { x: nx, y: ny };
      }
    };
  }

  /* ---- EQ: draggable filter nodes ---- */
  function EQ() {
    var nodes = [{ x: 0.15, y: 0.6 }, { x: 0.4, y: 0.3 }, { x: 0.65, y: 0.7 }, { x: 0.85, y: 0.5 }];
    var drag = -1;
    return {
      kind: "eq",
      snapshot:function(){return {nodes:nodes.map(function(p){return {x:p.x,y:p.y};})};},
      restore:function(s){if(s && Array.isArray(s.nodes) && s.nodes.length===4 && s.nodes.every(function(p){return p && Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1;}))nodes=s.nodes.map(function(p){return {x:p.x,y:p.y};});},
      draw: function (g, r) {
        g.fillStyle = "#0f0f10"; g.fillRect(r.x, r.y, r.w, r.h);
        g.strokeStyle = "#2a2c2e";
        g.beginPath(); g.moveTo(r.x, r.y + r.h / 2); g.lineTo(r.x + r.w, r.y + r.h / 2); g.stroke();
        var s = nodes.slice().sort(function (a, b) { return a.x - b.x; });
        g.beginPath(); g.moveTo(r.x, r.y + r.h / 2);
        s.forEach(function (n, i) {
          var px = r.x + n.x * r.w, py = r.y + n.y * r.h;
          if (i === 0) { var cx = px * 0.5; g.quadraticCurveTo(cx, r.y + r.h / 2, px, py); }
          else {
            var q = s[i - 1], mx = r.x + (q.x + n.x) / 2 * r.w;
            g.bezierCurveTo(mx, r.y + q.y * r.h, mx, py, px, py);
          }
        });
        g.lineTo(r.x + r.w, r.y + r.h / 2);
        g.strokeStyle = theme().accent; g.lineWidth = 2; g.stroke();
        nodes.forEach(function (n) {
          g.fillStyle = "#152012";
          g.beginPath(); g.arc(r.x + n.x * r.w, r.y + n.y * r.h, 7, 0, 7); g.fill();
          g.strokeStyle = theme().accent; g.stroke();
        });
      },
      down: function (r, p) {
        var best = -1, bd = 1e9;
        nodes.forEach(function (n, i) {
          var d = Math.hypot(r.x + n.x * r.w - p.x, r.y + n.y * r.h - p.y);
          if (d < bd) { bd = d; best = i; }
        });
        drag = bd < 22 ? best : -1; return true;
      },
      move: function (r, p) {
        if (drag < 0) return;
        nodes[drag] = {
          x: Math.max(0.02, Math.min(0.98, (p.x - r.x) / r.w)),
          y: Math.max(0.05, Math.min(0.95, (p.y - r.y) / r.h))
        };
      }
    };
  }

  /* ---- wave scrubber ---- */
  function Wave() {
    var pos = 0.34, buf = [];
    for (var i = 0; i < 90; i++) buf.push(Math.sin(i * 0.55) * 0.7 * Math.sin(i * 0.11 + 1) + Math.sin(i * 1.7) * 0.15);
    return {
      kind: "wave",
      snapshot:function(){return {position:pos};},restore:function(s){if(s && Number.isFinite(s.position))pos=Math.max(0,Math.min(1,s.position));},
      draw: function (g, r) {
        g.fillStyle = "#0f0f10"; g.fillRect(r.x, r.y, r.w, r.h);
        g.strokeStyle = "#3a4a5a"; g.lineWidth = 1.2; g.beginPath();
        buf.forEach(function (v, i) {
          var x = r.x + i / (buf.length - 1) * r.w, y = r.y + r.h / 2 + v * r.h * 0.42;
          if (i) g.lineTo(x, y); else g.moveTo(x, y);
        });
        g.stroke();
        var px = r.x + pos * r.w;
        g.strokeStyle = theme().accent; g.beginPath(); g.moveTo(px, r.y); g.lineTo(px, r.y + r.h); g.stroke();
        T(g, (pos * 124.5).toFixed(2) + "s", r.x, r.y + r.h + 14, 10, DIM);
      },
      down: function (r, p) { this.move(r, p); return true; },
      move: function (r, p) { pos = Math.max(0, Math.min(1, (p.x - r.x) / r.w)); }
    };
  }

  /* ---- value scrub ---- */
  function Scrub(label, min, max, unit) {
    var v = (min + max) / 2, sy = 0, sv = v;
    return {
      kind: "scrub", label: label, get: function () { return v; },
      snapshot:function(){return {value:v};},restore:function(s){if(s && Number.isFinite(s.value))v=Math.max(min,Math.min(max,s.value));},
      get min() { return min; }, get max() { return max; },
      setRange: function (a, b) {
        a = +a; b = +b;
        if (!isFinite(a) || !isFinite(b) || b - a < 1) return;
        min = a; max = b; v = Math.max(a, Math.min(b, v));
      },
      draw: function (g, r) {
        well(g,r);
        T(g, label, r.x + 8, r.y + 15, 9, DIM);
        T(g, Math.round(v) + unit, r.x + 8, r.y + r.h - 8, 13, INK);
        T(g, "↕", r.x + r.w - 16, r.y + r.h / 2 + 4, 10, DIM);
      },
      down: function (r, p) { sy = p.y; sv = v; return true; },
      move: function (r, p) { v = Math.max(min, Math.min(max, sv + (sy - p.y) * (max - min) / 200)); }
    };
  }

  /* ---- jog wheel ---- */
  function Jog() {
    var a = 0, last = 0, cx = 0, cy = 0;
    return {
      kind: "jog",
      snapshot:function(){return {angle:a};},restore:function(s){if(s && Number.isFinite(s.angle))a=s.angle;},
      draw: function (g, r) {
        var c = { x: r.x + r.w / 2, y: r.y + r.h / 2 }, rad = Math.min(r.w, r.h) / 2 - 2;
        g.fillStyle = "#1a1b1d"; g.beginPath(); g.arc(c.x, c.y, rad, 0, 7); g.fill();
        g.strokeStyle = "#333"; g.stroke();
        for (var i = 0; i < 24; i++) {
          var t = i / 24 * Math.PI * 2 + a * 0.2;
          g.fillStyle = "#2a2c2e";
          g.fillRect(c.x + Math.cos(t) * (rad - 4) - 1, c.y + Math.sin(t) * (rad - 4) - 1, 2, 2);
        }
        var p = { x: c.x + Math.cos(a) * (rad - 10), y: c.y + Math.sin(a) * (rad - 10) };
        g.fillStyle = theme().accent; g.beginPath(); g.arc(p.x, p.y, 4, 0, 7); g.fill();
      },
      down: function (r, p) {
        cx = r.x + r.w / 2; cy = r.y + r.h / 2; last = Math.atan2(p.y - cy, p.x - cx); return true;
      },
      move: function (r, p) {
        var t = Math.atan2(p.y - cy, p.x - cx), d = t - last;
        if (d > Math.PI) d -= Math.PI * 2; if (d < -Math.PI) d += Math.PI * 2;
        a += d * 1.4; last = t;
      }
    };
  }

  /* ---- text block: headline or wrapped body ---- */
  function TextBlock(text, headline, font, size) {
    var str = text, ff = font || "Georgia, serif", fs = size || (headline ? 26 : 14);
    return {
      kind: "text", get text() { return str; }, set text(t) { str = t; },
      get font() { return ff; }, set font(f) { ff = f || "Georgia, serif"; },
      get fontSize() { return fs; }, set fontSize(s) { fs = Math.max(8, Math.min(72, s || 14)); },
      draw: function (g, r) {
        var px = fs;
        g.fillStyle = headline ? "#f0f1f2" : "#c9cbcd";
        g.font = (headline ? "700 " : "") + px + "px " + ff;
        g.textAlign = "left"; g.textBaseline = "alphabetic";
        var words = str.split(" "), line = "", y = r.y + px + 2, lh = px * 1.35;
        words.forEach(function (w, i) {
          var t = line ? line + " " + w : w;
          if (g.measureText(t).width > r.w && line) { g.fillText(line, r.x, y); y += lh; line = w; }
          else line = t;
        });
        if (line) g.fillText(line, r.x, y);
      },
      down: function () { return false; }, move: function () { }
    };
  }

  /* ---- image well: aspect-box placeholder ---- */
  function ImageWell(aspect, tag) {
    var ar = aspect || "16:9", tg = tag || "IMAGE";
    var ratios = { "16:9": 16 / 9, "4:3": 4 / 3, "1:1": 1 };
    return {
      kind: "image", get aspect() { return ar; }, set aspect(a) { if (ratios[a]) ar = a; },
      draw: function (g, r) {
        g.fillStyle = "#151517"; g.fillRect(r.x, r.y, r.w, r.h);
        g.strokeStyle = "#3a3c3f"; g.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
        g.strokeStyle = "rgba(255,255,255,0.10)";
        g.beginPath(); g.moveTo(r.x, r.y); g.lineTo(r.x + r.w, r.y + r.h);
        g.moveTo(r.x + r.w, r.y); g.lineTo(r.x, r.y + r.h); g.stroke();
        g.fillStyle = "#0c0c0e"; g.fillRect(r.x + 6, r.y + 6, 110, 18);
        T(g, tg + " " + ar, r.x + 10, r.y + 20, 10, "#eaffea");
      },
      down: function () { return false; }, move: function () { }
    };
  }

  return { T: T, TM: TM, panel: panel, contains: contains, Fader: Fader, Knob: Knob, VU: VU, SMR: SMR, Trim: Trim, Seg: Seg,
    Pad: Pad, TR: TR, ADSR: ADSR, EQ: EQ, Wave: Wave, Scrub: Scrub, Jog: Jog,
    TextBlock: TextBlock, ImageWell: ImageWell,
    INK: INK, DIM: DIM, ACC: ACC, GOOD: GOOD, WARN: WARN, BAD: BAD };
})();
