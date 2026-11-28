/* Canvas painting for the GUI builder. */
var NCTBuilderCanvasRenderer = (function () {
  var inactiveControls = new WeakMap();
  function draw(env) {
    var canvas = env.canvas, DPR = env.DPR, g = env.g, items = env.items;
    var selected = env.selected, mode = env.mode, showCfg = env.showCfg, dropPreview = env.dropPreview, K = env.K;
    var stageRect = env.stageRect, device = env.device, visibleChild = env.visibleChild, treeAncestors = env.treeAncestors;
    var layoutSummary = env.layoutSummary, drawConstruction = env.drawConstruction, drawLayoutSurface = env.drawLayoutSurface, byId = env.byId, bodyOf = env.bodyOf;
    var drawPerim = env.drawPerim, resizeHandles = env.resizeHandles;
    function clipAncestors(it) {
      g.save();
      if(!it.workspaceItem){g.beginPath();g.rect(st.x,st.y,st.w,st.h);g.clip();}
      var parents=[],parent=it.parent != null ? byId(it.parent) : null;
      while(parent) {parents.unshift(parent);parent=parent.parent != null ? byId(parent.parent) : null;}
      parents.forEach(function(parent){if(parent.layout){var b=bodyOf(parent);g.beginPath();g.rect(st.x+b.x,st.y+b.y,b.w,b.h);g.clip();if(mode==='play' && parent.layout.clippingMode==='scroll')g.translate(-(parent.layout.scrollX||0),-(parent.layout.scrollY||0));}});
    }
    var W = canvas.width / DPR, H = canvas.height / DPR;
    g.setTransform(DPR, 0, 0, DPR, 0, 0);
    var theme = NCTStudioThemes.get();
    g.fillStyle = theme.canvas; g.fillRect(0, 0, W, H);
    // Workspace grid: small dots every 24 units and brighter major dots at
    // 120 units. It sits behind canvases and scales with the workspace.
    for (var dx = 0; dx < W; dx += 24) for (var dy = 0; dy < H; dy += 24) {
      var major = dx % 120 === 0 && dy % 120 === 0;
      g.fillStyle = major ? "rgba(196,213,205,0.22)" : "rgba(196,213,205,0.09)";
      g.fillRect(dx, dy, major ? 2 : 1, major ? 2 : 1);
    }
    (env.inactiveCanvases || []).forEach(function(c) {
      var s=c.stage, x=s.x, y=s.y;
      g.save();g.fillStyle=theme.stage;g.fillRect(x,y,s.w,s.h);
      g.fillStyle='#293633';g.fillRect(x,y-44,s.w,24);g.strokeStyle='#56745d';g.strokeRect(x+.5,y-43.5,s.w-1,23);
      g.fillStyle='#d4e8d6';g.font='600 11px system-ui, sans-serif';g.textAlign='left';g.textBaseline='middle';g.fillText(c.name || 'Canvas',x+9,y-32);
      if(mode==='arrange' && env.rulerEnabled) {
        g.fillStyle='rgba(29,33,33,.94)';g.fillRect(x,y-20,s.w,20);g.fillRect(x-24,y,24,s.h);
        g.strokeStyle='rgba(154,190,164,.65)';g.fillStyle='#a7b8ad';g.font='9px ui-monospace, monospace';g.textBaseline='alphabetic';
        for(var ix=0;ix<=s.w;ix+=10){g.beginPath();g.moveTo(x+ix+.5,y);g.lineTo(x+ix+.5,y-(ix%100===0?9:ix%50===0?6:3));g.stroke();if(ix%100===0)g.fillText(String(ix),x+ix+2,y-10);}
        for(var iy=0;iy<=s.h;iy+=10){g.beginPath();g.moveTo(x,y+iy+.5);g.lineTo(x-(iy%100===0?9:iy%50===0?6:3),y+iy+.5);g.stroke();if(iy%100===0){g.save();g.translate(x-11,y+iy+2);g.rotate(-Math.PI/2);g.fillText(String(iy),0,0);g.restore();}}
      }
      g.strokeStyle='rgba(123,224,123,.4)';g.setLineDash([4,3]);g.strokeRect(x+.5,y+.5,s.w,s.h);g.setLineDash([]);
      var cached=inactiveControls.get(c);
      if(!cached || cached.items!==c.items) {cached={items:c.items,controls:[]};inactiveControls.set(c,cached);}
      (c.items || []).forEach(function(it,index) {
        g.save();if(!it.workspaceItem){g.beginPath();g.rect(x,y,s.w,s.h);g.clip();}
        var def=(env.canvasKinds || []).find(function(k){return k.kind===it.kind;});
        var rect={x:x+it.x,y:y+it.y,w:it.w,h:it.h};
        if(it.props || it.kind==='emptybox') {g.strokeStyle='rgba(123,224,123,.5)';g.setLineDash([6,4]);g.strokeRect(rect.x,rect.y,rect.w,rect.h);g.setLineDash([]);}
        else if(def && def.make) {
          var ctl=cached.controls[index];
          if(!ctl) {
            ctl=def.make();if(!ctl){g.restore();return;}
            if(it.text!==undefined)ctl.text=it.text;if(it.opts && ctl.options)ctl.options=it.opts.slice();
            var rec=c.document && c.document.components && c.document.components.find(function(record){return record.id===it.componentId;});
            if(rec && rec.rows!==undefined && ctl.setDims)ctl.setDims(rec.rows,rec.steps);
            if(rec && rec.min!==undefined && ctl.kind==='scrub' && ctl.setRange)ctl.setRange(rec.min,rec.max);
            if(rec && rec.galleryState && ctl.restore)ctl.restore(rec.galleryState);
            cached.controls[index]=ctl;
          }
          NCTControlPresentation.draw(g,ctl,rect,it.presentation,it.label || def.label);
        }
        g.restore();
      });
      g.restore();
    });
    var st = stageRect(), pick = device();
    if(!env.hasCanvas){document.getElementById('status').textContent='No canvas';return;}
    if (mode === 'arrange') {
      g.save();g.fillStyle='#293633';g.fillRect(st.x,st.y-44,st.w,24);
      g.strokeStyle=env.canvasSelected?'#b8ffd0':'#56745d';g.lineWidth=env.canvasSelected?2:1;g.strokeRect(st.x+.5,st.y-43.5,Math.max(0,st.w-1),23);
      g.beginPath();g.rect(st.x,st.y-44,st.w,24);g.clip();
      g.fillStyle='#d4e8d6';g.font='600 11px system-ui, sans-serif';g.textAlign='left';g.textBaseline='middle';
      g.fillText(env.canvasName || 'Canvas',st.x+9,st.y-32);g.restore();
    }
    // stage body
    g.fillStyle = theme.stage; g.fillRect(st.x, st.y, st.w, st.h);
    if (mode === 'arrange' && env.dotGridEnabled && !env.canvasScaffold) {
      g.save();g.beginPath();g.rect(st.x,st.y,st.w,st.h);g.clip();
      g.fillStyle='rgba(203,224,212,0.14)';
      for(var gx=0;gx<=st.w;gx+=16) for(var gy=0;gy<=st.h;gy+=16) g.fillRect(st.x+gx,st.y+gy,1,1);
      g.restore();
    }
    // Rulers sit outside the canvas, with zero at its top-left corner.
    if (mode === 'arrange' && env.rulerEnabled) {
      g.save();
      g.fillStyle='rgba(29,33,33,.94)';
      g.fillRect(st.x,st.y-20,st.w,20); g.fillRect(st.x-24,st.y,24,st.h);
      g.fillStyle='#a7b8ad'; g.strokeStyle='rgba(154,190,164,.65)';
      g.lineWidth=1; g.font='9px ui-monospace, monospace'; g.textAlign='left'; g.textBaseline='alphabetic';
      for(var rx=0;rx<=st.w;rx+=10) {
        var majorX=rx%100===0, mediumX=rx%50===0;
        g.beginPath();g.moveTo(st.x+rx+.5,st.y);g.lineTo(st.x+rx+.5,st.y-(majorX?9:mediumX?6:3));g.stroke();
        if(majorX)g.fillText(String(rx),st.x+rx+2,st.y-10);
      }
      for(var ry=0;ry<=st.h;ry+=10) {
        var majorY=ry%100===0, mediumY=ry%50===0;
        g.beginPath();g.moveTo(st.x,st.y+ry+.5);g.lineTo(st.x-(majorY?9:mediumY?6:3),st.y+ry+.5);g.stroke();
        if(majorY) { g.save();g.translate(st.x-11,st.y+ry+2);g.rotate(-Math.PI/2);g.fillText(String(ry),0,0);g.restore(); }
      }
      g.restore();
    }
    // layout widgets first (dashed scaffold frames), then controls on top
    items.filter(function (it) { return it.layout && visibleChild(it); }).sort(function (a,b) { return treeAncestors(a).length - treeAncestors(b).length; }).forEach(function (it) {
      clipAncestors(it);
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.fillStyle=m.config.fill; g.fillRect(r.x,r.y,r.w,r.h); } });
      drawLayoutSurface(g,it,st);
      g.setLineDash([6, 4]);
      g.strokeStyle = it === selected ? "#5cb85c" : "rgba(92,184,92,0.45)";
      g.lineWidth = it === selected ? 2 : 1.5;
      g.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
      g.setLineDash([]);
      if (it.layout.type === "window") {
        g.fillStyle = "#15171c"; g.fillRect(r.x, r.y, r.w, 24);
        K.T(g, it.label.toUpperCase() + "  ·  " + layoutSummary(it), r.x + 8, r.y + 16, 10, "#7be07b", "left", true);
      }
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
          g.fillStyle = on ? theme.accentDark : theme.surface;
          g.beginPath(); g.roundRect(tx, ty, tr.w, tr.h, 4); g.fill();
          if (on) { g.strokeStyle = theme.accent; g.strokeRect(tx + .5, ty + .5, tr.w - 1, tr.h - 1); }
          K.T(g, t, tx + tr.w / 2, ty + 15, 10, on ? theme.accentText : theme.muted, "center");
        });
      }
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.strokeStyle=m.config.stroke; g.lineWidth=2; g.strokeRect(r.x,r.y,r.w,r.h); } if(m.enabled && m.type==='dropArea' && m.config.enabled!==false) { g.strokeStyle='#78d7ff'; g.setLineDash([4,3]); g.strokeRect(r.x+3,r.y+3,r.w-6,r.h-6); g.setLineDash([]); } });
      if (!it.members.length) K.T(g, "drop controls or layouts here", r.x + 8, r.y + NCTLayout.contentTop(it) + 22, 11, "#5a5c5e");
      if (it === selected && mode === "arrange") {
        g.fillStyle = "#5cb85c";
        g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
      }
      g.restore();
    });
    items.forEach(function (it) {
      if (it.layout || !visibleChild(it)) return;
      clipAncestors(it);
      if (it.kind === 'emptybox') {
        g.strokeStyle='#8ab4ff';g.setLineDash([4,4]);g.strokeRect(st.x+it.x,st.y+it.y,it.w,it.h);g.setLineDash([]);
        K.T(g,'EMPTY BOX',st.x+it.x+8,st.y+it.y+18,10,'#8ab4ff');
        if(it===selected){g.strokeStyle='#b8ffd0';g.lineWidth=1.5;g.strokeRect(st.x+it.x-2,st.y+it.y-2,it.w+4,it.h+4);}
        g.restore();return;
      }
      if (!it.ctl) {g.restore();return;}
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.fillStyle=m.config.fill; g.fillRect(r.x,r.y,r.w,r.h); } });
      var PL = it.parent != null ? byId(it.parent) : null;
      if (PL && PL.layout && PL.layout.fixed && PL.layout.clippingMode !== 'scroll') {
        var bb = bodyOf(PL);
        g.save(); g.beginPath(); g.rect(st.x + bb.x, st.y + bb.y, bb.w, bb.h); g.clip();
        NCTControlPresentation.draw(g,it.ctl,r,it.presentation,it.label);
        g.restore();
      } else NCTControlPresentation.draw(g,it.ctl,r,it.presentation,it.label);
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.strokeStyle=m.config.stroke; g.lineWidth=2; g.strokeRect(r.x,r.y,r.w,r.h); } if(m.enabled && m.type==='dropArea' && m.config.enabled!==false) { g.strokeStyle='#78d7ff'; g.setLineDash([4,3]); g.strokeRect(r.x+3,r.y+3,r.w-6,r.h-6); g.setLineDash([]); } });
      if (it === selected || (env.selection && env.selection.has(it.id))) {
        g.strokeStyle = "#5cb85c"; g.lineWidth = 1.5;
        g.strokeRect(r.x - 3, r.y - 3, r.w + 6, r.h + 6);
        if (mode === "arrange") {
          g.fillStyle = "#5cb85c";
          g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
        }
      }
      g.restore();
    });
    // Construction is an editor overlay: keep it visible above opaque controls
    // and draw the actual canvas scaffold using the same geometry as layout.
    if (mode === "arrange") {
      var cb = env.canvasBounds || {x:0,y:0,w:st.w,h:st.h};
      g.save(); g.strokeStyle="rgba(123,224,123,0.65)"; g.lineWidth=1; g.setLineDash([4,3]);
      g.strokeRect(st.x+cb.x+.5,st.y+cb.y+.5,cb.w,cb.h);
      g.setLineDash([]); g.beginPath();
      [cb.x, cb.x+cb.w].forEach(function(x) { g.moveTo(st.x+x+.5,st.y+cb.y-5);g.lineTo(st.x+x+.5,st.y+cb.y+5); });
      [cb.y, cb.y+cb.h].forEach(function(y) { g.moveTo(st.x+cb.x-5,st.y+y+.5);g.lineTo(st.x+cb.x+5,st.y+y+.5); });
      g.stroke(); g.restore();
      if (env.canvasScaffold) {
        var root = { id: "__canvas__", x: -8, y: -8, w: st.w + 16, h: st.h + 16,
          _contentBounds: cb,
          layout: JSON.parse(JSON.stringify(env.canvasScaffold)),
          members: items.filter(function(it) { return it.parent == null; }).map(function(it) { return it.id; }) };
        drawConstruction(g, root, st);
      }
      items.filter(function(it) { return it.layout && visibleChild(it); })
        .sort(function(a,b) { return treeAncestors(a).length - treeAncestors(b).length; })
        .forEach(function(it) { clipAncestors(it);drawConstruction(g, it, st);g.restore(); });
      g.save(); g.strokeStyle = "rgba(123,224,123,0.42)"; g.lineWidth = 1; g.setLineDash([4, 3]);
      items.filter(visibleChild).forEach(function(it) {
        clipAncestors(it);
        g.strokeRect(st.x + it.x + .5, st.y + it.y + .5, Math.max(0, it.w - 1), Math.max(0, it.h - 1));
        g.restore();
      });
      g.restore();
      if (env.edgeConstructionEnabled && !env.canvasScaffold) {
        g.save(); g.beginPath(); g.rect(st.x,st.y,st.w,st.h); g.clip();
        g.strokeStyle='rgba(123,224,123,0.18)'; g.lineWidth=1; g.setLineDash([2,5]); g.beginPath();
        items.filter(visibleChild).forEach(function(it) {
          [it.x,it.x+it.w].forEach(function(x) { g.moveTo(st.x+x+.5,st.y);g.lineTo(st.x+x+.5,st.y+st.h); });
          [it.y,it.y+it.h].forEach(function(y) { g.moveTo(st.x,st.y+y+.5);g.lineTo(st.x+st.w,st.y+y+.5); });
        });
        g.stroke();g.restore();
      }
    }
    // Scaffold names are translucent editor overlays, painted after contents.
    if(mode==='arrange' && env.selection)items.filter(function(it){return it.layout && env.selection.has(it.id);}).forEach(function(it){clipAncestors(it);g.strokeStyle='#b8ffd0';g.lineWidth=2;g.strokeRect(st.x+it.x-2,st.y+it.y-2,it.w+4,it.h+4);g.restore();});
    if (showCfg && mode === "arrange") items.filter(function(it) {
      return it.layout && it.layout.type !== "window" && visibleChild(it);
    }).sort(function(a,b){return treeAncestors(a).length-treeAncestors(b).length;}).forEach(function(it) {
      var x=st.x+it.x, y=st.y+it.y;
      clipAncestors(it);
      g.save();g.beginPath();g.rect(x,y,it.w,Math.min(22,it.h));g.clip();
      g.fillStyle=it===selected ? "rgba(21,48,24,0.62)" : "rgba(16,22,19,0.48)";
      g.fillRect(x,y,it.w,20);
      K.T(g,it.label.toUpperCase()+"  ·  "+layoutSummary(it),x+8,y+14,10,"#b3edb6","left",true);
      g.restore();
      g.restore();
    });
    if (showCfg && mode === "arrange" && selected) drawPerim(g, selected);
    if (mode === 'arrange') {
      function hiddenCount(children,b) {return children.filter(function(it){return visibleChild(it) && (it.x<b.x || it.y<b.y || it.x+it.w>b.x+b.w || it.y+it.h>b.y+b.h);}).length;}
      function hiddenLabel(x,y,n) {if(!n)return;var label=n+' clipped '+(n===1?'object':'objects');g.save();g.font='10px system-ui, sans-serif';g.textBaseline='top';var width=g.measureText(label).width+12;g.fillStyle='rgba(35,30,20,.92)';g.fillRect(x,y,width,17);g.fillStyle='#f0c77e';g.fillText(label,x+6,y+3);g.restore();}
      var roots=items.filter(function(it){return it.parent==null && !it.workspaceItem;});
      hiddenLabel(st.x,st.y+st.h+5,hiddenCount(roots,{x:0,y:0,w:st.w,h:st.h}));
      items.filter(function(it){return it.layout && visibleChild(it) && it.layout.clippingMode!=='scroll';}).forEach(function(it){
        var children=items.filter(function(child){return child.parent===it.id;}),count=hiddenCount(children,bodyOf(it));
        if(count){clipAncestors(it);hiddenLabel(st.x+it.x,st.y+it.y+it.h+3,count);g.restore();}
      });
    }
    if (mode === 'arrange' && env.alignmentGuides && env.alignmentGuides.length) {
      g.save(); g.strokeStyle='#ffcf66'; g.lineWidth=1; g.setLineDash([4,3]);
      env.alignmentGuides.forEach(function(guide) { g.beginPath();
        if (guide.axis==='x') { g.moveTo(st.x+guide.position+.5,st.y+(env.edgeConstructionEnabled ? 0 : guide.from-8)); g.lineTo(st.x+guide.position+.5,st.y+(env.edgeConstructionEnabled ? st.h : guide.to+8)); }
        else { g.moveTo(st.x+(env.edgeConstructionEnabled ? 0 : guide.from-8),st.y+guide.position+.5); g.lineTo(st.x+(env.edgeConstructionEnabled ? st.w : guide.to+8),st.y+guide.position+.5); }
        g.stroke();
      }); g.restore();
    }
    if (dropPreview) {
      var db = dropPreview.empty ? dropPreview.slot : bodyOf(dropPreview.target);
      g.fillStyle = "rgba(95, 214, 135, 0.13)"; g.fillRect(st.x+db.x, st.y+db.y, db.w, db.h);
      g.strokeStyle = "#8cffae"; g.lineWidth = 2; g.setLineDash([7,4]);
      g.strokeRect(st.x+db.x, st.y+db.y, db.w, db.h); g.setLineDash([]);
      if (dropPreview.slot) {
        var ds = dropPreview.slot;
        g.fillStyle = "rgba(117, 232, 158, 0.22)"; g.fillRect(st.x+ds.x, st.y+ds.y, ds.w, ds.h);
        g.strokeStyle = "#b8ffd0"; g.strokeRect(st.x+ds.x, st.y+ds.y, ds.w, ds.h);
      }
      K.T(g, dropPreview.empty ? "RELEASE TO ATTACH" : dropPreview.slot ? "RELEASE TO ADD" : "ADD TO LAYOUT · OUTSIDE VISIBLE SLOTS", st.x+db.x+8, st.y+db.y+16, 10, "#c6ffdb", "left", true);
    }
    if (mode === "arrange" && selected && visibleChild(selected)) {
      resizeHandles(selected).forEach(function (h) {
        g.fillStyle = "#b8ffd0"; g.fillRect(h[1]-5,h[2]-5,10,10);
        g.strokeStyle = "#1b6334"; g.lineWidth = 1; g.strokeRect(h[1]-5.5,h[2]-5.5,11,11);
      });
    }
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

  return { draw: draw };
}());
