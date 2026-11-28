/* NCTG GUI Builder — palette + resizable stage + arrange/play.
 * Stage chrome (columns, content area, profile) comes from the NCT engine. */
(function () {
  var K = Studio;
  var canvas = document.getElementById("stage"), wrap = document.getElementById("wrap");
  var g = canvas.getContext("2d"), DPR = window.devicePixelRatio || 1;
  var STORE = "nctg-builder-v2", SNAP = 8;
  var presetId = "starter";
  function storeKey() { return STORE + ":" + presetId; }

  var KINDS = [
    {kind:"emptybox",label:"Empty Layout Box",dw:160,dh:100,make:null,group:"LAYOUT BOXES"},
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
  { kind: "flowbox", label: "Flow Box", dw: 420, dh: 190, layout: { type: "flow", gutter: 8, gap: 10, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "masonrybox", label: "Masonry Box", dw: 420, dh: 260, layout: { type: "masonry", columns: 3, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "staggerbox", label: "Stagger Box", dw: 460, dh: 220, layout: { type: "stagger", columns: 4, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "columnsbox", label: "Columns Box", dw: 460, dh: 240, layout: { type: "columns", columns: 3, gutter: 12, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "matrixbox", label: "Matrix Box", dw: 420, dh: 260, layout: { type: "matrix", columns: 3, rows: 3, gutter: 8, gap: 8, mode: "scale", cell: 72 }, make: null, group: "LAYOUT" },
  { kind: "stackbox", label: "Stack Box", dw: 300, dh: 260, layout: { type: "stack", gutter: 0, gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "windowbox", label: "Window", dw: 360, dh: 260, layout: { type: "window", gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "tabsbox", label: "Tabs", dw: 460, dh: 240, layout: { type: "tabs", tabs: ["EDIT", "MIX", "MOD", "FX"], tab: 0, gutter: 8, gap: 8, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "headline", label: "Headline", dw: 420, dh: 64, make: function () { return K.TextBlock("Guideline Gazette", true); }, group: "PRINT" },
  { kind: "bodytext", label: "Body Text", dw: 300, dh: 150, make: function () { return K.TextBlock("Every element on this page is attached to a named guideline. Layout is measurement plus lines — nothing else.", false); }, group: "PRINT" },
  { kind: "imagewell", label: "Image Well", dw: 320, dh: 180, make: function () { return K.ImageWell("16:9", "IMAGE"); }, group: "PRINT" },
  ];
  Object.keys(NCTTemplateDefinitions).forEach(function(id) {
    var t=NCTTemplateDefinitions[id];
    KINDS.push({kind:id,label:t.label,dw:360,dh:220,layout:{type:t.root==='columnsbox'?'columns':'stack'},template:id,group:t.category==='layout'?'LAYOUT TEMPLATES':t.category==='component'?'COMPONENT TEMPLATES':'FEATURE PACKS'});
  });
  function kindOf(k) { return KINDS.filter(function (d) { return d.kind === k; })[0]; }

  var stage = { x: 40, y: 30, w: 900, h: 640 };
  var items = [], selected = null, mode = "arrange", snap = true, uid = 0;
  var drag = null, cascade = 0, showCfg = true, dropPreview = null;
  var projectCanvases = [], activeCanvasId = null, canvasCounter = 0, loadingCanvas = false, dataStore = NCTDataStore.create();
  // Each canvas owns a live NCTBoxDocument: boxes carry geometry + nesting,
  // component records carry control state. Items are the runtime view bound
  // onto those boxes (geometry writes hit the document through shared rects).
  var canvasDocs = {}; // canvasId -> live NCTBoxDocument
  function liveDoc(id) {
    if (!canvasDocs[id]) canvasDocs[id] = NCTBoxDocument.create();
    return canvasDocs[id];
  }
  function currentDoc() { return liveDoc(activeCanvasId); }
  function docBoxOf(it) {
    if (!it || !it.boxId) return null;
    var d = canvasDocs[activeCanvasId];
    return d ? d.hierarchy.boxes[it.boxId] || null : null;
  }
  // selection always resolves onto a live document box (null clears)
  function selectItem(it) {
    selected = (it && docBoxOf(it)) ? it : null;
    return selected;
  }
  // bind an item's x/y/w/h onto a live document box: the proxy shares the
  // hierarchy record's rect object, so every geometry write (move, resize,
  // carry-members, scaffold placement) updates the document box directly.
  function bindItemToDoc(it, boxId) {
    var hb = currentDoc().hierarchy.boxes[boxId];
    if (!hb) throw new Error("Unknown LayoutBox");
    var proxy = NCTLayoutBox.create(boxId, hb.rect, it.id);
    proxy.rect = hb.rect;
    NCTLayoutBox.bind(it, proxy);
    it.box = proxy;
    it.boxId = boxId;
    Object.defineProperty(it,'columnSlot',{configurable:true,enumerable:true,get:function(){return hb.columnSlot;},set:function(value){if(value == null) delete hb.columnSlot; else hb.columnSlot=value;}});
    return it;
  }
  // component records live in the document, separate from boxes. The runtime
  // ctl is rebuilt from the record; record fields mirror what save persists.
  function recordFor(it, create) {
    if (!it || !it.componentId) return null;
    var comps = currentDoc().components;
    if (!comps[it.componentId] && create) comps[it.componentId] = { id: it.componentId };
    return comps[it.componentId] || null;
  }
  function syncRecordFromItem(it) {
    var rec = recordFor(it, true);
    if (!rec) return null;
    rec.kind = it.kind; rec.label = it.label;
    delete rec.text; delete rec.aspect; delete rec.font; delete rec.fontSize;
    delete rec.opts; delete rec.rows; delete rec.steps; delete rec.min; delete rec.max;
    if (it.ctl && it.ctl.kind === "text") {
      rec.text = it.ctl.text; rec.font = it.ctl.font; rec.fontSize = it.ctl.fontSize;
    }
    if (it.ctl && it.ctl.kind === "image") rec.aspect = it.ctl.aspect;
    if (it.ctl && it.ctl.kind === "seg") rec.opts = it.ctl.options.slice();
    if (it.ctl && it.ctl.kind === "tr") { rec.rows = it.ctl.rows; rec.steps = it.ctl.steps; }
    if (it.ctl && it.ctl.kind === "scrub") { rec.min = it.ctl.min; rec.max = it.ctl.max; }
    return rec;
  }
  function applyRecordToItem(it, rec) {
    it.kind = rec.kind; it.label = rec.label || (kindOf(rec.kind) || {}).label || rec.kind;
    it.componentId = rec.id;
    var def = kindOf(rec.kind);
    it.ctl = def && def.make ? def.make() : null;
    if (rec.text !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.text = rec.text;
    if (rec.font !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.font = rec.font;
    if (rec.fontSize !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.fontSize = rec.fontSize;
    if (rec.aspect !== undefined && it.ctl && it.ctl.kind === "image") it.ctl.aspect = rec.aspect;
    if (rec.opts !== undefined && it.ctl && it.ctl.kind === "seg") it.ctl.options = rec.opts.slice();
    if (rec.rows !== undefined && it.ctl && it.ctl.kind === "tr") it.ctl.setDims(rec.rows, rec.steps);
    if (rec.min !== undefined && it.ctl && it.ctl.kind === "scrub") it.ctl.setRange(rec.min, rec.max);
    return it;
  }
  function newCanvas(type) {
    return new CanvasContainer({id:"canvas-" + (++canvasCounter), name:type === "webpage" ? "Web Page" : "Window", type:type,
      exportTarget:null, baseLayoutScaffold:null, stage:{w:900,h:640}, items:[]});
  }
  function currentCanvas() { return projectCanvases.find(function(c) { return c.id === activeCanvasId; }); }
  function normalizeProject(doc) {
    if (doc && Array.isArray(doc.canvases) && doc.canvases.length) {
      projectCanvases = doc.canvases.map(function(c){return new CanvasContainer(c);});
      canvasCounter = projectCanvases.reduce(function(max,c) { var m = /^canvas-(\d+)$/.exec(c.id || ""); return Math.max(max,m ? +m[1] : 0); },0);
      activeCanvasId = projectCanvases.some(function(c){return c.id===doc.activeCanvasId;}) ? doc.activeCanvasId : projectCanvases[0].id;
    } else {
      var c = newCanvas("window");
      c.stage = doc && doc.stage || c.stage;
      c.items = Array.isArray(doc) ? doc : (doc && doc.items || []);
      projectCanvases = [c]; activeCanvasId = c.id;
    }
  }
  function applyBaseScaffold() {
    var current = currentCanvas();
    if (!current || !current.baseLayoutScaffold || loadingCanvas) return;
    var p = JSON.parse(JSON.stringify(current.baseLayoutScaffold));
    p.fixed = true;
    var root = {id:"__canvas__", x:-8, y:-30, w:stage.w+16, h:stage.h+38, layout:p,
      members:items.filter(function(it){return !it.parent;}).map(function(it){return it.id;})};
    NCTLayout.relayoutTree(root, {items:items});
    resolveAttachments();
  }
  function renderCanvasControls() {
    var host=document.getElementById("canvas-controls"), c=currentCanvas();
    if (!host || !c) return;
    host.replaceChildren();
    var title=document.createElement("h2"); title.textContent="CANVAS CONTAINERS"; host.appendChild(title);
    var select=document.createElement("select"); select.setAttribute("aria-label","Current canvas");
    projectCanvases.forEach(function(entry){ var o=document.createElement("option");o.value=entry.id;o.textContent=entry.name+" · "+(entry.type==="webpage"?"Web Page":"Window");o.selected=entry.id===activeCanvasId;select.appendChild(o); });
    select.addEventListener("change",function(){switchCanvas(select.value);}); host.appendChild(select);
    [["window","+ Window"],["webpage","+ Web Page"]].forEach(function(pair){ var b=document.createElement("button");b.textContent=pair[1];b.addEventListener("click",function(){save();var entry=newCanvas(pair[0]);projectCanvases.push(entry);switchCanvas(entry.id);});host.appendChild(b); });
    var name=document.createElement("input"); name.value=c.name;name.setAttribute("aria-label","Canvas name");name.addEventListener("change",function(){c.name=name.value.trim()||"Canvas";save();renderCanvasControls();refreshInspector();});host.appendChild(name);
    var base=document.createElement("select");base.setAttribute("aria-label","Canvas base layout scaffold");
    [["none","Free placement"],["flow","Flow scaffold"],["stack","Stack scaffold"],["columns","Columns scaffold"]].forEach(function(pair){var o=document.createElement("option");o.value=pair[0];o.textContent=pair[1];o.selected=(c.baseLayoutScaffold ? c.baseLayoutScaffold.config.type : "none")===pair[0];base.appendChild(o);});
    base.addEventListener("change",function(){c.baseLayoutScaffold=base.value==="none"?null:new CanvasContainerLayoutScaffold({type:base.value,columns:3,gutter:12,gap:10,align:"left"});applyBaseScaffold();save();refreshInspector();});host.appendChild(base);
    var target=document.createElement("input");target.placeholder="Export target (optional)";target.setAttribute("aria-label","Canvas export target");target.value=c.exportTarget || "";target.addEventListener("change",function(){c.exportTarget=target.value.trim()||null;save();});host.appendChild(target);
  }
  function switchCanvas(id) {
    save(); activeCanvasId=id; var c=currentCanvas(); if(!c) return;
    items=[]; selected=null; uid=0; stage.w=c.stage.w; stage.h=c.stage.h;
    restoreCanvas(c); fit(); renderCanvasControls(); refreshInspector();
  }

  function sn(v) { return snap ? Math.round(v / SNAP) * SNAP : Math.round(v); }
  function load() {
    try {
      var doc = JSON.parse(localStorage.getItem(storeKey()) || "null");
      if (!doc) return false;
      normalizeProject(doc);
      return restoreCanvas(currentCanvas());
    } catch (e) { return false; }
  }
  function restoreCanvas(canvasDoc) {
    try {
      loadingCanvas = true;
      dataStore = NCTDataStore.create(canvasDoc.dataFields);
      if (canvasDoc.stage) { stage.w = canvasDoc.stage.w; stage.h = canvasDoc.stage.h; }
      // Authoritative format: the canvas document snapshot (boxes own
      // geometry + nesting + layout config, component records own control
      // state). Legacy saves carry items + hierarchy boxes; upgrade them.
      var doc;
      if (canvasDoc.document && Array.isArray(canvasDoc.document.boxes)) {
        doc = NCTBoxDocument.create(canvasDoc.document);
        canvasDocs[canvasDoc.id] = doc;
      } else {
        doc = NCTBoxDocument.create();
        canvasDocs[canvasDoc.id] = doc;
      }
      var arr = (canvasDoc.items || []).map(function(d){return Object.assign({},d);});
      if (canvasDoc.document && Array.isArray(canvasDoc.document.boxes)) {
        var snapBoxes = canvasDoc.document.boxes, indexByBox = Object.create(null);
        snapBoxes.forEach(function (b, i) { indexByBox[b.id] = i; });
        var legacyByBox = Object.create(null);
        (canvasDoc.items || []).forEach(function (e) { if (e && e.boxId) legacyByBox[e.boxId] = e; });
        arr = snapBoxes.map(function (b) {
          var hb = doc.hierarchy.boxes[b.id];
          var d = { boxId: b.id, x: hb.rect.x, y: hb.rect.y, w: hb.rect.w, h: hb.rect.h,
            parentIdx: hb.parentId != null && indexByBox[hb.parentId] !== undefined ? indexByBox[hb.parentId] : -1,
            memberOrder: -1, tabPage: 0 };
          if (hb.parentId != null && doc.hierarchy.boxes[hb.parentId])
            d.memberOrder = doc.hierarchy.boxes[hb.parentId].children.indexOf(hb.id);
          if (hb.layout) d.layoutCfg = hb.layout;
          var rec = hb.componentId ? doc.components[hb.componentId] : null;
          if (rec) {
            d.kind = rec.kind; d.label = rec.label; d.componentId = rec.id;
            d.text = rec.text; d.aspect = rec.aspect; d.font = rec.font; d.fontSize = rec.fontSize;
            d.opts = rec.opts; d.rows = rec.rows; d.steps = rec.steps; d.min = rec.min; d.max = rec.max;
          } else {
            d.kind = "emptybox"; d.label = "Empty Layout Box"; d.componentId = null;
          }
          var legacy = legacyByBox[b.id] || {};
          // layout config is authoritative on the box; fall back to legacy
          // props only for snapshots written before boxes carried layout.
          if (!hb.layout && legacy.props) d.props = legacy.props;
          if (legacy.template) d.template = legacy.template;
          if (Array.isArray(legacy.modules)) d.modules = legacy.modules;
          if (Array.isArray(legacy.attachments)) d.attachments = legacy.attachments;
          if (legacy.tabPage) d.tabPage = legacy.tabPage;
          if (kindOf(d.kind) && kindOf(d.kind).template && hb.children.length)
            d.childBoxes = hb.children.map(function (cid) {
              var cb = doc.hierarchy.boxes[cid];
              return cb ? { boxId: cb.id, componentId: cb.componentId } : null;
            }).filter(Boolean);
          return d;
        });
      } else if (canvasDoc.boxes && canvasDoc.boxes.length) {
        var hierarchy=NCTBoxHierarchy.create(canvasDoc.boxes), indexByBox2=Object.create(null);
        arr.forEach(function(d,i){indexByBox2[d.boxId]=i; var box=hierarchy.boxes[d.boxId]; if(box) { d.x=box.rect.x; d.y=box.rect.y; d.w=box.rect.w; d.h=box.rect.h; }});
        arr.forEach(function(d){var box=hierarchy.boxes[d.boxId];if(box){d.parentIdx=box.parentId != null && indexByBox2[box.parentId] !== undefined ? indexByBox2[box.parentId] : -1; if(box.parentId && hierarchy.boxes[box.parentId]) d.memberOrder=hierarchy.boxes[box.parentId].children.indexOf(box.id);}});
      }
      if (!Array.isArray(arr)) { loadingCanvas = false; return false; }
      // Create every object before linking parents: nested layouts may appear
      // before or after their parent in the saved document.
      var fresh = arr.map(function (d) {
        if (!kindOf(d.kind)) return null;
        var it = place(d.kind, d.x, d.y, d.w, d.h, true,
          {text:d.text, aspect:d.aspect, font:d.font, fontSize:d.fontSize, opts:d.opts, rows:d.rows, steps:d.steps, min:d.min, max:d.max, boxId:d.boxId, componentId:d.componentId, label:d.label, childBoxes:d.childBoxes});
        if (d.layoutCfg && it.layout) it.layout = JSON.parse(JSON.stringify(d.layoutCfg));
        else if (d.props && it.layout) it.layout = d.props;
        if (d.template) { it.template = d.template; if (it.template.version == null) it.template.version = 1; }
        if (Array.isArray(d.modules)) it.modules = d.modules.map(function(m){return NCTModules.migrate(m);});
        it.tabPage = d.tabPage || 0;
        return it;
      });
      arr.map(function (d, i) { return {d:d, i:i}; }).filter(function (k) {
        return fresh[k.i] && Number.isInteger(k.d.parentIdx) && k.d.parentIdx >= 0 && fresh[k.d.parentIdx] && fresh[k.d.parentIdx].layout;
      }).sort(function (a, b) {
        if (a.d.parentIdx !== b.d.parentIdx) return a.d.parentIdx - b.d.parentIdx;
        if (a.d.memberOrder != null && b.d.memberOrder != null) return a.d.memberOrder - b.d.memberOrder;
        return (a.d.y || 0) - (b.d.y || 0) || (a.d.x || 0) - (b.d.x || 0);
      }).forEach(function (k) {
        var child = fresh[k.i], parent = fresh[k.d.parentIdx], cursor = parent;
        while (cursor && cursor !== child) cursor = cursor.parent ? byId(cursor.parent) : null;
        if (cursor === child) return;
        child.parent = parent.id; parent.members.push(child.id);
        // legacy upgrade: boxes added parentless when the parent item did
        // not exist yet rejoin the live document hierarchy here.
        try { doc.hierarchy.reparent(child.boxId, parent.boxId); } catch { /* already nested */ }
      });
      arr.forEach(function(d,i){ if (!fresh[i] || !fresh[i].modules) return; fresh[i].modules.forEach(function(m){ if (m.type === "activate") { var t=fresh[m.config.targetIdx]; m.config.target=t ? t.id : null; delete m.config.targetIdx; } else if (m.type === "textBinding") { var source=fresh[m.config.sourceIdx]; m.config.source=source ? source.id : null; delete m.config.sourceIdx; } }); });
      arr.forEach(function (d, i) {
        if (!fresh[i] || !Array.isArray(d.attachments)) return;
        d.attachments.forEach(function (a) {
          var target = fresh[a.targetIdx];
          if (target) NCTAttachments.attach(items, fresh[i], {edge:a.edge,target:target.id,target_edge:a.target_edge,offset:a.offset});
        });
      });
      treeRoots().forEach(function (it) { if (it.layout) relayout(it); });
      resolveAttachments();
      loadingCanvas = false;
      return true;
    } catch (e) { loadingCanvas = false; return false; }
  }
  function place(kind, x, y, w, h, quiet, extra) {
    var def = kindOf(kind);
    extra = extra || {};
    if (def && def.template) {
      var definition=NCTTemplateDefinitions[def.template];
      var instance=place(definition.root,x,y,w,h,true,extra);
      instance.template={definition:def.template,version:definition.version,category:definition.category,feature:definition.feature ? Object.assign({},definition.feature) : null};
      if (definition.layout) Object.assign(instance.layout,definition.layout);
      // document restore reuses the snapshot's child boxes (with their
      // component records); fresh placement mints new ones.
      var childRefs = Array.isArray(extra.childBoxes) ? extra.childBoxes : [];
      definition.children.forEach(function(child, ci){
        var ref = childRefs[ci] || {};
        place(child.kind,x,y+30,w-16,child.height,true,{parent:instance.id,text:child.text,boxId:ref.boxId,componentId:ref.componentId});
      });
      relayout(instance); selectItem(instance); if (!quiet) { applyBaseScaffold(); save(); } refreshInspector(); return instance;
    }
    var doc = currentDoc();
    var it = { id: ++uid, kind: kind, label: extra.label || def.label, x: sn(x), y: sn(y),
      w: Math.max(60, w || def.dw), h: Math.max(40, h || def.dh),
      ctl: null,
      layout: def.layout ? JSON.parse(JSON.stringify(def.layout)) : null,
      members: def.layout ? [] : null,
      parent: extra.parent || null };
    var boxId = extra.boxId || ('box-' + (globalThis.crypto && globalThis.crypto.randomUUID ? globalThis.crypto.randomUUID() : Date.now().toString(36)+'-'+Math.random().toString(36).slice(2)));
    // creation operates on the live document: register the box (reused when
    // restoring a snapshot), carrying this box's layout config with it.
    var parentBoxId = null;
    if (extra.parent) { var pIt0 = byId(extra.parent); if (pIt0 && pIt0.boxId && doc.hierarchy.boxes[pIt0.boxId]) parentBoxId = pIt0.boxId; }
    if (!doc.hierarchy.boxes[boxId]) {
      doc.hierarchy.addBox(boxId, { x: it.x, y: it.y, w: it.w, h: it.h }, parentBoxId);
      if (it.layout) doc.hierarchy.boxes[boxId].layout = JSON.parse(JSON.stringify(it.layout));
    } else if (doc.hierarchy.boxes[boxId].layout && it.layout) {
      it.layout = JSON.parse(JSON.stringify(doc.hierarchy.boxes[boxId].layout));
    } else if (it.layout && !doc.hierarchy.boxes[boxId].layout) {
      doc.hierarchy.boxes[boxId].layout = JSON.parse(JSON.stringify(it.layout));
    }
    bindItemToDoc(it, boxId);
    it.componentId = kind === 'emptybox' ? null : (extra.componentId || ('component-' + boxId));
    if (it.componentId) {
      if (!doc.components[it.componentId]) doc.components[it.componentId] = { id: it.componentId };
      try { doc.attach(boxId, it.componentId); } catch { /* already attached on restore */ }
    }
    it.ctl = def.make ? def.make() : null;
    if (extra.text !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.text = extra.text;
    if (extra.aspect !== undefined && it.ctl && it.ctl.kind === "image") it.ctl.aspect = extra.aspect;
    if (extra.font !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.font = extra.font;
    if (extra.fontSize !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.fontSize = extra.fontSize;
    if (extra.opts !== undefined && it.ctl && it.ctl.kind === "seg") it.ctl.options = extra.opts;
    if (extra.rows !== undefined && it.ctl && it.ctl.kind === "tr") it.ctl.setDims(extra.rows, extra.steps);
    if (extra.min !== undefined && it.ctl && it.ctl.kind === "scrub") it.ctl.setRange(extra.min, extra.max);
    if (it.componentId) syncRecordFromItem(it);
    items.push(it); selectItem(it);
    if (it.parent) { var L = byId(it.parent); if (L && L.members) { L.members.push(it.id); relayout(L); } }
    if (!quiet) { if (!it.parent) applyBaseScaffold(); save(); }
    refreshInspector();
    return it;
  }
  function byId(id) { return items.filter(function (i) { return i.id === id; })[0] || null; }
  function parentLayoutOf(it) { return it.parent == null ? null : byId(it.parent); }
  function visibleChild(it) {
    if (it._mhidden || it.hidden) return false;
    if (!it.parent) return true;
    var L = byId(it.parent);
    if (!L) return false;
    if (L.layout && L.layout.type === "tabs" && (it.tabPage || 0) !== (L.layout.tab || 0)) return false;
    return visibleChild(L);
  }
  // scene trees: collapsed state, top-level items, ancestor chain
  var collapsedTree = {};
  function treeRoots() { return items.filter(function (it) { return it.parent == null; }); }
  function treeAncestors(it) {
    var chain = [], cur = it;
    while (cur && cur.parent != null) { cur = byId(cur.parent); if (cur) chain.unshift(cur.id); else break; }
    return chain;
  }
  function treeNodeEl(it, depth) {
    var kids = it.layout ? memsOf(it) : [];
    var row = document.createElement("div");
    row.className = "tnode" + (selected === it ? " sel" : "") + (visibleChild(it) ? "" : " dim");
    row.style.paddingLeft = (4 + depth * 14) + "px";
    var tw = document.createElement("span");
    tw.className = "tw"; tw.textContent = kids.length ? (collapsedTree[it.id] ? "▸" : "▾") : "·";
    if (kids.length) {
      tw.addEventListener("click", function (e) {
        e.stopPropagation();
        if (collapsedTree[it.id]) delete collapsedTree[it.id]; else collapsedTree[it.id] = 1;
        refreshInspector();
      });
    }
    row.appendChild(tw);
    var lb = document.createElement("span"); lb.className = "tlabel"; lb.textContent = it.label; row.appendChild(lb);
    var kd = document.createElement("span"); kd.className = "tkind";
    kd.textContent = it.tabPage ? it.kind + " ·p" + it.tabPage : it.kind;
    row.appendChild(kd);
    row.addEventListener("click", function () { selectItem(it); refreshInspector(); });
    return { row: row, kids: kids };
  }
  function appendTree(box, list, depth, forceOpen) {
    list.forEach(function (it) {
      var n = treeNodeEl(it, depth);
      box.appendChild(n.row);
      if (n.kids.length && (forceOpen || !collapsedTree[it.id])) appendTree(box, n.kids, depth + 1, forceOpen);
    });
  }
  // accordion primitive: vertical/horizontal sections, single/multi open.
  // section: {id, title, summary, build(body)}. Open state lives here
  // (module scope) so refreshInspector rebuilds keep it.
  var accClosed = {}; // multi-open: ids explicitly closed (absent = open)
  var accSingle; // single-open: id open; null = explicitly all closed; undefined = never chosen (default: first)
  // pure: open-set array after clicking id under mode ("single"|"multiple")
  function accResolve(openArr, id, mode) {
    var has = openArr.indexOf(id) >= 0;
    if (mode === "single") return (has && openArr.length === 1) ? [] : [id];
    if (has) return openArr.filter(function (x) { return x !== id; });
    return openArr.concat([id]);
  }
  function accIds(sections) { return sections.map(function (s) { return s.id; }); }
  function accOpen(sections, mode) {
    var ids = accIds(sections);
    if (mode === "single") {
      if (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) >= 0) return [accSingle];
      if (accSingle === null) return [];
      return ids.length ? [ids[0]] : [];
    }
    return ids.filter(function (id) { return !accClosed[id]; });
  }
  function accToggle(sections, id, mode, onToggle) {
    var ids = accIds(sections);
    if (mode === "single") {
      var cur = (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) >= 0) ? [accSingle]
        : (accSingle === null ? [] : (ids.length ? [ids[0]] : []));
      var nx = accResolve(cur, id, mode);
      accSingle = nx.length ? nx[0] : null;
    } else {
      var open = ids.filter(function (x) { return !accClosed[x]; });
      var nx2 = accResolve(open, id, mode);
      var closed = {};
      ids.forEach(function (x) { if (nx2.indexOf(x) < 0) closed[x] = 1; });
      accClosed = closed;
      if (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) < 0) accSingle = undefined;
    }
    (onToggle || refreshInspector)();
  }
  function renderAccordion(host, sections, opts) {
    opts = opts || {};
    var mode = opts.openMode === "single" ? "single" : "multiple";
    var hz = opts.orientation === "horizontal";
    var open = accOpen(sections, mode);
    var box = document.createElement("div");
    box.className = "acc" + (hz ? " acc-hz" : " acc-vt");
    sections.forEach(function (s) {
      var isOpen = open.indexOf(s.id) >= 0;
      var sec = document.createElement("div"); sec.className = "acc-sec";
      var h = document.createElement("div"); h.className = "acc-h";
      var tw = document.createElement("span"); tw.className = "tw"; tw.textContent = isOpen ? "▾" : "▸";
      h.appendChild(tw);
      var t = document.createElement("span"); t.className = "atitle"; t.textContent = s.title; h.appendChild(t);
      if (s.summary) { var sm = document.createElement("span"); sm.className = "asum"; sm.textContent = s.summary; h.appendChild(sm); }
      h.addEventListener("click", function () { accToggle(sections, s.id, mode, opts.onToggle); });
      sec.appendChild(h);
      if (isOpen) {
        var b = document.createElement("div"); b.className = "acc-b";
        s.build(b);
        sec.appendChild(b);
      }
      box.appendChild(sec);
    });
    host.appendChild(box);
    return box;
  }
  function presetLabel() {
    var P = PRESETS.filter(function (q) { return q.id === presetId; })[0];
    return P ? P.label : presetId;
  }
  function buildSceneBody(host) {
    var alive = {};
    items.forEach(function (it) { alive[it.id] = 1; });
    Object.keys(collapsedTree).forEach(function (id) { if (!alive[id]) delete collapsedTree[id]; });
    if (selected) treeAncestors(selected).forEach(function (id) { delete collapsedTree[id]; });
    var lab = document.createElement("label");
    lab.innerHTML = "<span style='width:44px'>Canvas</span>";
    var sel = document.createElement("select");
    projectCanvases.forEach(function (c) {
      var o = document.createElement("option"); o.value=c.id; o.textContent=c.name; o.selected=c.id===activeCanvasId; sel.appendChild(o);
    });
    sel.addEventListener("change", function () { if (sel.value !== activeCanvasId) switchCanvas(sel.value); });
    lab.appendChild(sel); host.appendChild(lab);
    var h1 = document.createElement("div"); h1.className = "tsub"; h1.textContent = "CANVAS TREE"; host.appendChild(h1);
    var box1 = document.createElement("div"); box1.className = "treebox";
    appendTree(box1, treeRoots(), 0, false);
    host.appendChild(box1);
    var h2 = document.createElement("div"); h2.className = "tsub"; h2.textContent = "OBJECT TREE"; host.appendChild(h2);
    var box2 = document.createElement("div"); box2.className = "treebox";
    if (!selected) {
      var em = document.createElement("div"); em.className = "hint";
      em.textContent = "No selection — select a control or layout to see its tree.";
      box2.appendChild(em);
    } else if (selected.layout) {
      appendTree(box2, memsOf(selected), 0, true);
    } else {
      box2.appendChild(treeNodeEl(selected, 0).row);
    }
    host.appendChild(box2);
  }
  // deletion operates on the live document: members are released (both
  // caches), then the component is detached, the box removed, and the
  // component record forgotten.
  function deleteItem(it) {
    var doc = currentDoc();
    if (it.layout) memsOf(it).forEach(function (m) {
      m.parent = null;
      try { doc.hierarchy.reparent(m.boxId, null); } catch { /* already top-level */ }
    });
    // any document children not in the item cache come along to top level
    Object.keys(doc.hierarchy.boxes).forEach(function (id) {
      var b = doc.hierarchy.boxes[id];
      if (b.parentId === it.boxId) {
        try { doc.hierarchy.reparent(id, null); } catch { /* already top-level */ }
        var child = items.filter(function (i) { return i.boxId === id; })[0];
        if (child) child.parent = null;
      }
    });
    items.forEach(function (other) { if (other.attachments) other.attachments = other.attachments.filter(function (a) { return a.target !== it.id; }); });
    if (it.parent) { var PL = byId(it.parent); if (PL && PL.members) PL.members = PL.members.filter(function (id) { return id !== it.id; }); items.splice(items.indexOf(it), 1); if (PL) relayout(PL); }
    else items.splice(items.indexOf(it), 1);
    var cid = it.componentId, hb = doc.hierarchy.boxes[it.boxId];
    if (hb) {
      if (hb.componentId) { try { doc.hierarchy.detach(it.boxId); } catch { /* already detached */ } }
      try { doc.hierarchy.removeBox(it.boxId); } catch { /* children remain */ }
    }
    if (cid) delete doc.components[cid];
    if (selected === it) selectItem(null);
    applyBaseScaffold(); save(); refreshInspector();
  }
  function save() {
    try {
      var idx = {}; items.forEach(function (it, i) { idx[it.id] = i; });
      var c = currentCanvas();
      if (!c) return;
      var doc = currentDoc();
      c.stage = { w: stage.w, h: stage.h };
      c.dataFields = dataStore.snapshot();
      // the live document is authoritative: component records and box layout
      // configs follow the runtime, then the snapshot is stored as the
      // canonical format (legacy boxes/items mirrors kept for older readers).
      items.forEach(function (it) {
        if (it.componentId) syncRecordFromItem(it);
        var hb = doc.hierarchy.boxes[it.boxId];
        if (hb && it.layout) hb.layout = JSON.parse(JSON.stringify(it.layout));
      });
      c.document = doc.snapshot();
      c.boxes = doc.hierarchy.serialize();
      c.items = items.map(function (it) {
          var d = { kind: it.kind, x: it.x, y: it.y, w: it.w, h: it.h,
            parentIdx: it.parent == null ? -1 : idx[it.parent],
            memberOrder: it.parent == null || !byId(it.parent) ? -1 : byId(it.parent).members.indexOf(it.id),
            tabPage: it.tabPage || 0 };
          d.boxId = it.boxId; d.componentId = it.componentId;
          if (it.layout) d.props = it.layout;
          if (it.template) d.template=it.template;
          if (it.modules) d.modules=it.modules.map(function(m){ var copy=JSON.parse(JSON.stringify(m)); if(copy.type==='activate'){copy.config.targetIdx=idx[copy.config.target] === undefined ? -1 : idx[copy.config.target]; delete copy.config.target;} else if(copy.type==='textBinding'){copy.config.sourceIdx=idx[copy.config.source] === undefined ? -1 : idx[copy.config.source]; delete copy.config.source;} return copy; });
          if (it.attachments && it.attachments.length) d.attachments = it.attachments.filter(function(a) { return idx[a.target] !== undefined; }).map(function(a) { return {edge:a.edge,targetIdx:idx[a.target],target_edge:a.target_edge,offset:a.offset}; });
          if (it.ctl && it.ctl.kind === "text") { d.text = it.ctl.text; d.font = it.ctl.font; d.fontSize = it.ctl.fontSize; }
          if (it.ctl && it.ctl.kind === "seg") d.opts = it.ctl.options;
          if (it.ctl && it.ctl.kind === "tr") { d.rows = it.ctl.rows; d.steps = it.ctl.steps; }
          if (it.ctl && it.ctl.kind === "scrub") { d.min = it.ctl.min; d.max = it.ctl.max; }
          if (it.ctl && it.ctl.kind === "image") d.aspect = it.ctl.aspect;
          return d;
        });
      localStorage.setItem(storeKey(), JSON.stringify({version:2, activeCanvasId:activeCanvasId, canvases:projectCanvases}));
    } catch (e) { /* ignore */ }
  }

  function fit() {
    var r = wrap.getBoundingClientRect();
    var cw = Math.max(r.width, stage.x + stage.w + 40), ch = Math.max(r.height, stage.y + stage.h + 40);
    canvas.width = cw * DPR; canvas.height = ch * DPR;
    canvas.style.width = cw + "px"; canvas.style.height = ch + "px";
  }
  new ResizeObserver(fit).observe(wrap); fit();

  function stageRect() { return { x: stage.x, y: stage.y, w: stage.w, h: stage.h }; }
  function device() { return NCT.Device.pick({ x: 0, y: 0, w: stage.w, h: stage.h }); }

  /* ---- layout widgets live in layout.js (NCTLayout); thin local wrappers ---- */
  function bodyOf(L) { return NCTLayout.bodyOf(L); }
  function memsOf(L) { return NCTLayout.membersOf(items, L); }
  // moving a layout frame carries its contents along by the same delta
  function carryMembers(L, dx, dy) {
    if (!dx && !dy) return;
    memsOf(L).forEach(function (m) {
      m.x += dx; m.y += dy;
      if (m.layout) carryMembers(m, dx, dy);
    });
  }
  // shared track geometry for columnar boxes (layout coords).
  // columns tracks come from the scaffold (honors weights); masonry/stagger are uniform.
  function trackGeom(L) {
    var p = L.layout;
    if (p.type !== "columns" && p.type !== "masonry" && p.type !== "stagger") return null;
    var b = bodyOf(L), cols = Math.max(1, p.columns || 1), gut = p.gutter || 0;
    var tracks = [], guts = [], k;
    if (p.type === "columns") {
      var wts = NCTLayout.weights(p, cols), ws = wts ? wts.slice() : [];
      while (ws.length < cols) ws.push(1);
      var rr = NCT.Scaffold.create("C").split_columns("c", ws, gut / Math.max(1, b.w)).resolve(b);
      for (k = 0; k < cols; k++) tracks.push({ l: rr.v["c" + k + ".left"], r: rr.v["c" + k + ".right"] });
    } else {
      var cw = (b.w - gut * (cols - 1)) / cols;
      for (k = 0; k < cols; k++) tracks.push({ l: b.x + k * (cw + gut), r: b.x + k * (cw + gut) + cw });
    }
    for (k = 1; k < cols; k++) {
      var gl = tracks[k - 1].r, gr = tracks[k].l;
      guts.push({ l: gl, r: gr, c: (gl + gr) / 2 });
    }
    return { body: b, tracks: tracks, guts: guts };
  }
  // gutter divider under a canvas point? → {k (1-based), } or null
  function dividerAt(L, p) {
    var g = trackGeom(L);
    if (!g) return null;
    var b = g.body;
    if (p.y < stage.y + b.y || p.y > stage.y + b.y + b.h) return null;
    for (var k = 0; k < g.guts.length; k++) {
      if (Math.abs(p.x - stage.x - g.guts[k].c) <= 5) return { k: k + 1 };
    }
    return null;
  }
  // drag a gutter divider: columns adjusts neighbor track weights,
  // masonry/stagger adjust the shared gutter.
  function dragDivider(d, p) {
    var L = d.it, lp = L.layout, tg = trackGeom(L);
    if (!tg) return;
    var X = p.x - stage.x - tg.body.x; // body-rel target for the divider center
    if (lp.type === "columns") {
      var cols = tg.tracks.length, gut = lp.gutter || 0, k = d.k, i;
      var ws0 = tg.tracks.map(function (t) { return t.r - t.l; });
      var W = tg.body.w - gut * (cols - 1), sumL = 0;
      for (i = 0; i < k; i++) sumL += ws0[i];
      var minW = 24;
      var lo = (k - 1) * gut + gut / 2 + minW * k;
      var hi = tg.body.w - (cols - k - 1) * gut - gut / 2 - minW * (cols - k);
      X = Math.max(lo, Math.min(hi, X));
      var wantL = X - (k - 1) * gut - gut / 2, wantR = W - wantL;
      var s0 = wantL / sumL, s1 = wantR / (W - sumL);
      lp.weights = ws0.map(function (w, j) { return Math.max(8, Math.round(w * (j < k ? s0 : s1))); });
    } else {
      var cur = tg.guts[d.k - 1], g0 = lp.gutter || 0;
      var g1 = Math.max(0, Math.min(40, Math.round(g0 + (X - (cur.c - tg.body.x)))));
      if (g1 === g0) return;
      lp.gutter = g1;
    }
    relayout(L); save();
  }
  // perimeter config controls: one shared set per class (layout type or
  // control kind), shown on the selected object when CONFIG is on.
  // Coverage by class (every kind considered): layouts — columns/masonry/
  // stagger C-/C+, flow align+gap, stack gap, tabs T-/T+, window none
  // (freeform container). Controls — text A-/A+ size + F font combo,
  // image aspect cycler, seg S-/S+ options, TR rows/steps, scrub min/max.
  // fader/knob/vu/smr/trim/pad/adsr/eq/wave/jog show no chips: fixed
  // function or live performance state with nothing persisted to configure.
  var FONT_FAMS = [["Georgia, serif", "Serif"], ["Arial, Helvetica, sans-serif", "Sans"], ["\"JetBrains Mono\", monospace", "Mono"]];
  function perimDefs(it) {
    if (it.layout) {
      var t = it.layout.type;
      if (t === "columns" || t === "masonry" || t === "stagger")
        return [{ id: "col-", label: "C−", w: 26 }, { id: "col+", label: "C+", w: 26 }];
      if (t === "flow") {
        var al = (it.layout.align || "left").toUpperCase();
        return [{ id: "align", label: "A:" + al.charAt(0), w: 36 },
          { id: "gap-", label: "G−", w: 26 }, { id: "gap+", label: "G+", w: 26 }];
      }
      if (t === "stack") return [{ id: "gap-", label: "G−", w: 26 }, { id: "gap+", label: "G+", w: 26 }];
      if (t === "tabs") return [{ id: "tab-", label: "T−", w: 26 }, { id: "tab+", label: "T+", w: 26 }];
      if (t === "matrix") return [{ id: "mcol-", label: "C−", w: 26 }, { id: "mcol+", label: "C+", w: 26 },
        { id: "mrow-", label: "R−", w: 26 }, { id: "mrow+", label: "R+", w: 26 }];
      return [];
    }
    if (it.ctl && it.ctl.kind === "text")
      return [{ id: "fs-", label: "A−", w: 26 }, { id: "fs+", label: "A+", w: 26 }, { id: "font", label: "F▾", w: 30 }];
    if (it.ctl && it.ctl.kind === "image")
      return [{ id: "aspect", label: it.ctl.aspect, w: 44 }];
    if (it.ctl && it.ctl.kind === "seg")
      return [{ id: "seg-", label: "S−", w: 26 }, { id: "seg+", label: "S+", w: 26 }];
    if (it.ctl && it.ctl.kind === "tr")
      return [{ id: "trR-", label: "R−", w: 26 }, { id: "trR+", label: "R+", w: 26 },
        { id: "trS-", label: "S−", w: 26 }, { id: "trS+", label: "S+", w: 26 }];
    if (it.ctl && it.ctl.kind === "scrub")
      return [{ id: "scN-", label: "N−", w: 26 }, { id: "scN+", label: "N+", w: 26 },
        { id: "scX-", label: "X−", w: 26 }, { id: "scX+", label: "X+", w: 26 }];
    return [];
  }
  // adaptive stepper for scrub range edits (~1/20 of the span, 1-2-5 rounded)
  function rangeStep(a, b) {
    var r = Math.max(1, b - a) / 20, p = Math.pow(10, Math.floor(Math.log10(r))), m = r / p;
    return Math.max(1, Math.round((m >= 7.5 ? 10 : m >= 3.5 ? 5 : m >= 1.5 ? 2 : 1) * p));
  }
  // chip rects in canvas coords, centered above the frame
  function perimChips(it) {
    var defs = perimDefs(it), out = [], i, total = 0, gap = 4;
    if (!defs.length) return out;
    for (i = 0; i < defs.length; i++) total += defs[i].w;
    total += gap * (defs.length - 1);
    var rx = stage.x + it.x, ry = stage.y + it.y;
    var x = rx + Math.max(0, (it.w - total) / 2), y = Math.max(stage.y + 2, ry - 26);
    for (i = 0; i < defs.length; i++) {
      out.push({ id: defs[i].id, label: defs[i].label, x: Math.round(x), y: Math.round(y), w: defs[i].w, h: 20 });
      x += defs[i].w + gap;
    }
    return out;
  }
  function perimChipAt(it, p) {
    var chips = perimChips(it);
    for (var i = 0; i < chips.length; i++) {
      var b = chips[i];
      if (p.x >= b.x && p.x <= b.x + b.w && p.y >= b.y && p.y <= b.y + b.h) return b;
    }
    return null;
  }
  function attachmentChips(it) {
    if (!NCTAttachments.eligible(it)) return [];
    var active = it.attachments || [], candidates = NCTAttachments.candidates(items.filter(visibleChild),it,16);
    var chosen = [];
    ["x", "y"].forEach(function(axis) {
      function axisOf(edge) { return edge === "left" || edge === "right" ? "x" : "y"; }
      var link = active.find(function(a) { return axisOf(a.edge) === axis; });
      var candidate = !link && candidates.find(function(a) { return axisOf(a.edge) === axis; });
      var a = link || candidate;
      if (!a) return;
      var x = stage.x + it.x, y = stage.y + it.y;
      if (axis === "x") { x += a.edge === "left" ? -62 : it.w + 6; y += it.h / 2 - 10; }
      else { x += it.w / 2 - 29; y += a.edge === "top" ? -48 : it.h + 8; }
      chosen.push({x:x,y:y,w:58,h:20,link:a,attached:!!link,axis:axis});
    });
    return chosen;
  }
  function attachmentChipAt(it, p) {
    return attachmentChips(it).find(function(c) { return p.x>=c.x && p.x<=c.x+c.w && p.y>=c.y && p.y<=c.y+c.h; });
  }
  function activateAttachment(it, chip) {
    if (chip.attached) it.attachments = (it.attachments || []).filter(function(a) { return a !== chip.link; });
    else {
      var result = NCTAttachments.attach(items,it,chip.link);
      if (!result.ok) { window.alert(result.error); return; }
    }
    resolveAttachments(); save(); refreshInspector();
  }
  function drawPerim(g, it) {
    perimChips(it).forEach(function (c) {
      g.fillStyle = "#152012";
      g.beginPath(); g.roundRect(c.x, c.y, c.w, c.h, 3); g.fill();
      g.strokeStyle = "#5cb85c"; g.lineWidth = 1; g.stroke();
      g.fillStyle = "#7be07b"; g.font = "600 10px system-ui"; g.textAlign = "center"; g.textBaseline = "middle";
      g.fillText(c.label, c.x + c.w / 2, c.y + c.h / 2 + 1);
    });
    attachmentChips(it).forEach(function(c) {
      var target = byId(c.link.target);
      if (!target) return;
      var axis = c.axis, a = NCTAttachments.value(it,c.link.edge), b = NCTAttachments.value(target,c.link.target_edge);
      var cx = axis === "x" ? stage.x + (a+b)/2 : stage.x + it.x + it.w/2;
      var cy = axis === "y" ? stage.y + (a+b)/2 : stage.y + it.y + it.h/2;
      g.strokeStyle = "#85c8ff"; g.setLineDash([3,3]); g.beginPath();
      if (axis === "x") { g.moveTo(stage.x+a,cy); g.lineTo(stage.x+b,cy); }
      else { g.moveTo(cx,stage.y+a); g.lineTo(cx,stage.y+b); }
      g.stroke(); g.setLineDash([]);
      g.fillStyle = "#132a3c"; g.fillRect(c.x,c.y,c.w,c.h); g.strokeStyle = "#85c8ff"; g.strokeRect(c.x+.5,c.y+.5,c.w-1,c.h-1);
      g.fillStyle = "#d7efff"; g.font = "600 10px system-ui"; g.textAlign = "center"; g.textBaseline = "middle";
      g.fillText(c.attached ? "Unlink" : "Attach",c.x+c.w/2,c.y+c.h/2);
    });
    if (it.layout && it.layout.type === "matrix") drawMatrixGutters(g, it);
  }
  // fixed-cell matrixes snap the box to the grid (auto-height still flows
  // through relayout). Shared by steppers, inspector rows, mode switches.
  function matrixSnap(it) {
    var p = it.layout, gut = p.gutter || 0, gap = p.gap || 0, cell = Math.max(8, Math.round(p.cell) || 72);
    it.w = Math.max(60, 16 + p.columns * cell + gut * (p.columns - 1));
    if (!p.fixed) it.h = 30 + NCTLayout.chromeH(it) + p.rows * cell + gap * (p.rows - 1) + 8;
  }
  // shared matrix count setters: set count, snap the box to the grid in
  // fixed-cell mode (scale mode rescales cells to fit instead), relayout.
  function matrixSetCols(it, n) {
    it.layout.columns = Math.max(1, Math.min(12, Math.round(n) || 1));
    if (it.layout.mode === "fixed") matrixSnap(it);
    relayout(it);
  }
  function matrixSetRows(it, n) {
    it.layout.rows = Math.max(1, Math.min(12, Math.round(n) || 1));
    if (it.layout.mode === "fixed") matrixSnap(it);
    relayout(it);
  }
  // gutter union toggles for square matrixes. Returns {r,c,dir} of the gutter
  // segment under a canvas point, or null. dir "v" spans rows, "h" spans cols.
  function matrixGutterAt(it, p) {
    var L = it.layout;
    if (!L || L.type !== "matrix") return null;
    var b = NCTLayout.bodyOf(it), g = NCTLayout.matrixGeom(L, b.w);
    for (var k = 1; k < g.cols; k++) {
      var gx = stage.x + b.x + k * (g.cell + (L.gutter || 0)) - (L.gutter || 0) / 2;
      for (var r = 0; r < g.rows; r++) {
        var gy = stage.y + b.y + r * (g.cell + (L.gap || 0)) + g.cell / 2;
        if (Math.abs(p.x - gx) <= 5 && Math.abs(p.y - gy) <= Math.max(5, g.cell / 2)) return { r: r, c: k, dir: "v" };
      }
    }
    for (var k2 = 1; k2 < g.rows; k2++) {
      var gy2 = stage.y + b.y + k2 * (g.cell + (L.gap || 0)) - (L.gap || 0) / 2;
      for (var c = 0; c < g.cols; c++) {
        var gx2 = stage.x + b.x + c * (g.cell + (L.gutter || 0)) + g.cell / 2;
        if (Math.abs(p.y - gy2) <= 5 && Math.abs(p.x - gx2) <= Math.max(5, g.cell / 2)) return { r: k2, c: c, dir: "h" };
      }
    }
    return null;
  }
  function drawMatrixGutters(g, it) {
    var L = it.layout, b = NCTLayout.bodyOf(it), mg = NCTLayout.matrixGeom(L, b.w);
    var gut = L.gutter || 0, gap = L.gap || 0;
    function dot(cx, cy, txt) {
      g.fillStyle = "#152012";
      g.beginPath(); g.arc(cx, cy, 7, 0, 7); g.fill();
      g.strokeStyle = "#5cb85c"; g.lineWidth = 1; g.stroke();
      g.fillStyle = "#7be07b"; g.font = "600 10px system-ui"; g.textAlign = "center"; g.textBaseline = "middle";
      g.fillText(txt, cx, cy + 1);
    }
    var uAt = function (r, c) {
      var us = L.unions || [];
      for (var i = 0; i < us.length; i++) {
        var u = us[i];
        if (r >= u.r && r < u.r + u.rs && c >= u.c && c < u.c + u.cs) return i;
      }
      return -1;
    };
    var r, c, k, u;
    for (k = 1; k < mg.cols; k++) for (r = 0; r < mg.rows; r++) {
      u = uAt(r, k - 1); var v = uAt(r, k);
      if (u >= 0 && u === v) continue; // interior of a union: no gutter control
      dot(stage.x + b.x + k * (mg.cell + gut) - gut / 2, stage.y + b.y + r * (mg.cell + gap) + mg.cell / 2, (u >= 0 || v >= 0) ? "⇄" : "+");
    }
    for (k = 1; k < mg.rows; k++) for (c = 0; c < mg.cols; c++) {
      u = uAt(k - 1, c); var w = uAt(k, c);
      if (u >= 0 && u === w) continue;
      dot(stage.x + b.x + c * (mg.cell + gut) + mg.cell / 2, stage.y + b.y + k * (mg.cell + gap) - gap / 2, (u >= 0 || w >= 0) ? "⇄" : "+");
    }
  }
  // gutter toggle entry point: hit-test then merge/split, false = no gutter here.
  function matrixGutterToggle(it, p) {
    if (!it.layout || it.layout.type !== "matrix") return false;
    var gu = matrixGutterAt(it, p);
    if (!gu) return false;
    return matrixUnionToggle(it, gu.r, gu.c, gu.dir);
  }
  // merge two adjacent base cells, or split a union they belong to:
  // touching a union's edge dissolves it, touching two plain cells unions them.
  function matrixUnionToggle(it, r, c, dir) {
    var L = it.layout, A, B;
    if (dir === "v") { A = { r: r, c: c - 1 }; B = { r: r, c: c }; }
    else { A = { r: r - 1, c: c }; B = { r: r, c: c }; }
    if (!L.unions) L.unions = [];
    function at(cell) {
      for (var i = 0; i < L.unions.length; i++) {
        var u = L.unions[i];
        if (cell.r >= u.r && cell.r < u.r + u.rs && cell.c >= u.c && cell.c < u.c + u.cs) return i;
      }
      return -1;
    }
    var ia = at(A), ib = at(B);
    if (ia >= 0 && ia === ib) { L.unions.splice(ia, 1); }
    else {
      // dissolve any touching union(s) first, descending so splices don't shift
      var drop = [];
      if (ia >= 0) drop.push(ia);
      if (ib >= 0 && ib !== ia) drop.push(ib);
      drop.sort(function (x, y) { return y - x; });
      drop.forEach(function (i) { L.unions.splice(i, 1); });
      if (ia < 0 && ib < 0) L.unions.push(dir === "v" ? { r: r, c: c - 1, rs: 1, cs: 2 } : { r: r - 1, c: c, rs: 2, cs: 1 });
    }
    relayout(it); save(); refreshInspector();
    return true;
  }
  function perimAction(it, p) {
    var c = perimChipAt(it, p);
    if (!c) return false;
    var lp = it.layout;
    if (c.id === "col-") { lp.columns = Math.max(1, (lp.columns || 1) - 1); NCTLayout.syncWeights(lp); relayout(it); }
    else if (c.id === "col+") { lp.columns = Math.min(6, (lp.columns || 1) + 1); NCTLayout.syncWeights(lp); relayout(it); }
    else if (c.id === "mcol-") { matrixSetCols(it, it.layout.columns - 1); }
    else if (c.id === "mcol+") { matrixSetCols(it, it.layout.columns + 1); }
    else if (c.id === "mrow-") { matrixSetRows(it, it.layout.rows - 1); }
    else if (c.id === "mrow+") { matrixSetRows(it, it.layout.rows + 1); }
    else if (c.id === "gap-") { lp.gap = Math.max(0, (lp.gap || 0) - 1); relayout(it); }
    else if (c.id === "gap+") { lp.gap = Math.min(32, (lp.gap || 0) + 1); relayout(it); }
    else if (c.id === "align") {
      lp.align = lp.align === "left" ? "center" : lp.align === "center" ? "right" : "left";
      relayout(it);
    }
    else if (c.id === "tab-") {
      if (lp.tabs.length > 1) { lp.tabs.pop(); lp.tab = Math.min(lp.tab || 0, lp.tabs.length - 1); relayout(it); }
    }
    else if (c.id === "tab+") {
      if (lp.tabs.length < 8) { lp.tabs.push("T" + (lp.tabs.length + 1)); relayout(it); }
    }
    else if (c.id === "fs-") { it.ctl.fontSize = it.ctl.fontSize - 1; }
    else if (c.id === "fs+") { it.ctl.fontSize = it.ctl.fontSize + 1; }
    else if (c.id === "font") { showFontCombo(it); return true; }
    else if (c.id === "seg-") {
      var so = it.ctl.options;
      if (so.length > 2) { it.ctl.options = so.slice(0, -1); }
    }
    else if (c.id === "seg+") {
      var sa = it.ctl.options;
      if (sa.length < 8) { sa.push("S" + (sa.length + 1)); it.ctl.options = sa; }
    }
    else if (c.id === "trR-") { it.ctl.setDims(it.ctl.rows - 1, it.ctl.steps); }
    else if (c.id === "trR+") { it.ctl.setDims(it.ctl.rows + 1, it.ctl.steps); }
    else if (c.id === "trS-") { it.ctl.setDims(it.ctl.rows, it.ctl.steps - 1); }
    else if (c.id === "trS+") { it.ctl.setDims(it.ctl.rows, it.ctl.steps + 1); }
    else if (c.id === "scN-") { var n0 = it.ctl.min, x0 = it.ctl.max, s0 = rangeStep(n0, x0); it.ctl.setRange(n0 - s0, x0); }
    else if (c.id === "scN+") { var n1 = it.ctl.min, x1 = it.ctl.max, s1 = rangeStep(n1, x1); it.ctl.setRange(n1 + s1, x1); }
    else if (c.id === "scX-") { var n2 = it.ctl.min, x2 = it.ctl.max, s2 = rangeStep(n2, x2); it.ctl.setRange(n2, x2 - s2); }
    else if (c.id === "scX+") { var n3 = it.ctl.min, x3 = it.ctl.max, s3 = rangeStep(n3, x3); it.ctl.setRange(n3, x3 + s3); }
    else if (c.id === "aspect") {
      var order = ["16:9", "4:3", "1:1"];
      var nx = order[(order.indexOf(it.ctl.aspect) + 1) % order.length];
      it.ctl.aspect = nx;
      it.h = Math.max(40, Math.round(it.w / { "16:9": 16 / 9, "4:3": 4 / 3, "1:1": 1 }[nx]));
    }
    save(); refreshInspector();
    return true;
  }
  var fontComboIt = null, fontComboEl = null;
  function hideFontCombo() {
    if (fontComboEl && fontComboEl.parentNode) fontComboEl.parentNode.removeChild(fontComboEl);
    fontComboEl = null; fontComboIt = null;
  }
  function showFontCombo(it) {
    hideFontCombo();
    fontComboIt = it;
    var wrapEl = document.getElementById("wrap");
    var cr = canvas.getBoundingClientRect(), wr = wrapEl.getBoundingClientRect();
    var el = document.createElement("select");
    FONT_FAMS.forEach(function (f) {
      var o = document.createElement("option");
      o.value = f[0]; o.textContent = f[1]; if (it.ctl.font === f[0]) o.selected = true;
      el.appendChild(o);
    });
    el.style.cssText = "position:absolute;z-index:55;min-width:110px;background:#1e1f21;color:#e8e8e8;border:1px solid #5cb85c;border-radius:4px;padding:5px 8px;font-size:12px;box-shadow:0 8px 24px rgba(0,0,0,.7)";
    el.style.left = Math.max(4, cr.left - wr.left + stage.x + it.x) + "px";
    el.style.top = Math.max(4, cr.top - wr.top + stage.y + it.y - 34) + "px";
    el.addEventListener("change", function () { it.ctl.font = el.value; save(); refreshInspector(); hideFontCombo(); });
    el.addEventListener("keydown", function (e) { if (e.key === "Escape") hideFontCombo(); });
    wrapEl.appendChild(el);
    fontComboEl = el;
  }
  // interior construction lines: what this box allows, drawn under members.
  // columnar boxes show track dividers + gutter bands; flow/stack show slot cells.
  function drawConstruction(g, it, st) {
    var b = bodyOf(it);
    var p = it.layout, k;
    g.save(); g.beginPath(); g.rect(st.x + b.x, st.y + b.y, b.w, b.h); g.clip();
    if (p.type === "columns" || p.type === "masonry" || p.type === "stagger") {
      var tg = trackGeom(it);
      if (tg) {
        for (k = 0; k < tg.tracks.length; k++) {
          g.fillStyle = "rgba(92,184,92,0.06)";
          g.fillRect(st.x + tg.tracks[k].l, st.y + b.y, tg.tracks[k].r - tg.tracks[k].l, b.h);
        }
        g.setLineDash([4, 3]);
        for (k = 0; k < tg.guts.length; k++) {
          var gu = tg.guts[k];
          g.fillStyle = "rgba(92,184,92,0.10)";
          g.fillRect(st.x + gu.l, st.y + b.y, Math.max(0, gu.r - gu.l), b.h);
          g.strokeStyle = "rgba(123,224,123,0.55)"; g.lineWidth = 1;
          g.beginPath(); g.moveTo(st.x + gu.c + .5, st.y + b.y); g.lineTo(st.x + gu.c + .5, st.y + b.y + b.h); g.stroke();
          g.strokeStyle = "rgba(92,184,92,0.35)";
          g.beginPath(); g.moveTo(st.x + gu.r + .5, st.y + b.y); g.lineTo(st.x + gu.r + .5, st.y + b.y + b.h); g.stroke();
        }
        g.setLineDash([]);
      }
    } else if (p.type === "matrix") {
      var mg = NCTLayout.matrixGeom(p, b.w), gut = p.gutter || 0, gapm = p.gap || 0;
      g.strokeStyle = "rgba(92,184,92,0.35)"; g.lineWidth = 1;
      g.beginPath();
      for (k = 0; k <= mg.cols; k++) {
        var lx = st.x + b.x + k * (mg.cell + gut) - (k ? gut : 0) + .5;
        g.moveTo(lx, st.y + b.y); g.lineTo(lx, st.y + b.y + b.h);
      }
      for (k = 0; k <= mg.rows; k++) {
        var ly = st.y + b.y + k * (mg.cell + gapm) - (k ? gapm : 0) + .5;
        g.moveTo(st.x + b.x, ly); g.lineTo(st.x + b.x + b.w, ly);
      }
      g.stroke();
      // union outlines
      (p.unions || []).forEach(function (u) {
        g.strokeStyle = "#7be07b"; g.lineWidth = 2; g.setLineDash([]);
        g.strokeRect(st.x + b.x + u.c * (mg.cell + gut) + .5, st.y + b.y + u.r * (mg.cell + gapm) + .5,
          u.cs * mg.cell + (u.cs - 1) * gut - 1, u.rs * mg.cell + (u.rs - 1) * gapm - 1);
      });
    } else if (p.type === "flow" || p.type === "stack") {
      var gap = p.gap || 0;
      g.setLineDash([4, 3]);
      g.strokeStyle = "rgba(92,184,92,0.45)"; g.lineWidth = 1;
      memsOf(it).forEach(function (m) {
        if (m.layout) return;
        g.strokeRect(st.x + m.x - gap / 2 + .5, st.y + m.y - gap / 2 + .5, m.w + gap - 1, m.h + gap - 1);
      });
      g.setLineDash([]);
    }
    g.restore();
  }
  function layoutSummary(L) { return NCTLayout.summary(L); }
  // scaffold placement reads and updates document box geometry: item x/y/w/h
  // are proxies onto the live document rects (see bindItemToDoc), so every
  // relayout write lands on the owning box directly.
  function relayout(L) {
    var root = L, seen = {};
    while (root && root.parent && !seen[root.id]) { seen[root.id] = true; var parent = byId(root.parent); if (!parent || !parent.layout) break; root = parent; }
    if (root) NCTLayout.relayoutTree(root, { items: items });
  }

  function resolveAttachments() {
    if (!items.some(function(it) { return it.attachments && it.attachments.length; })) return;
    var result = NCTAttachments.resolve(items);
    if (!result.ok) return;
    items.forEach(function(it) {
      var box = result.boxes[String(it.id)];
      if (!box || it.parent) return;
      var dx=box.x-it.x, dy=box.y-it.y;
      if (it.layout && (dx || dy)) carryMembers(it,dx,dy);
      it.x=box.x; it.y=box.y;
    });
  }
  function detachReferences(it) {
    it.attachments = [];
    items.forEach(function(other) { if (other.attachments) other.attachments = other.attachments.filter(function(a) { return a.target !== it.id; }); });
  }
  var last = performance.now();
  function frame(now) {
    var dt = Math.min(0.05, (now - last) / 1000); last = now;
    items.forEach(function (it) { if (it.ctl && it.ctl.tick) it.ctl.tick(dt, now / 1000); });
    resolveAttachments();
    draw();
    requestAnimationFrame(frame);
  }

  function resizeHandles(it) {
    var x = stage.x + it.x, y = stage.y + it.y, w = it.w, h = it.h;
    return [["nw",x,y], ["n",x+w/2,y], ["ne",x+w,y], ["e",x+w,y+h/2],
      ["se",x+w,y+h], ["s",x+w/2,y+h], ["sw",x,y+h], ["w",x,y+h/2]];
  }
  function resizeHandleAt(it, p) {
    if (!it || !it.layout || !visibleChild(it)) return null;
    var handles = resizeHandles(it);
    for (var i=0; i<handles.length; i++) if (Math.abs(p.x-handles[i][1]) <= 7 && Math.abs(p.y-handles[i][2]) <= 7) return handles[i][0];
    return null;
  }
  function resizeCursor(handle) {
    return ({n:"ns-resize",s:"ns-resize",e:"ew-resize",w:"ew-resize",nw:"nwse-resize",se:"nwse-resize",ne:"nesw-resize",sw:"nesw-resize"})[handle] || "";
  }
  function previewDrop(p, dragged, def) {
    var target = layoutAt(p, dragged), slot = null;
    if (!target) return null;
    // Run the same placement algorithm on copies so the cue shows where an
    // appended member will actually land without changing the document.
    var copies = items.map(function (item) {
      var copy = Object.assign({}, item);
      if (item.layout) copy.layout = JSON.parse(JSON.stringify(item.layout));
      if (item.members) copy.members = item.members.slice();
      return copy;
    });
    var dst = copies.find(function (item) { return item.id === target.id; });
    var item = dragged ? copies.find(function (entry) { return entry.id === dragged.id; }) :
      {id:"__drop_preview__", w:def.dw, h:def.dh};
    if (!item) return {target:target, slot:null};
    if (item.parent && item.parent !== dst.id) {
      var old = copies.find(function (entry) { return entry.id === item.parent; });
      if (old && old.members) old.members = old.members.filter(function (id) { return id !== item.id; });
    }
    if (dst.members.indexOf(item.id) < 0) dst.members.push(item.id);
    item.parent = dst.id;
    item.columnSlot = columnAt(target,p);
    // order-driven layouts resolve the same member position on the copies
    var pref = slotRefAt(target, p, dragged ? dragged.id : -1);
    if (pref !== undefined) {
      var cpm = dst.members.filter(function (id) { return id !== item.id; });
      var pai = (pref == null || cpm.indexOf(pref) < 0) ? cpm.length : cpm.indexOf(pref);
      cpm.splice(pai, 0, item.id); dst.members = cpm;
    }
    item._mhidden = false;
    item.tabPage = dst.layout.type === "tabs" ? (dst.layout.tab || 0) : 0;
    if (!dragged) copies.push(item);
    NCTLayout.relayout(dst, {items:copies});
    if (!item._mhidden) slot = {x:item.x,y:item.y,w:item.w,h:item.h};
    return {target:target, slot:slot};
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
      g.fillStyle = "rgba(92,184,92,0.07)"; g.fillRect(x1, st.y, x2 - x1, st.h);
      g.fillStyle = "rgba(92,184,92,0.5)"; g.font = "9px system-ui"; g.textAlign = "left";
      g.fillText(String(i + 1), x1 + 3, st.y + 12);
    }
    // content-area inset box (engine frame)
    var fr = NCT.Scaffold.inset_frame("C", 16).layout_box(st);
    g.strokeStyle = "rgba(92,184,92,0.4)"; g.strokeRect(fr.x, fr.y, fr.w, fr.h);
    // layout widgets first (dashed scaffold frames), then controls on top
    items.filter(function (it) { return it.layout && visibleChild(it); }).sort(function (a,b) { return treeAncestors(a).length - treeAncestors(b).length; }).forEach(function (it) {
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.fillStyle=m.config.fill; g.fillRect(r.x,r.y,r.w,r.h); } });
      g.setLineDash([6, 4]);
      g.strokeStyle = it === selected ? "#5cb85c" : "rgba(92,184,92,0.45)";
      g.lineWidth = it === selected ? 2 : 1.5;
      g.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
      g.setLineDash([]);
      g.fillStyle = it === selected ? "#152012" : "#15171c";
      g.fillRect(r.x, r.y, r.w, 24);
      K.T(g, it.label.toUpperCase() + "  ·  " + layoutSummary(it), r.x + 8, r.y + 16, 10, "#7be07b", "left", true);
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
          g.fillStyle = on ? "#1e3a1e" : "#202224";
          g.beginPath(); g.roundRect(tx, ty, tr.w, tr.h, 4); g.fill();
          if (on) { g.strokeStyle = "#5cb85c"; g.strokeRect(tx + .5, ty + .5, tr.w - 1, tr.h - 1); }
          K.T(g, t, tx + tr.w / 2, ty + 15, 10, on ? "#7be07b" : "#8a8d90", "center");
        });
      }
      drawConstruction(g, it, st);
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.strokeStyle=m.config.stroke; g.lineWidth=2; g.strokeRect(r.x,r.y,r.w,r.h); } if(m.enabled && m.type==='dropArea' && m.config.enabled!==false) { g.strokeStyle='#78d7ff'; g.setLineDash([4,3]); g.strokeRect(r.x+3,r.y+3,r.w-6,r.h-6); g.setLineDash([]); } });
      if (!it.members.length) K.T(g, "drop controls or layouts here", r.x + 8, r.y + 30 + NCTLayout.chromeH(it) + 22, 11, "#5a5c5e");
      if (it === selected && mode === "arrange") {
        g.fillStyle = "#5cb85c";
        g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
      }
    });
    items.forEach(function (it) {
      if (it.layout || !visibleChild(it)) return;
      if (it.kind === 'emptybox') {
        g.strokeStyle='#8ab4ff';g.setLineDash([4,4]);g.strokeRect(st.x+it.x,st.y+it.y,it.w,it.h);g.setLineDash([]);
        K.T(g,'EMPTY BOX',st.x+it.x+8,st.y+it.y+18,10,'#8ab4ff');return;
      }
      if (!it.ctl) return;
      var r = { x: st.x + it.x, y: st.y + it.y, w: it.w, h: it.h };
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.fillStyle=m.config.fill; g.fillRect(r.x,r.y,r.w,r.h); } });
      var PL = it.parent != null ? byId(it.parent) : null;
      if (PL && PL.layout && PL.layout.fixed) {
        var bb = bodyOf(PL);
        g.save(); g.beginPath(); g.rect(st.x + bb.x, st.y + bb.y, bb.w, bb.h); g.clip();
        it.ctl.draw(g, r);
        g.restore();
      } else it.ctl.draw(g, r);
      (it.modules || []).forEach(function(m) { if(m.enabled && m.type==='style') { g.strokeStyle=m.config.stroke; g.lineWidth=2; g.strokeRect(r.x,r.y,r.w,r.h); } if(m.enabled && m.type==='dropArea' && m.config.enabled!==false) { g.strokeStyle='#78d7ff'; g.setLineDash([4,3]); g.strokeRect(r.x+3,r.y+3,r.w-6,r.h-6); g.setLineDash([]); } });
      if (it === selected) {
        g.strokeStyle = "#5cb85c"; g.lineWidth = 1.5;
        g.strokeRect(r.x - 3, r.y - 3, r.w + 6, r.h + 6);
        if (mode === "arrange") {
          g.fillStyle = "#5cb85c";
          g.fillRect(r.x + r.w - 4, r.y + r.h - 4, 12, 12);
        }
      }
    });
    if (showCfg && mode === "arrange" && selected) drawPerim(g, selected);
    if (dropPreview) {
      var db = bodyOf(dropPreview.target);
      g.fillStyle = "rgba(95, 214, 135, 0.13)"; g.fillRect(st.x+db.x, st.y+db.y, db.w, db.h);
      g.strokeStyle = "#8cffae"; g.lineWidth = 2; g.setLineDash([7,4]);
      g.strokeRect(st.x+db.x, st.y+db.y, db.w, db.h); g.setLineDash([]);
      if (dropPreview.slot) {
        var ds = dropPreview.slot;
        g.fillStyle = "rgba(117, 232, 158, 0.22)"; g.fillRect(st.x+ds.x, st.y+ds.y, ds.w, ds.h);
        g.strokeStyle = "#b8ffd0"; g.strokeRect(st.x+ds.x, st.y+ds.y, ds.w, ds.h);
      }
      K.T(g, dropPreview.slot ? "RELEASE TO ADD" : "ADD TO LAYOUT · OUTSIDE VISIBLE SLOTS", st.x+db.x+8, st.y+db.y+16, 10, "#c6ffdb", "left", true);
    }
    if (mode === "arrange" && selected && selected.layout && visibleChild(selected)) {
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

  function toStage(p) {
    var r = canvas.getBoundingClientRect();
    return { x: p.x - r.left - stage.x, y: p.y - r.top - stage.y };
  }
  function hit(p) {
    // layout headers first (always grabbable), then topmost item, then layout bodies
    var layouts = items.filter(function (it) { return it.layout && visibleChild(it); }).sort(function (a,b) { return treeAncestors(a).length - treeAncestors(b).length; });
    for (var i = layouts.length - 1; i >= 0; i--) {
      var L = layouts[i];
      if (K.contains({ x: stage.x + L.x, y: stage.y + L.y, w: L.w, h: 24 }, p)) return L;
    }
    for (var j = items.length - 1; j >= 0; j--) {
      var it = items[j];
      if (it.layout || !visibleChild(it)) continue;
      var r = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
      if (K.contains(r, p)) return it;
    }
    for (var k = layouts.length - 1; k >= 0; k--) {
      var L2 = layouts[k];
      var rb = { x: stage.x + L2.x, y: stage.y + L2.y, w: L2.w, h: L2.h };
      if (K.contains(rb, p)) return L2;
    }
    return null;
  }
  function isDescendant(candidate, ancestor) {
    var seen = {}, current = candidate;
    while (current) {
      if (current === ancestor) return true;
      if (seen[current.id]) return true;
      seen[current.id] = true;
      current = current.parent ? byId(current.parent) : null;
    }
    return false;
  }
  function columnAt(L, p) {
    if (!L || !L.layout || (L.layout.type !== 'columns' && L.layout.type !== 'masonry' && L.layout.type !== 'stagger')) return null;
    var geom=trackGeom(L), x=p.x-stage.x;
    if (!geom) return null;
    return NCTLayout.columnIndexAt(geom.tracks,x);
  }
  // positional drop reference for order-driven layouts: the member id to
  // insert before (null = end), or undefined for slot/append layouts
  // (columns family, tabs, window). Matrix cells map to row-major member
  // order; flow/stack resolve reading order from live member rects.
  function slotRefAt(L, p, excludeId) {
    if (!L || !L.layout) return undefined;
    var t = L.layout.type;
    var mems = memsOf(L).filter(function (m) { return m.id !== excludeId; });
    if (t === "matrix") {
      var b = bodyOf(L);
      var cell = NCTLayout.matrixCellAt(L.layout, b.w, p.x - stage.x - b.x, p.y - stage.y - b.y);
      if (!cell) return null;
      var mi = Math.min(cell.index, mems.length);
      return mi >= mems.length ? null : mems[mi].id;
    }
    if (t === "flow") {
      var fr = mems.map(function (m) { return { x: m.x, y: m.y, w: m.w, h: m.h }; });
      var fi = NCTLayout.flowRefIndex(fr, p.x - stage.x, p.y - stage.y);
      return fi >= mems.length ? null : mems[fi].id;
    }
    if (t === "stack") {
      var sr = mems.map(function (m) { return { y: m.y, h: m.h }; });
      var si = NCTLayout.stackRefIndex(sr, p.y - stage.y);
      return si >= mems.length ? null : mems[si].id;
    }
    return undefined;
  }
  // insert a member before a reference member (null = end) in both the item
  // cache and the live document children order.
  function setMemberBefore(L, it, refId) {
    if (!L || !L.members) return;
    var mems = L.members.filter(function (id) { return id !== it.id; });
    var at = (refId == null || mems.indexOf(refId) < 0) ? mems.length : mems.indexOf(refId);
    mems.splice(at, 0, it.id); L.members = mems;
    var hb = currentDoc().hierarchy.boxes[L.boxId];
    if (hb) {
      var refBox = refId == null ? null : (byId(refId) || {}).boxId || null;
      var ch = hb.children.filter(function (id) { return id !== it.boxId; });
      var at2 = (refBox == null || ch.indexOf(refBox) < 0) ? ch.length : ch.indexOf(refBox);
      ch.splice(at2, 0, it.boxId); hb.children = ch;
    }
  }
  function layoutAt(p, exclude) {
    var best = null, bestDepth = -1;
    items.forEach(function (L) {
      if (!L.layout || !visibleChild(L) || (exclude && isDescendant(L, exclude))) return;
      var b = bodyOf(L), r = {x:stage.x+b.x, y:stage.y+b.y, w:b.w, h:Math.max(b.h,40)};
      if (K.contains(r,p)) {
        var depth = treeAncestors(L).length;
        if (depth >= bestDepth) { best = L; bestDepth = depth; }
      }
    });
    return best;
  }
  // nesting operates on the document: the box reparents in the hierarchy
  // first (cycle-guarded), then the item cache follows. ref positions the
  // member for order-driven layouts (member id to insert before, null end,
  // undefined append); column-family slots ride on columnSlot instead.
  function adopt(it, L, ref) {
    if (L && (!L.layout || isDescendant(L, it))) return false;
    try {
      currentDoc().hierarchy.reparent(it.boxId, L ? L.boxId : null);
    } catch { return false; }
    var old = it.parent ? byId(it.parent) : null;
    if (old && old.members) old.members = old.members.filter(function (id) { return id !== it.id; });
    if (L) detachReferences(it);
    it.parent = L ? L.id : null;
    it.tabPage = L && L.layout.type === "tabs" ? (L.layout.tab || 0) : 0;
    it._mhidden = false;
    if (L && L.members.indexOf(it.id) < 0) L.members.push(it.id);
    if (!L || !/^(columns|masonry|stagger)$/.test(L.layout.type)) it.columnSlot = null;
    if (L && ref !== undefined) setMemberBefore(L, it, ref);
    if (old) relayout(old);
    if (L) relayout(L);
    applyBaseScaffold();
    save(); refreshInspector();
    return true;
  }
  function onHandle(p) {
    return p.x >= stage.x + stage.w - 14 && p.y >= stage.y + stage.h - 14;
  }

  canvas.addEventListener("pointerdown", function (e) {
    try { canvas.setPointerCapture(e.pointerId); } catch (err) { /* synthetic events */ }
    var r = canvas.getBoundingClientRect(), p = { x: e.clientX - r.left, y: e.clientY - r.top };
    hideFontCombo();
    if (mode === "arrange") {
      var attachChip = showCfg && selected && attachmentChipAt(selected,p);
      if (attachChip) { activateAttachment(selected,attachChip); return; }
      var handle = resizeHandleAt(selected, p);
      if (handle) {
        drag = {t:"resize", it:selected, handle:handle, start:{x:selected.x,y:selected.y,w:selected.w,h:selected.h}, pointer:{x:p.x,y:p.y}};
        return;
      }
      if (onHandle(p)) { drag = { t: "stage" }; return; }
      if (showCfg && selected && (perimAction(selected, p) || matrixGutterToggle(selected, p))) { drag = null; return; }
      var it = hit(p);
      if (it && it.layout && it.layout.type === "window") {
        var cr = NCTLayout.closeRect(it);
        if (p.x >= stage.x + cr.x && p.x <= stage.x + cr.x + cr.w && p.y >= stage.y + cr.y && p.y <= stage.y + cr.y + cr.h) {
          deleteItem(it); return;
        }
      }
      if (it && it.layout && it.layout.type === "tabs") {
        var ti = NCTLayout.tabIndexAt(it, p.x - stage.x, p.y - stage.y);
        if (ti >= 0) {
          it.layout.tab = ti; selectItem(it);
          relayout(it); save(); refreshInspector(); drag = null; return;
        }
      }
      if (it) {
        selectItem(it);
        var ir = { x: stage.x + it.x, y: stage.y + it.y, w: it.w, h: it.h };
        if (p.x >= ir.x + ir.w - 4 && p.y >= ir.y + ir.h - 4) {
          drag = { t: "resize", it: it };
        } else if (it.layout) {
          var dv = dividerAt(it, p);
          if (dv) drag = { t: "divider", it: it, k: dv.k };
          else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y };
        } else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y };
      } else { selected = null; drag = null; }
      refreshInspector();
    } else if (selected || hit(p)) {
      var t = selected && K.contains({ x: stage.x + selected.x, y: stage.y + selected.y, w: selected.w, h: selected.h }, p) ? selected : hit(p);
      if (t && t.layout && t.layout.type === "tabs") {
        var ti2 = NCTLayout.tabIndexAt(t, p.x - stage.x, p.y - stage.y);
        if (ti2 >= 0) { t.layout.tab = ti2; selectItem(t); relayout(t); save(); refreshInspector(); }
        drag = null; return;
      }
      if (t) { selectItem(t); drag = {t:"use",it:t,start:p,moved:false}; if (t.ctl && t.ctl.down) { t.ctl.down({ x: stage.x + t.x, y: stage.y + t.y, w: t.w, h: t.h }, p); } refreshInspector(); }
    }
  });
  canvas.addEventListener("pointermove", function (e) {
    var r = canvas.getBoundingClientRect(), p = { x: e.clientX - r.left, y: e.clientY - r.top };
    if (!drag) {
      if (mode !== "arrange") { canvas.style.cursor = ""; return; }
      var hov = showCfg && selected && attachmentChipAt(selected,p) ? "pointer" : resizeCursor(resizeHandleAt(selected, p));
      for (var hi = 0; hi < items.length; hi++) {
        if (!hov && items[hi].layout && dividerAt(items[hi], p)) { hov = "ew-resize"; break; }
      }
      if (!hov && showCfg && selected && perimChipAt(selected, p)) hov = "pointer";
      if (!hov && showCfg && selected && selected.layout && selected.layout.type === "matrix" && matrixGutterAt(selected, p)) hov = "pointer";
      canvas.style.cursor = hov;
      return;
    }
    if (drag.t === "divider") { dragDivider(drag, p); return; }
    if (drag.t === "stage") {
      stage.w = Math.max(320, sn(p.x - stage.x)); stage.h = Math.max(240, sn(p.y - stage.y)); applyBaseScaffold(); fit(); save();
    } else if (drag.t === "move") {
      var nx = Math.max(0, sn(p.x - stage.x - drag.dx));
      var ny = Math.max(0, sn(p.y - stage.y - drag.dy));
      if (nx !== drag.it.x || ny !== drag.it.y) drag.moved = true;
      if (drag.it.layout) carryMembers(drag.it, nx - drag.it.x, ny - drag.it.y);
      drag.it.x = nx; drag.it.y = ny;
      NCTModules.writeData(items,dataStore,drag.it,nx,'x'); NCTModules.writeData(items,dataStore,drag.it,ny,'y');
      NCTAttachments.updateOffsets(items,drag.it);
      resolveAttachments();
      dropPreview = drag.moved ? previewDrop(p, drag.it, null) : null;
      save(); refreshInspector();
    } else if (drag.t === "resize") {
      var ri = drag.it, rp = ri.layout;
      if (!rp || !drag.handle) {
        ri.w = Math.max(60, sn(p.x - stage.x - ri.x));
        ri.h = Math.max(40, sn(p.y - stage.y - ri.y));
        if (ri.parent) { var PL = byId(ri.parent); if (PL) relayout(PL); }
      } else {
        var original = drag.start, dx = p.x - drag.pointer.x, dy = p.y - drag.pointer.y, h = drag.handle;
        var bounds = NCTLayout.resizedRect(original, h, dx, dy, sn), right = original.x + original.w;
        var oldX = ri.x, oldY = ri.y;
        ri.x = bounds.x; ri.y = bounds.y; ri.w = bounds.w; ri.h = bounds.h;
        carryMembers(ri, ri.x - oldX, ri.y - oldY);
        if (h.indexOf("n") >= 0 || h.indexOf("s") >= 0) rp.fixed = true;
        if (rp.type === "matrix" && rp.mode === "fixed") {
          var cell = Math.max(8, Math.round(rp.cell) || 72);
          if (h.indexOf("e") >= 0 || h.indexOf("w") >= 0) {
            rp.columns = Math.max(1, Math.min(12, Math.round((ri.w - 16 + (rp.gutter || 0)) / (cell + (rp.gutter || 0)))));
            ri.w = Math.max(60, 16 + rp.columns * cell + (rp.gutter || 0) * (rp.columns - 1));
            if (h.indexOf("w") >= 0) ri.x = right - ri.w;
          }
        }
        relayout(ri);
      }
      save(); refreshInspector();
    } else if (drag.t === "use") {
      if (drag.start && Math.hypot(p.x-drag.start.x,p.y-drag.start.y)>6) drag.moved=true;
      if (drag.it.ctl && drag.it.ctl.move) drag.it.ctl.move({ x: stage.x + drag.it.x, y: stage.y + drag.it.y, w: drag.it.w, h: drag.it.h }, p);
    }
  });
  window.addEventListener("pointerup", function (e) {
    if (drag && drag.t === "use" && mode === "play") {
      var bounds=canvas.getBoundingClientRect(), point={x:e.clientX-bounds.left,y:e.clientY-bounds.top};
      var destination=hit(point);
      if (drag.moved && destination && destination!==drag.it && NCTModules.accepts(destination,drag.it)) {
        canvas.dispatchEvent(new CustomEvent("nct-drop",{detail:{source:drag.it.id,target:destination.id,kind:drag.it.kind}}));
      } else if (!drag.moved && destination===drag.it) { NCTModules.activate(drag.it,items); items.forEach(function(obj){NCTModules.writeData(items,dataStore,obj,!obj.hidden,'visible');}); save(); refreshInspector(); }
    }
    if (drag && drag.t === "move" && drag.moved && mode === "arrange") {
      var r = canvas.getBoundingClientRect();
      var p = { x: (e.clientX || 0) - r.left, y: (e.clientY || 0) - r.top };
      var L = layoutAt(p, drag.it);
      if (L && L.id !== drag.it.parent) {
        // cross-box drop: the subnode under the pointer selects the slot —
        // a retained column for the column family, a member position for
        // order-driven layouts. Nested layout boxes drop the same way.
        // A gutter (null) clears the slot exactly like the columns update.
        var col = columnAt(L,p);
        if (L.layout.type === 'columns' || L.layout.type === 'masonry' || L.layout.type === 'stagger') drag.it.columnSlot = col;
        adopt(drag.it, L, slotRefAt(L, p, drag.it.id));
      }
      else if (L && L.id === drag.it.parent) {
        var col2 = columnAt(L,p);
        if (col2 !== null) { drag.it.columnSlot=col2; relayout(L); save(); refreshInspector(); }
        else {
          var ref2 = slotRefAt(L, p, drag.it.id);
          if (ref2 !== undefined) setMemberBefore(L, drag.it, ref2);
          relayout(L); save(); refreshInspector();
        }
      }
      else if (!L && drag.it.parent) adopt(drag.it, null);
      else if (drag.it.parent) { var PL = byId(drag.it.parent); if (PL) { relayout(PL); save(); refreshInspector(); } }
    }
    if (drag && (drag.t === "move" || drag.t === "resize") && currentCanvas() && currentCanvas().baseLayoutScaffold) { applyBaseScaffold(); save(); refreshInspector(); }
    if (drag && drag.t === "divider") { save(); refreshInspector(); }
    drag = null; dropPreview = null; document.getElementById("ghost").style.display = "none";
  });

  // palette: click to place, drag with ghost to drop.
  // Each card shows a thumbnail preview rendered by the control's own draw().
  var pal = document.getElementById("pal"), ghost = document.getElementById("ghost"), gKind = null, gDown = null;
  var lastGroup = "";
  var TW = 164; // card content width in css px
  function thumbH(d) { return Math.max(44, Math.min(96, Math.round(TW * d.dh / d.dw))); }
  function drawLayoutThumb(c, r, layout) {
    var t = (layout && layout.type) || "flow";
    c.setLineDash([4, 3]);
    c.strokeStyle = "rgba(92,184,92,0.6)"; c.lineWidth = 1;
    c.strokeRect(r.x + .5, r.y + .5, r.w - 1, r.h - 1);
    c.setLineDash([]);
    var bx = r.x + 5, by = r.y + 5, bw = r.w - 10, bh = r.h - 10;
    function block(x, y, w, h) { c.fillStyle = "rgba(92,184,92,0.55)"; c.fillRect(bx + x * bw, by + y * bh, w * bw, h * bh); }
    var i, j;
    if (t === "columns") { for (i = 0; i < 3; i++) block(i / 3 + 0.02, 0, 0.29, 1); }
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
      if (d.make) d.make().draw(c, r);
      else drawLayoutThumb(c, r, d.layout);
    } catch (e) { /* leave the well background */ }
  }
  KINDS.forEach(function (d) {
    var grp = d.group || "CONTROL PALETTE";
    if (grp !== lastGroup) {
      var hh = document.createElement("h2"); hh.textContent = grp; pal.appendChild(hh); lastGroup = grp;
    }
    var el = document.createElement("div");
    el.className = "card"; el.innerHTML = "<b></b><canvas class=\"thumb\"></canvas><span></span>";
    el.querySelector("b").textContent = d.label;
    drawThumb(el.querySelector("canvas"), d);
    el.querySelector("span").textContent = d.dw + "×" + d.dh;
    el.addEventListener("pointerdown", function (e) { gKind = d.kind; gDown = { x: e.clientX, y: e.clientY }; });
    pal.appendChild(el);
  });
  // re-render once webfonts arrive so thumb labels use the real typefaces
  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(function () {
      var cards = pal.querySelectorAll(".card");
      Array.prototype.forEach.call(cards, function (card, i) {
        if (KINDS[i]) drawThumb(card.querySelector("canvas"), KINDS[i]);
      });
    });
  }
  window.addEventListener("pointermove", function (e) {
    if (!gKind || !gDown) return;
    if (Math.hypot(e.clientX - gDown.x, e.clientY - gDown.y) < 6) return;
    var d = KINDS.filter(function (k) { return k.kind === gKind; })[0];
    ghost.style.display = "block";
    ghost.style.width = d.dw + "px"; ghost.style.height = d.dh + "px";
    ghost.style.left = (e.clientX - d.dw / 2) + "px"; ghost.style.top = (e.clientY - 20) + "px";
    var bounds = canvas.getBoundingClientRect();
    dropPreview = e.clientX >= bounds.left && e.clientX <= bounds.right && e.clientY >= bounds.top && e.clientY <= bounds.bottom
      ? previewDrop({x:e.clientX-bounds.left,y:e.clientY-bounds.top}, null, d) : null;
  });
  window.addEventListener("pointerup", function (e) {
    if (gKind && ghost.style.display === "block") {
      var r = canvas.getBoundingClientRect();
      if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) {
        var s = toStage({ x: e.clientX, y: e.clientY });
        var d2 = KINDS.filter(function (k) { return k.kind === gKind; })[0];
        var it2 = place(gKind, Math.max(0, s.x - d2.dw / 2), Math.max(0, s.y - 20), d2.dw, d2.dh);
        if (it2) {
          var pt2 = { x: e.clientX - r.left, y: e.clientY - r.top };
          var L2 = layoutAt(pt2, it2);
          if (L2) {
            var colP = columnAt(L2, pt2);
            if (L2.layout.type === 'columns' || L2.layout.type === 'masonry' || L2.layout.type === 'stagger') it2.columnSlot = colP;
            adopt(it2, L2, slotRefAt(L2, pt2, it2.id));
          }
        }
      }
    }
    gKind = null; gDown = null; dropPreview = null; ghost.style.display = "none";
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
    if (fontComboIt && fontComboIt !== selected) hideFontCombo();
    var sections = [{ id: "scene", title: "SCENE", summary: presetLabel(), build: buildSceneBody }];
    var accOpts = { orientation: "vertical", openMode: "multiple", onToggle: refreshInspector };
    if (!selected) {
      renderAccordion(insp, sections, accOpts);
      var hm = document.createElement("div"); hm.className = "hint";
      hm.innerHTML = "Arrange: drag controls to move, corner to resize, stage handle to grow the window.<br><br>Play: use the controls for real.<br><br>Click a palette card to place.";
      insp.appendChild(hm);
      return;
    }
    var it = selected, p = it.layout || null;
    function numRow(host, labelText, min, max, get, set) {
      var lab = document.createElement("label");
      lab.innerHTML = "<span style='width:44px'>" + labelText + "</span>";
      var nm = document.createElement("input");
      nm.type = "number"; nm.value = Math.round(get());
      var rg = makeSlider(min, max, get(), function (v) { set(Math.round(v)); nm.value = Math.round(get()); save(); refreshInspector(); });
      nm.addEventListener("change", function () { set(Math.max(min, +nm.value || min)); rg._set(get()); save(); refreshInspector(); });
      lab.appendChild(rg); lab.appendChild(nm); host.appendChild(lab);
    }
    sections.push({ id: "identity", title: "IDENTITY", summary: it.label, build: function (body) {
      var ttl = document.createElement("div");
      ttl.style.cssText = "font-weight:700;margin-bottom:4px"; ttl.textContent = it.label;
      body.appendChild(ttl);
    }});
    sections.push({ id: "geometry", title: "GEOMETRY",
      summary: Math.round(it.x) + "," + Math.round(it.y) + " " + Math.round(it.w) + "×" + Math.round(it.h),
      build: function (body) {
        if (p) {
          numRow(body, "X", 0, 1200, function () { return it.x; }, function (v) { var d = v - it.x; it.x = v; carryMembers(it,d,0); NCTAttachments.updateOffsets(items,it); resolveAttachments(); });
          numRow(body, "Y", 0, 900, function () { return it.y; }, function (v) { var d = v - it.y; it.y = v; carryMembers(it,0,d); NCTAttachments.updateOffsets(items,it); resolveAttachments(); });
          numRow(body, "W", 120, 1200, function () { return it.w; }, function (v) {
            if (it.layout && it.layout.type === "matrix" && it.layout.mode === "fixed") matrixSetCols(it, Math.round((v - 16 + (it.layout.gutter || 0)) / (Math.max(8, Math.round(it.layout.cell) || 72) + (it.layout.gutter || 0))));
            else { it.w = v; relayout(it); }
          });
          if (p.fixed) numRow(body, "H", 80, 1200, function () { return it.h; }, function (v) { it.h = v; relayout(it); });
        } else {
          [["x", 0, 1200], ["y", 0, 900], ["w", 60, 700], ["h", 40, 500]].forEach(function ([k, mn, mx]) {
            var max = k === "x" ? stage.w : k === "y" ? stage.h : mx;
            numRow(body, k.toUpperCase(), mn, max, function () { return it[k]; }, function (v) {
              it[k] = v; NCTModules.writeData(items,dataStore,it,v,k); NCTAttachments.updateOffsets(items,it); resolveAttachments(); if (it.parent) { var PL = byId(it.parent); if (PL) relayout(PL); }
            });
          });
        }
      }});
    sections.push({id:"modules",title:"MODULE ATTACHMENTS",summary:(it.modules||[]).length+" attached",build:function(body){
      if (it.template) { var info=document.createElement("div");info.className="hint";info.textContent="Template: "+it.template.definition+(it.template.feature ? " · "+it.template.feature.status : "") + (!NCTTemplateDefinitions[it.template.definition] ? " · unknown definition" : it.template.version !== NCTTemplateDefinitions[it.template.definition].version ? " · unsupported version" : "");body.appendChild(info); }
      (it.modules||[]).forEach(function(m){
        var box=document.createElement("div");box.style.cssText="border-top:1px solid #333;padding:6px 0";
        var label=document.createElement("strong"); label.textContent=(NCTModules.definitions[m.type]||{label:m.type}).label;box.appendChild(label);
        var enabled=document.createElement("input");enabled.type="checkbox";enabled.checked=m.enabled;enabled.setAttribute("aria-label","Enable "+m.type);
        enabled.addEventListener("change",function(){
          if (enabled.checked && m.type==='textBinding' && m.config.source) {
            var error=NCTModules.connectText(items,it,m,m.config.source);
            if(error){enabled.checked=false;window.alert(error);return;}
          }
          if (enabled.checked && m.type==='dataBinding' && m.config.field && (it.modules||[]).some(function(other){return other!==m && other.enabled && ((other.type==='dataBinding' && other.config.field) || (other.type==='textBinding' && other.config.source));})) { enabled.checked=false; window.alert('Text already has an active binding'); return; }
          m.enabled=enabled.checked; if(m.enabled && m.type==='dataBinding' && m.config.field && dataStore.has(m.config.field)) NCTModules.syncData(items,dataStore,m.config.field); if(m.enabled && m.type==='textBinding') NCTModules.propagateText(items,it.id); save();refreshInspector();
        });box.appendChild(enabled);
        if (m.type==='style') ['fill','stroke'].forEach(function(key){var row=document.createElement('label');row.textContent=key;var input=document.createElement('input');input.type='color';input.value=m.config[key];input.setAttribute('aria-label',key+' color');input.addEventListener('input',function(){m.config[key]=input.value;save();});row.appendChild(input);box.appendChild(row);});
        if (m.type==='dropArea') {var input=document.createElement('input');input.type='text';input.value=m.config.accepts;input.placeholder='* or control kind';input.setAttribute('aria-label','Accepted control kind');input.addEventListener('change',function(){m.config.accepts=input.value.trim()||'*';save();});box.appendChild(input);}
        if (m.type==='dataBinding') {
          var field=document.createElement('input');field.type='text';field.placeholder='Field name';field.value=m.config.field || '';field.setAttribute('aria-label','Data field name');
          var property=document.createElement('select');property.setAttribute('aria-label','Bound property');
          var properties=NCTModules.properties(it);
          Object.keys(properties).forEach(function(key){var o=document.createElement('option');o.value=key;o.textContent=key+' ('+properties[key].type+')';o.selected=key===(m.config.property||'text');property.appendChild(o);});
          var direction=document.createElement('select');direction.setAttribute('aria-label','Data binding direction');
          [['two-way','Two-way'],['one-way','Data to control']].forEach(function(pair){var o=document.createElement('option');o.value=pair[0];o.textContent=pair[1];o.selected=(m.config.direction||'two-way')===pair[0];direction.appendChild(o);});
          var note=document.createElement('div');note.className='hint';
          function updateBinding(){
            var key=field.value.trim(), prop=properties[property.value];
            if(key==='__proto__'){note.textContent='Invalid field name';return;}
            if (!key) {m.config.field='';save();refreshInspector();return;}
            if ((it.modules||[]).some(function(other){return other!==m && other.enabled && ((other.type==='textBinding' && other.config.source && property.value==='text') || (other.type==='dataBinding' && other.config.field && (other.config.property||'text')===property.value));})) {note.textContent='Property already has an active binding';return;}
            var proposed={config:{field:key,property:property.value,direction:direction.value}};
            var error=NCTModules.dataBindingError(it,proposed,dataStore);
            if(error){note.textContent=error;return;}
            m.config.field=key;m.config.property=property.value;m.config.direction=direction.value;
            if(!dataStore.has(key)) dataStore.set(key,prop.get());
            NCTModules.syncData(items,dataStore,key);save();refreshInspector();
          }
          field.addEventListener('change',updateBinding);direction.addEventListener('change',updateBinding);property.addEventListener('change',updateBinding);
          note.textContent=m.config.field ? NCTModules.dataBindingError(it,m,dataStore) : 'Enter a field name';
          box.appendChild(property);box.appendChild(field);box.appendChild(direction);box.appendChild(note);
        }
        if (m.type==='textBinding') {
          var binding=document.createElement('select');binding.setAttribute('aria-label','Text binding source');
          var none=document.createElement('option');none.value='';none.textContent='Choose text source';binding.appendChild(none);
          items.filter(function(t){return t!==it && t.ctl && t.ctl.kind==='text';}).forEach(function(t){var o=document.createElement('option');o.value=String(t.id);o.textContent=t.label+' #'+t.id;o.selected=t.id===m.config.source;binding.appendChild(o);});
          var diagnostic=document.createElement('div');diagnostic.className='hint';diagnostic.textContent=NCTModules.validate(m,items);
          binding.addEventListener('change',function(){if(!binding.value){m.config.source=null;save();refreshInspector();return;} var err=NCTModules.connectText(items,it,m,Number(binding.value));if(err){diagnostic.textContent=err;return;} NCTModules.propagateText(items,it.id);save();refreshInspector();});
          box.appendChild(binding);box.appendChild(diagnostic);
        }
        if (m.type==='activate') {var sel=document.createElement('select');sel.setAttribute('aria-label','Activation target');var empty=document.createElement('option');empty.value='';empty.textContent='Choose target';sel.appendChild(empty);items.filter(function(t){return t!==it;}).forEach(function(t){var o=document.createElement('option');o.value=String(t.id);o.textContent=t.label+' #'+t.id;o.selected=t.id===m.config.target;sel.appendChild(o);});sel.addEventListener('change',function(){m.config.target=sel.value?Number(sel.value):null;save();refreshInspector();});box.appendChild(sel);var note=document.createElement('div');note.className='hint';note.textContent=NCTModules.validate(m,items)||'Activate → toggle target visibility';box.appendChild(note);}
        var remove=document.createElement('button');remove.textContent='Remove module';remove.addEventListener('click',function(){it.modules=it.modules.filter(function(a){return a!==m;});save();refreshInspector();});box.appendChild(remove);body.appendChild(box);
      });
    }});
    if (NCTAttachments.eligible(it)) sections.push({ id:"attachments", title:"EDGE ATTACHMENTS",
      summary:(it.attachments || []).length + " linked",
      build:function(body) {
        (it.attachments || []).forEach(function(link) {
          var target=byId(link.target), row=document.createElement("div");
          row.style.cssText="display:flex;align-items:center;gap:4px;margin:4px 0;flex-wrap:wrap";
          var text=document.createElement("span");
          text.textContent=link.edge + " → " + (target ? target.label : "Missing") + "." + link.target_edge;
          row.appendChild(text);
          var offset=document.createElement("input"); offset.type="number"; offset.value=link.offset;
          offset.style.cssText="width:56px"; offset.setAttribute("aria-label","Attachment offset");
          offset.addEventListener("change",function() { if (Number.isFinite(Number(offset.value))) { link.offset=Number(offset.value); resolveAttachments(); save(); refreshInspector(); } });
          row.appendChild(offset);
          var remove=document.createElement("button"); remove.textContent="Detach";
          remove.addEventListener("click",function() { it.attachments=it.attachments.filter(function(a){return a!==link;}); save(); refreshInspector(); });
          row.appendChild(remove); body.appendChild(row);
        });
        var choices=items.filter(function(other){return other !== it && NCTAttachments.eligible(other);});
        if (!choices.length) { var hint=document.createElement("div"); hint.className="hint"; hint.textContent="Add another independent object to attach an edge."; body.appendChild(hint); return; }
        var edge=document.createElement("select"), target=document.createElement("select"), targetEdge=document.createElement("select");
        function options(select, values) { values.forEach(function(pair){var option=document.createElement("option");option.value=pair[0];option.textContent=pair[1];select.appendChild(option);}); }
        options(edge,[["top","Top"],["bottom","Bottom"],["left","Left"],["right","Right"]]);
        options(target,choices.map(function(other){return [String(other.id),other.label+" #"+other.id];}));
        function updateEdges() { targetEdge.replaceChildren(); var isX=edge.value==="left"||edge.value==="right"; options(targetEdge,isX?[["left","Left"],["right","Right"]]:[["top","Top"],["bottom","Bottom"]]); }
        edge.addEventListener("change",updateEdges); updateEdges();
        edge.setAttribute("aria-label","Object edge"); target.setAttribute("aria-label","Target object"); targetEdge.setAttribute("aria-label","Target edge");
        body.appendChild(edge); body.appendChild(target); body.appendChild(targetEdge);
        var add=document.createElement("button"); add.textContent="Attach edge";
        var error=document.createElement("div"); error.className="hint";
        add.addEventListener("click",function(){
          var destination=byId(Number(target.value)); if (!destination) return;
          var link={edge:edge.value,target:destination.id,target_edge:targetEdge.value,offset:NCTAttachments.value(it,edge.value)-NCTAttachments.value(destination,targetEdge.value)};
          var response=NCTAttachments.attach(items,it,link);
          if (!response.ok) { error.textContent=response.error; return; }
          resolveAttachments(); save(); refreshInspector();
        });
        body.appendChild(add); body.appendChild(error);
      }});
    if (p) sections.push({ id: "layout", title: "LAYOUT",
      summary: layoutSummary(it) + (p.fixed ? " · fixed" : " · auto"),
      build: function (body) {
        var sm = document.createElement("div"); sm.className = "hint";
        sm.textContent = layoutSummary(it) + (p.fixed ? " · fixed height" : " · auto height");
        body.appendChild(sm);
        var labM = document.createElement("label");
        labM.innerHTML = "<span style='width:44px'>Mode</span>";
        var segM = document.createElement("div"); segM.style.cssText = "display:flex;flex:1;gap:2px";
        var modeOpts = p.type === "matrix" ? [["scale", "Scale"], ["fixed", "Fixed"]] : [["stack", "Stack"], ["slots", "Slots"]];
        var modeCur = p.type === "matrix" ? (p.mode || "scale") : (p.mode || "stack");
        modeOpts.forEach(function (a) {
          var b = document.createElement("button");
          b.textContent = a[1]; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (modeCur === a[0] ? "background:#5cb85c;color:#fff;" : "");
          b.addEventListener("click", function () {
            if (p.type === "matrix") {
              p.mode = a[0];
              if (a[0] === "fixed") matrixSnap(it);
              relayout(it); save(); refreshInspector();
            } else {
              p.mode = a[0];
              if (a[0] === "slots") { p.fixed = true; if (p.fit === undefined) p.fit = true; }
              else { p.fixed = false; }
              if (p.type === "columns") NCTLayout.syncWeights(p);
              relayout(it); save(); refreshInspector();
            }
          });
          segM.appendChild(b);
        });
        labM.appendChild(segM); body.appendChild(labM);
        var labS = document.createElement("label");
        labS.innerHTML = "<span style='width:44px'>Size</span>";
        var segS = document.createElement("div"); segS.style.cssText = "display:flex;flex:1;gap:2px";
        [["auto", "Auto"], ["fixed", "Fixed"]].forEach(function (a) {
          var b2 = document.createElement("button");
          var isF = a[0] === "fixed";
          b2.textContent = a[1]; b2.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (!!p.fixed === isF ? "background:#5cb85c;color:#fff;" : "");
          b2.addEventListener("click", function () { p.fixed = isF; relayout(it); save(); refreshInspector(); });
          segS.appendChild(b2);
        });
        labS.appendChild(segS); body.appendChild(labS);
        if ((p.mode || "stack") === "slots") {
          var labF = document.createElement("label");
          labF.innerHTML = "<span style='width:44px'>Fit</span>";
          var segF = document.createElement("div"); segF.style.cssText = "display:flex;flex:1;gap:2px";
          [["fit", "Fit"], ["free", "Free"]].forEach(function (a) {
            var b3 = document.createElement("button");
            var isFit = a[0] === "fit";
            b3.textContent = a[1]; b3.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + ((p.fit !== false) === isFit ? "background:#5cb85c;color:#fff;" : "");
            b3.addEventListener("click", function () { p.fit = isFit; relayout(it); save(); refreshInspector(); });
            segF.appendChild(b3);
          });
          labF.appendChild(segF); body.appendChild(labF);
        }
        if (p.type === "window") {
          var labT = document.createElement("label");
          labT.innerHTML = "<span style='width:44px'>Title</span>";
          var txT = document.createElement("input");
          txT.type = "text"; txT.value = it.label;
          txT.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#e8e8e8;padding:4px 6px;font-size:12px";
          txT.addEventListener("change", function () { it.label = txT.value || it.label; save(); refreshInspector(); });
          labT.appendChild(txT); body.appendChild(labT);
        }
        if (p.type === "tabs") {
          var labTabs = document.createElement("label");
          labTabs.innerHTML = "<span style='width:44px'>Tabs</span>";
          var txTabs = document.createElement("input");
          txTabs.type = "text"; txTabs.value = p.tabs.join(", ");
          txTabs.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#e8e8e8;padding:4px 6px;font-size:12px";
          txTabs.addEventListener("change", function () {
            p.tabs = txTabs.value.split(",").map(function (s) { return s.trim().slice(0, 12); }).filter(Boolean).slice(0, 8);
            if (!p.tabs.length) p.tabs = ["A"];
            p.tab = Math.min(p.tab || 0, p.tabs.length - 1);
            relayout(it); save(); refreshInspector();
          });
          labTabs.appendChild(txTabs); body.appendChild(labTabs);
        }
        if (p.type === "matrix") {
          numRow(body, "Cols", 1, 12, function () { return p.columns; }, function (v) { matrixSetCols(it, v); save(); refreshInspector(); });
          numRow(body, "Rows", 1, 12, function () { return p.rows; }, function (v) { matrixSetRows(it, v); save(); refreshInspector(); });
          if (p.mode === "fixed") numRow(body, "Cell", 16, 256, function () { return Math.max(8, Math.round(p.cell) || 72); }, function (v) { p.cell = Math.max(8, Math.round(v) || 72); matrixSnap(it); relayout(it); save(); refreshInspector(); });
        } else if (p.columns !== undefined && p.type !== "window" && p.type !== "stack") numRow(body, "Cols", 1, 6, function () { return p.columns; }, function (v) { p.columns = v; NCTLayout.syncWeights(p); relayout(it); });
        if (p.type !== "window" && p.type !== "stack") numRow(body, "Gutter", 0, 32, function () { return p.gutter || 0; }, function (v) { p.gutter = v; if (p.type === "matrix" && p.mode === "fixed") matrixSnap(it); relayout(it); });
        numRow(body, "Gap", 0, 32, function () { return p.gap || 0; }, function (v) { p.gap = v; if (p.type === "matrix" && p.mode === "fixed") matrixSnap(it); relayout(it); });
        if (p.type === "matrix" && p.unions && p.unions.length) {
          var clr = document.createElement("button");
          clr.textContent = "Clear unions (" + p.unions.length + ")";
          clr.addEventListener("click", function () { p.unions = []; relayout(it); save(); refreshInspector(); });
          body.appendChild(clr);
        }
        if (p.type === "flow" || p.type === "tabs") {
          var lab = document.createElement("label");
          lab.innerHTML = "<span style='width:44px'>Align</span>";
          var seg = document.createElement("div"); seg.style.cssText = "display:flex;flex:1;gap:2px";
          ["left", "center", "right"].forEach(function (a) {
            var b = document.createElement("button");
            b.textContent = a; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (p.align === a ? "background:#5cb85c;color:#fff;" : "");
            b.addEventListener("click", function () { p.align = a; relayout(it); save(); refreshInspector(); });
            seg.appendChild(b);
          });
          lab.appendChild(seg); body.appendChild(lab);
        }
      }});
    if (!p && it.ctl && (it.ctl.kind === "text" || it.ctl.kind === "image")) sections.push({ id: "style", title: "STYLE",
      summary: it.ctl.kind === "text" ? "Text" : it.ctl.aspect,
      build: function (body) {
        if (it.ctl.kind === "text") {
          var lab = document.createElement("label");
          lab.innerHTML = "<span style='width:44px'>Text</span>";
          var tx = document.createElement("input");
          tx.type = "text"; tx.value = it.ctl.text;
          tx.readOnly = (it.modules||[]).some(function(m){return m.enabled && ((m.type==='textBinding' && m.config.source) || (m.type==='dataBinding' && m.config.field && m.config.direction==='one-way'));});
          if(tx.readOnly) tx.title='Text is controlled by a one-way binding.';
          tx.style.cssText = "flex:1;min-width:0;background:#0f0f10;border:1px solid #000;border-radius:3px;color:#c8cacc;padding:4px 6px;font-size:12px";
          tx.addEventListener("change", function () { it.ctl.text = tx.value; NCTModules.writeData(items,dataStore,it,tx.value); NCTModules.propagateText(items,it.id); save(); });
          lab.appendChild(tx); body.appendChild(lab);
        }
        if (it.ctl.kind === "image") {
          var lab2 = document.createElement("label");
          lab2.innerHTML = "<span style='width:44px'>Ratio</span>";
          var seg2 = document.createElement("div"); seg2.style.cssText = "display:flex;flex:1;gap:2px";
          ["16:9", "4:3", "1:1"].forEach(function (a) {
            var b = document.createElement("button");
            b.textContent = a; b.style.cssText = "flex:1;padding:4px 0;font-size:10px;" + (it.ctl.aspect === a ? "background:#5cb85c;color:#fff;" : "");
            b.addEventListener("click", function () {
              it.ctl.aspect = a;
              it.h = Math.max(40, Math.round(it.w / { "16:9": 16 / 9, "4:3": 4 / 3, "1:1": 1 }[a]));
              save(); refreshInspector();
            });
            seg2.appendChild(b);
          });
          lab2.appendChild(seg2); body.appendChild(lab2);
        }
      }});
    renderAccordion(insp, sections, accOpts);
    var btns = [];
    if (!it.layout) {
      if (it.kind === 'emptybox') {
        var choose=document.createElement('select');choose.setAttribute('aria-label','Component for layout box');
        KINDS.filter(function(d){return d.make && !d.template;}).forEach(function(d){var o=document.createElement('option');o.value=d.kind;o.textContent=d.label;choose.appendChild(o);});
        insp.appendChild(choose);
        var attach=document.createElement('button');attach.textContent='Attach component';attach.addEventListener('click',function(){var def=kindOf(choose.value);if(!def)return;
          var doc=currentDoc(), cid='component-'+it.boxId;
          if (!doc.components[cid]) doc.components[cid]={id:cid};
          doc.components[cid].kind=def.kind; doc.components[cid].label=def.label;
          try { doc.attach(it.boxId,cid); } catch { /* already attached */ }
          it.kind=def.kind;it.label=def.label;it.ctl=def.make();it.componentId=cid;syncRecordFromItem(it);save();refreshInspector();});insp.appendChild(attach);
      } else {
        btns.push(['Detach component',function(){
          var doc=currentDoc();
          syncRecordFromItem(it);
          var oldCtl=it.ctl, oldKind=it.kind, oldLabel=it.label, oldModules=it.modules, componentId=it.componentId;
          try { doc.hierarchy.detach(it.boxId); } catch { /* already detached */ }
          var detached=place(oldKind,it.x+24,it.y+24,it.w,it.h,true,{componentId:componentId});
          detached.ctl=oldCtl;detached.label=oldLabel;detached.modules=oldModules;detached.componentId=componentId;
          syncRecordFromItem(detached);
          items.forEach(function(owner){(owner.modules||[]).forEach(function(m){if(m.type==='activate' && m.config.target===it.id)m.config.target=detached.id; if(m.type==='textBinding' && m.config.source===it.id)m.config.source=detached.id;});});
          it.kind='emptybox';it.label='Empty Layout Box';it.ctl=null;it.componentId=null;it.modules=[];selectItem(it);save();refreshInspector();
        }]);
      }
    }
    if (!it.layout) {
      var candidates=items.filter(function(other){return other!==it && !other.layout && !!other.componentId;});
      if (candidates.length) {
        var existing=document.createElement('select');existing.setAttribute('aria-label','Existing component for layout box');
        candidates.forEach(function(other){var option=document.createElement('option');option.value=String(other.id);option.textContent=other.label+' #'+other.id;existing.appendChild(option);});
        insp.appendChild(existing);
        var move=document.createElement('button');move.textContent=it.componentId ? 'Replace with existing component' : 'Attach existing component';
        move.addEventListener('click',function(){var source=byId(Number(existing.value));if(!source)return;
          // component transfer updates the document directly: the source
          // component moves onto this box, the displaced one (if any) moves
          // back. Runtime carriers (modules/template/hidden) travel along.
          var doc=currentDoc();
          syncRecordFromItem(source); syncRecordFromItem(it);
          var res=doc.moveComponent(source.boxId,it.boxId);
          var tmpM=source.modules, tmpT=source.template, tmpH=source.hidden;
          source.modules=it.modules; source.template=it.template; source.hidden=it.hidden;
          it.modules=tmpM; it.template=tmpT; it.hidden=tmpH;
          if (res.moved) { it.componentId=res.moved; applyRecordToItem(it,doc.components[res.moved]); }
          else { it.componentId=null; it.kind='emptybox'; it.label='Empty Layout Box'; it.ctl=null; }
          if (res.displaced) { source.componentId=res.displaced; applyRecordToItem(source,doc.components[res.displaced]); }
          else { source.componentId=null; source.kind='emptybox'; source.label='Empty Layout Box'; source.ctl=null; }
          items.forEach(function(owner){(owner.modules||[]).forEach(function(m){if(!m.config) return;
            ['target','source'].forEach(function(k){
              if(m.config[k]===source.id)m.config[k]=it.id;
              else if(res.displaced && m.config[k]===it.id)m.config[k]=source.id;
            });});});
          selectItem(it);save();refreshInspector();});
        insp.appendChild(move);
        if(it.componentId){var explanation=document.createElement('div');explanation.className='hint';explanation.textContent='The current component moves to the selected component’s box.';insp.appendChild(explanation);}
      }
    }
    if (it.parent) btns.push(["Release from layout", function () { adopt(it, null); }]);
    btns.push(["Duplicate", function () {
      var c = place(it.kind, it.x + 16, it.y + 16, it.w, it.h, false,
        { text: it.ctl && it.ctl.text, aspect: it.ctl && it.ctl.aspect,
          font: it.ctl && it.ctl.font, fontSize: it.ctl && it.ctl.fontSize,
          opts: it.ctl && it.ctl.options, rows: it.ctl && it.ctl.rows, steps: it.ctl && it.ctl.steps,
          min: it.ctl && it.ctl.min, max: it.ctl && it.ctl.max });
      if (it.parent) { var L = byId(it.parent); if (L && L.members) adopt(c, L); }
    }],
      ["Delete", function () { deleteItem(it); }],
      ["Front", function () { items.splice(items.indexOf(it), 1); items.push(it); save(); }]);
    if (p) btns.push(["Release all", function () {
      memsOf(it).forEach(function (m) { m.parent = null; m._mhidden = false;
        try { currentDoc().hierarchy.reparent(m.boxId, null); } catch { /* already top-level */ } });
      it.members = []; relayout(it); save(); refreshInspector();
    }]);
    btns.forEach(function ([t, fn]) {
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
    hideFontCombo();
  }
  document.getElementById("mArrange").addEventListener("click", function () { setMode("arrange"); });
  document.getElementById("mPlay").addEventListener("click", function () { setMode("play"); });
  function setCfg(on) {
    showCfg = on;
    document.getElementById("cfgHide").classList.toggle("on", !on);
    document.getElementById("cfgShow").classList.toggle("on", on);
    if (!on) hideFontCombo();
  }
  document.getElementById("cfgHide").addEventListener("click", function () { setCfg(false); });
  document.getElementById("cfgShow").addEventListener("click", function () { setCfg(true); });
  var PRESETS = NCTPresets;
  function rigApi() { return { place: place, stage: stage }; }
  function switchPreset(id) {
    save();
    presetId = id;
    projectCanvases = []; activeCanvasId = null; canvasCounter = 0; canvasDocs = {};
    items = []; selected = null; uid = 0;
    var P = PRESETS.filter(function (p) { return p.id === id; })[0];
    document.getElementById("presetBtn").textContent = "Load: " + P.label + " ▾";
    if (!load()) { normalizeProject(null); P.rig(rigApi()); save(); }
    fit(); selected = null; renderCanvasControls(); refreshInspector();
  }
  var presetMenu = document.getElementById("presetMenu");
  PRESETS.forEach(function (P) {
    var b = document.createElement("button");
    b.textContent = P.label; b.dataset.pid = P.id;
    b.addEventListener("click", function () { presetMenu.hidden = true; switchPreset(P.id); });
    presetMenu.appendChild(b);
  });
  document.getElementById("presetBtn").addEventListener("click", function (e) {
    e.stopPropagation();
    presetMenu.hidden = !presetMenu.hidden;
    Array.prototype.forEach.call(presetMenu.children, function (b) {
      b.classList.toggle("cur", b.dataset.pid === presetId);
    });
  });
  document.addEventListener("click", function () { presetMenu.hidden = true; });
  document.getElementById("bReset").addEventListener("click", function () {
    items = []; selected = null; uid = 0; canvasDocs[activeCanvasId] = NCTBoxDocument.create();
    PRESETS.filter(function (p) { return p.id === presetId; })[0].rig(rigApi());
    fit(); save(); selected = null; refreshInspector();
  });
  document.getElementById("bClear").addEventListener("click", function () {
    items = []; selected = null; canvasDocs[activeCanvasId] = NCTBoxDocument.create(); save(); refreshInspector();
  });
  document.getElementById("bExport").addEventListener("click", function () {
    var blob = new Blob([localStorage.getItem(storeKey()) || "{}"], { type: "application/json" });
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
        var doc = JSON.parse(String(rd.result));
        if (Array.isArray(doc) || (doc && (Array.isArray(doc.items) || Array.isArray(doc.canvases)))) {
          items = []; selected = null; uid=0; canvasDocs = {}; normalizeProject(doc);
          if (restoreCanvas(currentCanvas())) { selected = null; save(); fit(); renderCanvasControls(); refreshInspector(); }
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
      deleteItem(selected);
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

  function setupModulePalette() {
    var panel=document.getElementById('module-controls'), title=document.createElement('div');
    title.textContent='MODULE ATTACHMENTS'; title.style.cssText='font-size:10px;letter-spacing:.15em;color:#8a8d90;margin-bottom:4px'; panel.appendChild(title);
    Object.keys(NCTModules.definitions).forEach(function(type){
      var button=document.createElement('button');button.textContent=NCTModules.definitions[type].label;
      button.style.cssText='display:inline-block;margin:2px;background:#323335;color:#d8e2e7;border:1px solid #080909;border-radius:4px;padding:4px;cursor:grab;font-size:10px';
      var suppressClick=false;
      button.addEventListener('click',function(){if(suppressClick){suppressClick=false;return;} if(selected){NCTModules.add(selected,type);save();refreshInspector();}});
      button.addEventListener('pointerdown',function(e){
        var start={x:e.clientX,y:e.clientY};
        function up(event){ window.removeEventListener('pointerup',up); if(Math.hypot(event.clientX-start.x,event.clientY-start.y)<6)return;
          suppressClick=true; setTimeout(function(){suppressClick=false;},0);
          var rect=canvas.getBoundingClientRect(), point={x:event.clientX-rect.left,y:event.clientY-rect.top};
          if(point.x<0||point.y<0||point.x>rect.width||point.y>rect.height)return;
          var target=hit(point);if(target){selectItem(target);NCTModules.add(target,type);save();refreshInspector();}
        }
        window.addEventListener('pointerup',up,{once:true});
      }); panel.appendChild(button);
    });
  }
  setupModulePalette();
  if (!load()) { normalizeProject(null); PRESETS[0].rig(rigApi()); save(); }
  fit(); selected = null; renderCanvasControls(); refreshInspector();
  window.NCTG = { get items() { return items; }, get stage() { return stage; }, get boxes() { return items.map(function(it) { return it.box; }); }, get canvases() { return projectCanvases; }, get doc() { return currentDoc(); },
    Accordion: { render: renderAccordion, resolve: accResolve } };
  requestAnimationFrame(frame);
})();
