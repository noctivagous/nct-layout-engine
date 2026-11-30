/* NCTG GUI Builder — palette + resizable stage + arrange/play.
 * Stage chrome (columns, content area, profile) comes from the NCT engine. */
(function () {
  var K = Studio;
  var canvas = document.getElementById("stage"), wrap = document.getElementById("wrap");
  var g = canvas.getContext("2d"), DPR = window.devicePixelRatio || 1;
  var STORE = "nctg-builder-v2", SNAP = 8;
  var presetId = "starter";
  function storeKey() { return STORE + ":" + presetId; }

  var KINDS = NCTBuilderCatalog.kinds;
  var kindOf = NCTBuilderCatalog.kindOf;

  var stage = { x: 40, y: 56, w: 900, h: 640 };
  var workspaceZoom = 1, spacePan = false, workspacePan = null;
  var items = [], selected = null, mode = "arrange", snap = true, uid = 0;
  var selection = new Set();
  var canvasSelected=false;
  var drag = null, cascade = 0, showCfg = true, dropPreview = null;
  var alignmentEnabled = true, alignmentGuides = [], alignmentTimer = null;
  var edgeConstructionEnabled = true;
  var dotGridEnabled = true;
  var rulerEnabled = true;
  var rulerSettings={topVisible:true,topNumbers:true,bottomVisible:true,bottomNumbers:true,leftVisible:true,leftNumbers:true};
  try { alignmentEnabled = localStorage.getItem('nctg-alignment-guides') !== 'off'; } catch (e) {}
  try { edgeConstructionEnabled = localStorage.getItem('nctg-edge-construction') !== 'off'; } catch (e) {}
  try { dotGridEnabled = localStorage.getItem('nctg-dot-grid') !== 'off'; } catch (e) {}
  try { rulerEnabled = localStorage.getItem('nctg-canvas-ruler') !== 'off'; } catch (e) {}
  try {var storedRulerSettings=JSON.parse(localStorage.getItem('nctg-workspace-rulers') || '{}');Object.keys(rulerSettings).forEach(function(k){if(typeof storedRulerSettings[k]==='boolean')rulerSettings[k]=storedRulerSettings[k];});} catch(e) {}
  function updateAlignment(item, resizeHandle) {
    var current=currentCanvas();
    if (!alignmentEnabled || mode !== 'arrange' || !current || current.baseLayoutScaffold) { alignmentGuides=[]; return; }
    alignmentGuides=NCTAlignmentGuides.find(item,items.filter(function(other) {
      return other !== item && other !== item._source && (other.parent || null) === (item.parent || null) && visibleChild(other);
    }),4,resizeHandle);
  }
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
    canvasSelected=false;
    selected = (it && docBoxOf(it)) ? it : null;
    selection.clear();if(selected)selection.add(selected.id);
    return selected;
  }
  function toggleSelection(it){if(!it || !docBoxOf(it))return;if(selection.has(it.id)){selection.delete(it.id);if(selected===it)selected=items.find(function(x){return selection.has(x.id);}) || null;}else{selection.add(it.id);selected=it;}}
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
    if(it.presentation) rec.presentation=JSON.parse(JSON.stringify(it.presentation)); else delete rec.presentation;
    delete rec.text; delete rec.aspect; delete rec.font; delete rec.fontSize;
    delete rec.opts; delete rec.rows; delete rec.steps; delete rec.min; delete rec.max;
    if (it.ctl && it.ctl.kind === "text") {
      rec.text = it.ctl.text; rec.font = it.ctl.font; rec.fontSize = it.ctl.fontSize;
    }
    if (it.ctl && it.ctl.kind === "image") rec.aspect = it.ctl.aspect;
    if (it.ctl && it.ctl.kind === "seg") rec.opts = it.ctl.options.slice();
    if (it.ctl && it.ctl.kind === "tr") { rec.rows = it.ctl.rows; rec.steps = it.ctl.steps; }
    if (it.ctl && it.ctl.kind === "scrub") { rec.min = it.ctl.min; rec.max = it.ctl.max; }
    if (it.ctl && (it.ctl.kind === "numeric-stepper" || it.ctl.kind === "slider-field")) rec.combination={value:it.ctl.get(),min:it.ctl.min,max:it.ctl.max,step:it.ctl.step,orientation:it.ctl.orientation,label:it.ctl.label,unit:it.ctl.unit};
    else delete rec.combination;
    if(it.ctl && it.ctl.snapshot)rec.galleryState=it.ctl.snapshot();else delete rec.galleryState;
    return rec;
  }
  function applyRecordToItem(it, rec) {
    it.kind = rec.kind; it.label = rec.label || (kindOf(rec.kind) || {}).label || rec.kind;
    it.componentId = rec.id;
    var def = kindOf(rec.kind);
    it.ctl = def && def.make ? def.make() : null;
    it.presentation=rec.presentation ? JSON.parse(JSON.stringify(rec.presentation)) : null;
    NCTControlPresentation.apply(it.ctl,it.presentation);
    if (rec.text !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.text = rec.text;
    if (rec.font !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.font = rec.font;
    if (rec.fontSize !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.fontSize = rec.fontSize;
    if (rec.aspect !== undefined && it.ctl && it.ctl.kind === "image") it.ctl.aspect = rec.aspect;
    if (rec.opts !== undefined && it.ctl && it.ctl.kind === "seg") it.ctl.options = rec.opts.slice();
    if (rec.rows !== undefined && it.ctl && it.ctl.kind === "tr") it.ctl.setDims(rec.rows, rec.steps);
    if (rec.min !== undefined && it.ctl && it.ctl.kind === "scrub") it.ctl.setRange(rec.min, rec.max);
    if(rec.galleryState && it.ctl && it.ctl.restore)it.ctl.restore(rec.galleryState);
    if(rec.combination && it.ctl && (it.ctl.kind==='numeric-stepper'||it.ctl.kind==='slider-field')) {it.ctl.setRange(rec.combination.min,rec.combination.max,rec.combination.step);it.ctl.set(rec.combination.value);it.ctl.orientation=rec.combination.orientation;it.ctl.label=rec.combination.label;it.ctl.unit=rec.combination.unit;}
    return it;
  }
  function newCanvas(type) {
    var pos=canvasWorkspacePosition(projectCanvases);
    return new CanvasContainer({id:"canvas-" + (++canvasCounter), name:type === "webpage" ? "Web Page" : "Window", type:type,
      exportTarget:null, baseLayoutScaffold:null, stage:{x:pos.x,y:pos.y,w:900,h:640}, items:[]});
  }
  function currentCanvas() { return projectCanvases.find(function(c) { return c.id === activeCanvasId; }); }
  function normalizeProject(doc) {
    if (doc && Array.isArray(doc.canvases)) {
      projectCanvases = doc.canvases.map(function(c){return new CanvasContainer(c);});
      projectCanvases.forEach(function(c,i){if(!Number.isFinite(c.stage.x)||!Number.isFinite(c.stage.y)){var pos=canvasWorkspacePosition(projectCanvases.slice(0,i));c.stage.x=pos.x;c.stage.y=pos.y;}});
      canvasCounter = projectCanvases.reduce(function(max,c) { var m = /^canvas-(\d+)$/.exec(c.id || ""); return Math.max(max,m ? +m[1] : 0); },0);
      activeCanvasId = projectCanvases.some(function(c){return c.id===doc.activeCanvasId;}) ? doc.activeCanvasId : (projectCanvases[0] && projectCanvases[0].id || null);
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
    var root = {id:"__canvas__", x:-8, y:-8, w:stage.w+16, h:stage.h+16, layout:p,
      _contentBounds:current.contentBounds(stage.w,stage.h),
      members:items.filter(function(it){return !it.parent && !it.workspaceItem;}).map(function(it){return it.id;})};
    NCTLayout.relayoutTree(root, {items:items});
    resolveAttachments();
  }
  function setCanvasScaffold(type) {
    var c=currentCanvas();if(!c)return;
    var existing=c.baseLayoutScaffold ? c.baseLayoutScaffold.config.type : 'none';
    if(existing!==type) {
      c.baseLayoutScaffold=type==='none'?null:new CanvasContainerLayoutScaffold({type:type,columns:3,gutter:12,gap:10,align:'left'});
      applyBaseScaffold();save();refreshInspector();
    }
    renderCanvasControls();syncCanvasPerimeter();
  }
  function syncCanvasPerimeter() {
    var control=document.getElementById('canvas-perimeter'), select=document.getElementById('canvas-perimeter-scaffold'), c=currentCanvas();
    if(!control || !select)return;
    control.hidden=!c || mode!=='arrange' || !showCfg;
    control.style.left=((stage.x+Math.max(0,stage.w/2))*workspaceZoom)+'px';
    control.style.top=((stage.y+stage.h)*workspaceZoom+5)+'px';
    control.style.transform='translateX(-50%)';
    select.value=c && c.baseLayoutScaffold ? c.baseLayoutScaffold.config.type : 'none';
  }
  document.getElementById('canvas-perimeter-scaffold').addEventListener('change',function(e){setCanvasScaffold(e.target.value);});
  function renderCanvasControls() {
    var host=document.getElementById("canvas-controls"), c=currentCanvas();
    if (!host) return;
    host.replaceChildren();
    var select=document.createElement("select"); select.setAttribute("aria-label","Current canvas");
    projectCanvases.forEach(function(entry){ var o=document.createElement("option");o.value=entry.id;o.textContent=entry.name+" · "+(entry.type==="webpage"?"Web Page":"Window");o.selected=entry.id===activeCanvasId;select.appendChild(o); });
    select.addEventListener("change",function(){switchCanvas(select.value);}); host.appendChild(select);
    [["window","+ Window"],["webpage","+ Web Page"]].forEach(function(pair){ var b=document.createElement("button");b.textContent=pair[1];b.addEventListener("click",function(){save();var entry=newCanvas(pair[0]);projectCanvases.push(entry);switchCanvas(entry.id);
      var maxRight=Math.max.apply(null,projectCanvases.map(function(c){return c.stage.x+c.stage.w;}));
      var maxBottom=Math.max.apply(null,projectCanvases.map(function(c){return c.stage.y+c.stage.h;}));
      workspaceZoom=Math.max(.25,Math.min(workspaceZoom,(wrap.clientWidth-30)/(maxRight+30),(wrap.clientHeight-30)/(maxBottom+60)));fit();wrap.scrollLeft=0;wrap.scrollTop=0;
    });host.appendChild(b); });
    if(!c){syncCanvasPerimeter();return;}
    var name=document.createElement("input"); name.value=c.name;name.setAttribute("aria-label","Canvas name");name.addEventListener("change",function(){c.name=name.value.trim()||"Canvas";save();renderCanvasControls();refreshInspector();});host.appendChild(name);
    var base=document.createElement("select");base.setAttribute("aria-label","Canvas base layout scaffold");
    [["none","Free placement"],["flow","Flow scaffold"],["stack","Stack scaffold"],["columns","Columns scaffold"]].forEach(function(pair){var o=document.createElement("option");o.value=pair[0];o.textContent=pair[1];o.selected=(c.baseLayoutScaffold ? c.baseLayoutScaffold.config.type : "none")===pair[0];base.appendChild(o);});
    base.addEventListener("change",function(){setCanvasScaffold(base.value);});host.appendChild(base);
    var insetLabel=document.createElement("label");insetLabel.textContent="Canvas inset (px)";
    var inset=document.createElement("input");inset.type="number";inset.min="0";inset.step="1";inset.value=c.inset;inset.setAttribute("aria-label","Canvas inset in pixels");
    inset.addEventListener("change",function(){var value=Number(inset.value);c.inset=Number.isFinite(value)?Math.max(0,value):0;inset.value=c.inset;applyBaseScaffold();save();draw();refreshInspector();});
    insetLabel.appendChild(inset);host.appendChild(insetLabel);
    var target=document.createElement("input");target.placeholder="Export target (optional)";target.setAttribute("aria-label","Canvas export target");target.value=c.exportTarget || "";target.addEventListener("change",function(){c.exportTarget=target.value.trim()||null;save();});host.appendChild(target);
    syncCanvasPerimeter();
  }
  function switchCanvas(id) {
    save(); activeCanvasId=id; var c=currentCanvas(); if(!c) return;
    items=[]; selected=null; selection.clear(); uid=0;
    restoreCanvas(c); save(); fit(); renderCanvasControls(); refreshInspector();
  }

  function sn(v) { return snap ? Math.round(v / SNAP) * SNAP : Math.round(v); }
  function load() {
    try {
      var doc = JSON.parse(localStorage.getItem(storeKey()) || "null");
      if (!doc) return false;
      normalizeProject(doc);
      return currentCanvas() ? restoreCanvas(currentCanvas()) : true;
    } catch (e) { return false; }
  }
  function restoreCanvas(canvasDoc) {
    try {
      loadingCanvas = true;
      dataStore = NCTDataStore.create(canvasDoc.dataFields);
      if (canvasDoc.stage) { stage.w = canvasDoc.stage.w; stage.h = canvasDoc.stage.h; stage.x=Number.isFinite(canvasDoc.stage.x)?canvasDoc.stage.x:40;stage.y=Number.isFinite(canvasDoc.stage.y)?canvasDoc.stage.y:56; }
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
            d.kind = rec.kind; d.label = rec.label; d.componentId = rec.id; d.presentation=rec.presentation; d.combination=rec.combination; d.galleryState=rec.galleryState;
            d.text = rec.text; d.aspect = rec.aspect; d.font = rec.font; d.fontSize = rec.fontSize;
            d.opts = rec.opts; d.rows = rec.rows; d.steps = rec.steps; d.min = rec.min; d.max = rec.max;
          } else {
            d.kind = "emptybox"; d.label = "Empty Layout Box"; d.componentId = null;
          }
          var legacy = legacyByBox[b.id] || {};
          d.workspaceItem=!!legacy.workspaceItem;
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
          {text:d.text, aspect:d.aspect, font:d.font, fontSize:d.fontSize, opts:d.opts, rows:d.rows, steps:d.steps, min:d.min, max:d.max, presentation:d.presentation, combination:d.combination, galleryState:d.galleryState, boxId:d.boxId, componentId:d.componentId, label:d.label, childBoxes:d.childBoxes});
        it.workspaceItem=!!d.workspaceItem;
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
      parent: extra.parent || null, workspaceItem:!!extra.workspaceItem };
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
    it.presentation=extra.presentation ? JSON.parse(JSON.stringify(extra.presentation)) : null;
    NCTControlPresentation.apply(it.ctl,it.presentation);
    if(extra.combination && it.ctl && (it.ctl.kind==='numeric-stepper'||it.ctl.kind==='slider-field')) {it.ctl.setRange(extra.combination.min,extra.combination.max,extra.combination.step);it.ctl.set(extra.combination.value);it.ctl.orientation=extra.combination.orientation;it.ctl.label=extra.combination.label;it.ctl.unit=extra.combination.unit;}
    if (extra.text !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.text = extra.text;
    if (extra.aspect !== undefined && it.ctl && it.ctl.kind === "image") it.ctl.aspect = extra.aspect;
    if (extra.font !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.font = extra.font;
    if (extra.fontSize !== undefined && it.ctl && it.ctl.kind === "text") it.ctl.fontSize = extra.fontSize;
    if (extra.opts !== undefined && it.ctl && it.ctl.kind === "seg") it.ctl.options = extra.opts;
    if (extra.rows !== undefined && it.ctl && it.ctl.kind === "tr") it.ctl.setDims(extra.rows, extra.steps);
    if (extra.min !== undefined && it.ctl && it.ctl.kind === "scrub") it.ctl.setRange(extra.min, extra.max);
    if(extra.galleryState && it.ctl && it.ctl.restore)it.ctl.restore(extra.galleryState);
    if (it.componentId) syncRecordFromItem(it);
    items.push(it); selectItem(it);
    if (it.parent) { var L = byId(it.parent); if (L && L.members) { L.members.push(it.id); relayout(L); } }
    if (!quiet) { if (!it.parent && !it.workspaceItem) applyBaseScaffold(); save(); }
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
  var inspectorTreeKey = "nctg-inspector-tree-sections-v1", inspectorTreeState = {}, treeScroll = {};
  try { inspectorTreeState = JSON.parse(localStorage.getItem(inspectorTreeKey) || "{}") || {}; } catch (e) { inspectorTreeState = {}; }
  function saveInspectorTreeState() { try { localStorage.setItem(inspectorTreeKey,JSON.stringify(inspectorTreeState)); } catch(e) { /* keep state for this session */ } }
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
    var tw = document.createElement(kids.length ? "button" : "span");
    tw.className = "tw"; tw.textContent = kids.length ? (collapsedTree[it.id] ? "▸" : "▾") : "·";
    if(kids.length) { tw.type="button"; tw.setAttribute("aria-label",(collapsedTree[it.id] ? "Expand " : "Collapse ")+it.label); tw.setAttribute("aria-expanded",String(!collapsedTree[it.id])); }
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
  var accordion = NCTBuilderAccordion.create(function () { refreshInspector(); });
  var renderAccordion = accordion.render, accResolve = accordion.resolve;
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
    function treeSection(key, title, summary, build) {
      var details=document.createElement("details"); details.className="inspector-subsection";
      details.open=inspectorTreeState[key] !== false;
      var heading=document.createElement("summary"), name=document.createElement("span"), info=document.createElement("span");
      name.className="inspector-subsection-title";name.textContent=title;
      info.className="inspector-subsection-summary";info.textContent=summary;
      heading.appendChild(name);heading.appendChild(info);details.appendChild(heading);
      var box=document.createElement("div");box.className="treebox inspector-tree-scroll";
      box.setAttribute("aria-label",title);box.tabIndex=0;
      build(box);details.appendChild(box);host.appendChild(details);
      box.scrollTop=treeScroll[key] || 0;
      box.addEventListener("scroll",function(){treeScroll[key]=box.scrollTop;});
      details.addEventListener("toggle",function(){inspectorTreeState[key]=details.open;saveInspectorTreeState();});
    }
    treeSection("canvas", "Canvas Tree", items.length + (items.length === 1 ? " box" : " boxes"), function(box) {
      if(items.length) appendTree(box, treeRoots(), 0, false);
      else { var em=document.createElement("div");em.className="hint";em.textContent="No boxes on this canvas.";box.appendChild(em); }
    });
    var selectedSummary=selected ? selected.label : "No selection";
    treeSection("object", "Object Tree", selectedSummary, function(box) {
      if (!selected) {
        var em=document.createElement("div");em.className="hint";
        em.textContent="No selection — select a control or layout to see its tree.";box.appendChild(em);
      } else if (selected.layout) {
        var children=memsOf(selected);
        if(children.length) appendTree(box, children, 0, false);
        else { var empty=document.createElement("div");empty.className="hint";empty.textContent="This layout has no child boxes.";box.appendChild(empty); }
      } else box.appendChild(treeNodeEl(selected, 0).row);
    });
  }
  // Delete the authoritative document branch and its runtime views together.
  function deleteItem(it) {
    var doc=currentDoc(), parent=it.parent ? byId(it.parent) : null;
    if (!doc.hierarchy.boxes[it.boxId]) return;
    var removed=doc.removeSubtree(it.boxId), removedBoxes=new Set(removed.boxes);
    var removedIds=new Set(items.filter(function(item){return removedBoxes.has(item.boxId);}).map(function(item){return item.id;}));
    if (parent && parent.members) parent.members=parent.members.filter(function(id){return !removedIds.has(id);});
    items=items.filter(function(item){return !removedBoxes.has(item.boxId);});
    items.forEach(function(other){
      if(other.attachments) other.attachments=other.attachments.filter(function(a){return !removedIds.has(a.target);});
      (other.modules || []).forEach(function(m){
        if(!m.config)return;
        if(m.type==='activate' && removedIds.has(m.config.target))m.config.target=null;
        if(m.type==='textBinding' && removedIds.has(m.config.source))m.config.source=null;
      });
    });
    if(selected && removedIds.has(selected.id)) selectItem(null);
    if(parent)relayout(parent);
    applyBaseScaffold();save();refreshInspector();
  }
  function save() {
    try {
      var idx = {}; items.forEach(function (it, i) { idx[it.id] = i; });
      var c = currentCanvas();
      if (!c) {localStorage.setItem(storeKey(),JSON.stringify({version:2,activeCanvasId:null,canvases:projectCanvases}));return;}
      var doc = currentDoc();
      c.stage = { x: stage.x, y: stage.y, w: stage.w, h: stage.h };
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
          if(it.workspaceItem)d.workspaceItem=true;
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
    document.getElementById('footer-library').style.width=document.getElementById('sidebar').getBoundingClientRect().width+'px';
    document.getElementById('footer-inspector').style.width=document.getElementById('insp').getBoundingClientRect().width+'px';
    document.getElementById('header-library').style.width=document.getElementById('sidebar').getBoundingClientRect().width+'px';
    document.getElementById('header-inspector').style.width=document.getElementById('insp').getBoundingClientRect().width+'px';
    document.getElementById('workspace-zoom').textContent=Math.round(workspaceZoom*100)+'%';
    var r = wrap.getBoundingClientRect();
    var right=stage.x+stage.w, bottom=stage.y+stage.h;
    projectCanvases.forEach(function(c){if(c.id===activeCanvasId)return;right=Math.max(right,(c.stage.x||0)+c.stage.w);bottom=Math.max(bottom,(c.stage.y||0)+c.stage.h);});
    var cw = Math.max(r.width, (right + 300)*workspaceZoom), ch = Math.max(r.height, (bottom + 300)*workspaceZoom);
    canvas.width = Math.ceil(cw * DPR); canvas.height = Math.ceil(ch * DPR);
    canvas.style.width = cw + "px"; canvas.style.height = ch + "px";
    syncCanvasPerimeter();
  }
  new ResizeObserver(fit).observe(wrap); fit();
  wrap.addEventListener('wheel',function(e) {
    e.preventDefault();
    if(mode==='play' && scrollContainerAt(e))return;
    var rect=wrap.getBoundingClientRect(), x=e.clientX-rect.left-wrap.clientLeft, y=e.clientY-rect.top-wrap.clientTop;
    var wx=(wrap.scrollLeft+x)/workspaceZoom, wy=(wrap.scrollTop+y)/workspaceZoom;
    var delta=e.deltaY*(e.deltaMode===1?16:e.deltaMode===2?wrap.clientHeight:1);
    delta=Math.max(-100,Math.min(100,delta));
    workspaceZoom=Math.max(.25,Math.min(3,workspaceZoom*Math.exp(-delta*.0015)));
    fit();wrap.scrollLeft=wx*workspaceZoom-x;wrap.scrollTop=wy*workspaceZoom-y;
    hideFontCombo();
  },{passive:false});
  function startWorkspacePan(e) {
    workspacePan={id:e.pointerId,x:e.clientX,y:e.clientY,left:wrap.scrollLeft,top:wrap.scrollTop};
    canvas.style.cursor='grabbing';
  }
  window.addEventListener('keyup',function(e){if(e.code==='Space')spacePan=false;});
  window.addEventListener('blur',function(){spacePan=false;workspacePan=null;canvas.style.cursor='';});
  canvas.addEventListener('pointercancel',function(){workspacePan=null;drag=null;alignmentGuides=[];canvas.style.cursor='';});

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
      if (t === "stack" || t === "hstack" || t === "baseline") return [{ id: "gap-", label: "G−", w: 26 }, { id: "gap+", label: "G+", w: 26 }];
      if (t === "tabs") return [{ id: "tab-", label: "T−", w: 26 }, { id: "tab+", label: "T+", w: 26 }];
      if (t === "matrix") return [{ id: "mcol-", label: "C−", w: 26 }, { id: "mcol+", label: "C+", w: 26 },
        { id: "mrow-", label: "R−", w: 26 }, { id: "mrow+", label: "R+", w: 26 }];
      return [];
    }
    if (it.ctl && it.ctl.kind === "slider-field") return [{id:"combo-orientation",label:it.ctl.orientation === "horizontal" ? "H ↔" : "V ↕",w:42}];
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
    if (!p.fixed) it.h = NCTLayout.contentTop(it) + p.rows * cell + gap * (p.rows - 1) + 8;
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
  function setGroupOrientation(it, orientation) {
    it.ctl.orientation=orientation;
    if(orientation==='vertical' && it.h<120) it.h=120;
    if(it.parent) {var parent=byId(it.parent);if(parent)relayout(parent);}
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
    else if (c.id === "combo-orientation") { setGroupOrientation(it,it.ctl.orientation==='horizontal'?'vertical':'horizontal'); }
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
    el.style.left = Math.max(4, cr.left - wr.left + wrap.scrollLeft + (stage.x + it.x)*workspaceZoom) + "px";
    el.style.top = Math.max(4, cr.top - wr.top + wrap.scrollTop + (stage.y + it.y)*workspaceZoom - 34) + "px";
    el.addEventListener("change", function () { it.ctl.font = el.value; save(); refreshInspector(); hideFontCombo(); });
    el.addEventListener("keydown", function (e) { if (e.key === "Escape") hideFontCombo(); });
    wrapEl.appendChild(el);
    fontComboEl = el;
  }
  function drawConstruction(g, it, st) {
    NCTConstructionRenderer.draw(g,it,st,{bodyOf:bodyOf,treeAncestors:treeAncestors,trackGeom:trackGeom,memsOf:memsOf});
  }
  function drawLayoutSurface(g, it, st) {
    NCTLayoutSurface.draw(g,it,st,{bodyOf:bodyOf,trackGeom:trackGeom,memsOf:memsOf});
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
    if (!it || !visibleChild(it)) return null;
    var handles = resizeHandles(it);
    for (var i=0; i<handles.length; i++) if (Math.abs(p.x-handles[i][1]) <= 7 && Math.abs(p.y-handles[i][2]) <= 7) return handles[i][0];
    return null;
  }
  function resizeCursor(handle) {
    return ({n:"ns-resize",s:"ns-resize",e:"ew-resize",w:"ew-resize",nw:"nwse-resize",se:"nwse-resize",ne:"nesw-resize",sw:"nesw-resize"})[handle] || "";
  }
  function previewDrop(p, dragged, def) {
    var canFill = dragged ? !!dragged.ctl && !dragged.layout : !!(def && def.make && !def.template);
    var empty = canFill ? emptySlotAt(p, dragged && dragged.id) : null;
    if (empty) return {target:empty, slot:{x:empty.x,y:empty.y,w:empty.w,h:empty.h}, empty:true};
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
    NCTBuilderCanvasRenderer.draw({ canvas: canvas, DPR: DPR * workspaceZoom, g: g, items: items,
      selected: selected, mode: mode, showCfg: showCfg, dropPreview: dropPreview, K: K,
      canvasSelected:canvasSelected,hasCanvas:!!currentCanvas(),
      selection: selection,
      alignmentGuides: alignmentGuides,
      edgeConstructionEnabled: edgeConstructionEnabled,
      dotGridEnabled: dotGridEnabled,
      rulerEnabled: rulerEnabled,
      canvasScaffold: currentCanvas() && currentCanvas().baseLayoutScaffold,
      canvasBounds: currentCanvas() && currentCanvas().contentBounds(stage.w,stage.h),
      canvasName: currentCanvas() && currentCanvas().name,
      inactiveCanvases: projectCanvases.filter(function(c){return c.id!==activeCanvasId;}),
      canvasKinds: KINDS,
      stageRect: stageRect, device: device, visibleChild: visibleChild, treeAncestors: treeAncestors,
      layoutSummary: layoutSummary, drawConstruction: drawConstruction, drawLayoutSurface: drawLayoutSurface, byId: byId, bodyOf: bodyOf,
      drawPerim: drawPerim, resizeHandles: resizeHandles });
    drawWorkspaceRulers();
  }
  var lastWorkspaceRulerKey='';
  function drawWorkspaceRulers() {
    var width=wrap.clientWidth,height=wrap.clientHeight, key=[width,height,wrap.scrollLeft,wrap.scrollTop,workspaceZoom,rulerEnabled,mode,DPR,JSON.stringify(rulerSettings)].join(':');
    if(key===lastWorkspaceRulerKey)return;lastWorkspaceRulerKey=key;
    ['top','bottom','left'].forEach(function(side) {
      var vertical=side==='left', length=vertical?height:width, offset=vertical?wrap.scrollTop:wrap.scrollLeft;
      var ruler=document.getElementById('workspace-ruler-'+side), show=rulerEnabled && mode==='arrange' && rulerSettings[side+'Visible'];ruler.hidden=!show;if(!show)return;
      ruler.width=Math.ceil((vertical?22:length)*DPR);ruler.height=Math.ceil((vertical?length:18)*DPR);ruler.style.width=(vertical?22:length)+'px';ruler.style.height=(vertical?length:18)+'px';
      var ctx=ruler.getContext('2d');ctx.setTransform(DPR,0,0,DPR,0,0);ctx.fillStyle='rgba(29,33,33,.95)';ctx.fillRect(0,0,vertical?22:length,vertical?length:18);
      ctx.strokeStyle='rgba(154,190,164,.6)';ctx.fillStyle='#a7b8ad';ctx.lineWidth=1;ctx.font='9px ui-monospace,monospace';
      var step=24;while(step*workspaceZoom<8)step*=5;
      var major=step*5, start=Math.ceil(offset/workspaceZoom/step)*step, end=(offset+length)/workspaceZoom;
      for(var x=start;x<=end;x+=step){var px=x*workspaceZoom-offset, isMajor=x%major===0;
        ctx.beginPath();if(vertical){ctx.moveTo(22,px+.5);ctx.lineTo(22-(isMajor?8:4),px+.5);}else{ctx.moveTo(px+.5,18);ctx.lineTo(px+.5,18-(isMajor?8:4));}ctx.stroke();
        if(isMajor && rulerSettings[side+'Numbers']){if(vertical){ctx.save();ctx.translate(11,px+2);ctx.rotate(-Math.PI/2);ctx.fillText(String(x),0,0);ctx.restore();}else ctx.fillText(String(x),px+2,9);}
      }
    });
  }

  function toStage(p) {
    var r = canvas.getBoundingClientRect();
    return { x: (p.x - r.left)/workspaceZoom - stage.x, y: (p.y - r.top)/workspaceZoom - stage.y };
  }
  function hit(p) {
    // layout headers first (always grabbable), then topmost item, then layout bodies
    var layouts = items.filter(function (it) { return it.layout && visibleChild(it); }).sort(function (a,b) { return treeAncestors(a).length - treeAncestors(b).length; });
    // Headers are editor drag handles in Arrange mode; they do not capture
    // the overlapping component's input in Play mode.
    var header=NCTBuilderDropTargets.headerAt(layouts.filter(function(it){return pointInAncestors(it,p);}),p,stage,mode,showCfg);
    if(header)return header;
    for (var j = items.length - 1; j >= 0; j--) {
      var it = items[j];
      if (it.layout || !visibleChild(it) || !pointInAncestors(it,p)) continue;
      var off=scrollOffset(it),r = { x: stage.x + it.x-off.x, y: stage.y + it.y-off.y, w: it.w, h: it.h };
      if (K.contains(r, p)) return it;
    }
    for (var k = layouts.length - 1; k >= 0; k--) {
      var L2 = layouts[k];
      if(!pointInAncestors(L2,p))continue;
      var lo=scrollOffset(L2),rb = { x: stage.x + L2.x-lo.x, y: stage.y + L2.y-lo.y, w: L2.w, h: L2.h };
      if (K.contains(rb, p)) return L2;
    }
    return null;
  }
  function scrollOffset(it) {var x=0,y=0,parent=it.parent!=null?byId(it.parent):null;while(parent){if(mode==='play' && parent.layout && parent.layout.clippingMode==='scroll'){x+=parent.layout.scrollX||0;y+=parent.layout.scrollY||0;}parent=parent.parent!=null?byId(parent.parent):null;}return {x:x,y:y};}
  function pointInAncestors(it,p) {
    if(!it.workspaceItem && !K.contains(stageRect(),p))return false;
    var parent=it.parent!=null?byId(it.parent):null;while(parent){var b=bodyOf(parent),off=scrollOffset(parent);if(!K.contains({x:stage.x+b.x-off.x,y:stage.y+b.y-off.y,w:b.w,h:b.h},p))return false;parent=parent.parent!=null?byId(parent.parent):null;}return true;
  }
  function scrollContainerAt(e) {
    var rect=canvas.getBoundingClientRect(),p={x:(e.clientX-rect.left)/workspaceZoom,y:(e.clientY-rect.top)/workspaceZoom};
    var candidates=items.filter(function(it){if(!it.layout || it.layout.clippingMode!=='scroll' || !visibleChild(it) || !pointInAncestors(it,p))return false;var b=bodyOf(it),o=scrollOffset(it);return K.contains({x:stage.x+b.x-o.x,y:stage.y+b.y-o.y,w:b.w,h:b.h},p);}).sort(function(a,b){return treeAncestors(b).length-treeAncestors(a).length;});
    if(!candidates.length)return false;
    var target=candidates[0],view=bodyOf(target),content=NCTContainerScroll.bounds(view,memsOf(target).filter(visibleChild)),layout=target.layout,axis=layout.scrollAxis || 'both',factor=(e.deltaMode===1?16:e.deltaMode===2?view.h:1)/workspaceZoom;
    var dx=e.deltaX,dy=e.deltaY;if(axis==='x' && !dx){dx=dy;dy=0;}else if(e.shiftKey && !dx){dx=dy;dy=0;}
    var next=NCTContainerScroll.clamp(view,content,{x:(layout.scrollX||0)+dx*factor,y:(layout.scrollY||0)+dy*factor},axis);layout.scrollX=next.x;layout.scrollY=next.y;save();return true;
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
  function slotRefAt(L, p, excludeId) {
    return NCTBuilderDropTargets.slotRefAt(L, p, excludeId, items, stage);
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
  function emptySlotAt(p, excludeId) {
    return NCTBuilderDropTargets.emptySlotAt(items,p,stage,excludeId,visibleChild,function(it){return treeAncestors(it).length;});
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
    return p.x >= stage.x + stage.w - 14 && p.x <= stage.x + stage.w + 4 && p.y >= stage.y + stage.h - 14 && p.y <= stage.y + stage.h + 4;
  }
  function onCanvasTitle(p) { return p.x>=stage.x && p.x<=stage.x+stage.w && p.y>=stage.y-44 && p.y<stage.y-20; }

  // Context actions operate on document-backed items; splitting wraps the
  // existing box so its component, descendants and attachments keep their IDs.
  function splitBox(it, axis) {
    var parent = it.parent ? byId(it.parent) : null;
    var rect = {x:it.x, y:it.y, w:it.w, h:it.h}, slot = it.columnSlot;
    var wrapper = place("stackbox", rect.x, rect.y, rect.w, rect.h, true, {});
    wrapper.label = "Split Layout Box";
    wrapper.layout = {type:"split", axis:axis, fixed:true, gap:0};
    if (parent) { adopt(wrapper, parent, it.id); wrapper.columnSlot = slot; }
    adopt(it, wrapper);
    var empty = place("emptybox", rect.x, rect.y, rect.w / 2, rect.h / 2, true, {parent:wrapper.id});
    relayout(wrapper); selectItem(empty); save(); refreshInspector();
    return empty;
  }
  function insertIntoBox(it, kind, presentation) {
    var def = kindOf(kind);
    if (!def || def.template || kind === "emptybox") return;
    if (it.componentId || it.layout) it = splitBox(it, "horizontal");
    var doc = currentDoc(), cid = 'component-' + it.boxId;
    doc.addComponent({id:cid,kind:def.kind,label:def.label});
    doc.attach(it.boxId,cid);
    it.kind=def.kind; it.label=def.label; it.componentId=cid;
    it.ctl=def.make ? def.make() : null;
    it.presentation=presentation ? JSON.parse(JSON.stringify(presentation)) : null;
    NCTControlPresentation.apply(it.ctl,it.presentation);
    if (def.layout) {
      it.layout=JSON.parse(JSON.stringify(def.layout)); it.members=[];
      doc.hierarchy.boxes[it.boxId].layout=JSON.parse(JSON.stringify(it.layout));
    }
    syncRecordFromItem(it); selectItem(it); save(); refreshInspector();
    return it;
  }
  function neighborInDirection(it, direction) {
    var parent = it.parent ? byId(it.parent) : null;
    if (!parent || !parent.members) return null;
    var x=it.x+it.w/2, y=it.y+it.h/2, best=null, score=Infinity;
    memsOf(parent).forEach(function(other) {
      if (other === it || !visibleChild(other)) return;
      var dx=other.x+other.w/2-x, dy=other.y+other.h/2-y;
      var primary=direction==='Left'?-dx:direction==='Right'?dx:direction==='Up'?-dy:dy;
      var cross=(direction==='Left'||direction==='Right')?Math.abs(dy):Math.abs(dx);
      if (primary <= 0 || cross > primary) return;
      var distance=primary+cross*2; if(distance<score){score=distance;best=other;}
    });
    return best;
  }
  function moveBox(it, direction) {
    var other=neighborInDirection(it,direction), parent=it.parent && byId(it.parent);
    if (!other || !parent) return;
    var order=parent.members, a=order.indexOf(it.id), b=order.indexOf(other.id);
    order[a]=other.id; order[b]=it.id;
    var hb=currentDoc().hierarchy.boxes[parent.boxId], ca=hb.children.indexOf(it.boxId), cb=hb.children.indexOf(other.boxId);
    hb.children[ca]=other.boxId; hb.children[cb]=it.boxId;
    var slot=it.columnSlot; it.columnSlot=other.columnSlot; other.columnSlot=slot;
    relayout(parent); selectItem(it); save(); refreshInspector();
  }
  function expandBox(it) {
    var parent=it.parent && byId(it.parent), bounds=parent ? bodyOf(parent) : {x:0,y:0,w:stage.w,h:stage.h};
    var dx=bounds.x-it.x, dy=bounds.y-it.y;
    if(it.layout) carryMembers(it,dx,dy);
    it.x=bounds.x; it.y=bounds.y; it.w=bounds.w; it.h=bounds.h;
    if(it.layout) NCTLayout.relayoutTree(it,{items:items});
    selectItem(it); save(); refreshInspector();
  }
  function selectedItems(){return items.filter(function(it){return selection.has(it.id);});}
  function canWrapSelection(){var list=selectedItems();return !!list.length && list.every(function(it){return (it.parent || null)===(list[0].parent || null) && !!it.workspaceItem===!!list[0].workspaceItem;});}
  function wrapSelected(){
    var list=selectedItems();if(!canWrapSelection())return;
    var parent=list[0].parent && byId(list[0].parent),left=Math.min.apply(null,list.map(function(it){return it.x;})),top=Math.min.apply(null,list.map(function(it){return it.y;})),right=Math.max.apply(null,list.map(function(it){return it.x+it.w;})),bottom=Math.max.apply(null,list.map(function(it){return it.y+it.h;}));
    var wrapper=place('stackbox',left-8,top-8,right-left+16,bottom-top+16,true,{});wrapper.x=left-8;wrapper.y=top-8;wrapper.w=right-left+16;wrapper.h=bottom-top+16;wrapper.label='Layout Box';wrapper.layout={type:'free',fixed:true,gap:0};wrapper.workspaceItem=!!list[0].workspaceItem;
    var hierarchy=currentDoc().hierarchy;
    if(parent){hierarchy.reparent(wrapper.boxId,parent.boxId);wrapper.parent=parent.id;var at=parent.members.indexOf(list[0].id);parent.members.splice(at<0?parent.members.length:at,0,wrapper.id);}
    list.forEach(function(it){if(parent)parent.members=parent.members.filter(function(id){return id!==it.id;});hierarchy.reparent(it.boxId,wrapper.boxId);it.parent=wrapper.id;it.workspaceItem=false;wrapper.members.push(it.id);});
    selectItem(wrapper);save();refreshInspector();
  }
  var boxMenu = NCTBuilderContextMenu.create({
    kinds:KINDS, expand:expandBox, split:splitBox, insert:insertIntoBox,
    hasSelection:function(){return selectedItems().length>0;},canWrap:canWrapSelection,wrapSelected:wrapSelected,
    canMove:function(it,dir){return !!neighborInDirection(it,dir);}, move:moveBox
  });
  canvas.addEventListener("contextmenu",function(e){
    if(mode !== "arrange") return;
    var r=canvas.getBoundingClientRect(), it=hit({x:(e.clientX-r.left)/workspaceZoom,y:(e.clientY-r.top)/workspaceZoom});
    if(!it && selectedItems().length)it=selectedItems()[0];
    if(!it) { boxMenu.close(); return; }
    e.preventDefault(); drag=null; if(!selection.has(it.id))selectItem(it); refreshInspector(); boxMenu.open(it,e.clientX,e.clientY);
  });
  function editCombinationValue(it,field) {
    var bounds=canvas.getBoundingClientRect(), input=document.createElement('input'),done=false;
    input.type='number';input.step='any';input.value=it.ctl.get();input.setAttribute('aria-label','Edit control value');
    input.style.cssText='position:fixed;z-index:100;box-sizing:border-box;background:#0f0f10;color:#d9e8ff;border:1px solid #4a8af4;padding:2px;font:12px Inter,sans-serif';
    input.style.left=(bounds.left+field.x*workspaceZoom)+'px';input.style.top=(bounds.top+field.y*workspaceZoom)+'px';input.style.width=field.w*workspaceZoom+'px';input.style.height=field.h*workspaceZoom+'px';
    document.body.appendChild(input);
    function close(commit){if(done)return;done=true;if(commit && input.value!=='' && Number.isFinite(Number(input.value))){it.ctl.set(Number(input.value));save();}input.remove();}
    input.addEventListener('keydown',function(e){e.stopPropagation();if(e.key==='Enter')close(true);else if(e.key==='Escape')close(false);});
    input.addEventListener('blur',function(){close(true);});input.focus();input.select();
  }
  canvas.addEventListener("pointerdown", function (e) {
    if (e.button !== 0 && e.button !== 1) return;
    try { canvas.setPointerCapture(e.pointerId); } catch (err) { /* synthetic events */ }
    var r = canvas.getBoundingClientRect(), p = { x: (e.clientX - r.left)/workspaceZoom, y: (e.clientY - r.top)/workspaceZoom };
    if(e.button===1 || spacePan) { e.preventDefault();startWorkspacePan(e);return; }
    hideFontCombo();
    if (mode === "arrange") {
      var inactive=projectCanvases.slice().reverse().find(function(c){var s=c.stage;return c.id!==activeCanvasId && p.x>=s.x && p.x<=s.x+s.w && p.y>=s.y-44 && p.y<=s.y+s.h;});
      if(inactive) switchCanvas(inactive.id);
      if(!currentCanvas()){startWorkspacePan(e);return;}
      if(onCanvasTitle(p)) {selectItem(null);canvasSelected=true;refreshInspector();drag={t:'canvas-move',dx:p.x-stage.x,dy:p.y-stage.y};canvas.style.cursor='grabbing';return;}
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
      if(e.shiftKey && it){toggleSelection(it);drag=null;refreshInspector();return;}
      if (it && it.layout && it.layout.type === "window") {
        var cr = NCTLayout.closeRect(it);
        if (p.x >= stage.x + cr.x && p.x <= stage.x + cr.x + cr.w && p.y >= stage.y + cr.y && p.y <= stage.y + cr.y + cr.h) {
          deleteItem(it); return;
        }
      }
      if (it && it.layout && it.layout.type === "tabs") {
        var ti = NCTLayout.tabIndexAt(it, p.x - stage.x, p.y - stage.y);
        if (ti >= 0 && !(showCfg && p.y < stage.y + it.y + 20)) {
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
          else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y, originalX:it.x, originalY:it.y };
        } else drag = { t: "move", it: it, dx: p.x - ir.x, dy: p.y - ir.y, originalX:it.x, originalY:it.y };
      } else {
        selectItem(null);
        // Empty canvas belongs to the container; only the surrounding
        // workspace starts a pan. Space/middle-drag still pans anywhere.
        if (p.x >= stage.x && p.x <= stage.x + stage.w && p.y >= stage.y && p.y <= stage.y + stage.h) {
          canvasSelected=true;
          drag={t:'canvas-move',dx:p.x-stage.x,dy:p.y-stage.y};canvas.style.cursor='grabbing';
        } else { drag=null;startWorkspacePan(e); }
      }
      refreshInspector();
    } else if (selected || hit(p)) {
      var t = hit(p), tOffset=t ? scrollOffset(t) : {x:0,y:0}, logicalP={x:p.x+tOffset.x,y:p.y+tOffset.y};
      if (t && t.layout && t.layout.type === "tabs") {
        var ti2 = NCTLayout.tabIndexAt(t, logicalP.x - stage.x, logicalP.y - stage.y);
        if (ti2 >= 0) { t.layout.tab = ti2; selectItem(t); relayout(t); save(); refreshInspector(); }
        drag = null; return;
      }
      if (t && t.ctl && t.ctl.fieldAt) {
        var field=t.ctl.fieldAt({x:stage.x+t.x,y:stage.y+t.y,w:t.w,h:t.h},logicalP);
        if(field) { selectItem(t); drag=null; editCombinationValue(t,field); refreshInspector(); return; }
      }
      if (t) { selectItem(t); drag = {t:"use",it:t,start:p,moved:false}; if (t.ctl && t.ctl.down) { NCTControlPresentation.pointer(t.ctl,"down",{ x: stage.x + t.x, y: stage.y + t.y, w: t.w, h: t.h },t.presentation,logicalP); } refreshInspector(); }
    }
  });
  canvas.addEventListener("pointermove", function (e) {
    if(workspacePan && workspacePan.id===e.pointerId) { wrap.scrollLeft=workspacePan.left-(e.clientX-workspacePan.x);wrap.scrollTop=workspacePan.top-(e.clientY-workspacePan.y);return; }
    var r = canvas.getBoundingClientRect(), p = { x: (e.clientX - r.left)/workspaceZoom, y: (e.clientY - r.top)/workspaceZoom };
    if (!drag) {
      if (mode !== "arrange") { canvas.style.cursor = ""; return; }
      if(onCanvasTitle(p)) {canvas.style.cursor='grab';return;}
      var hov = showCfg && selected && attachmentChipAt(selected,p) ? "pointer" : resizeCursor(resizeHandleAt(selected, p));
      for (var hi = 0; hi < items.length; hi++) {
        if (!hov && items[hi].layout && dividerAt(items[hi], p)) { hov = "ew-resize"; break; }
      }
      if (!hov && showCfg && selected && perimChipAt(selected, p)) hov = "pointer";
      if (!hov && showCfg && selected && selected.layout && selected.layout.type === "matrix" && matrixGutterAt(selected, p)) hov = "pointer";
      canvas.style.cursor = hov;
      return;
    }
    if (drag.t === 'canvas-move') {var previousX=stage.x,previousY=stage.y;stage.x=Math.max(24,Math.round(p.x-drag.dx));stage.y=Math.max(44,Math.round(p.y-drag.dy));items.filter(function(it){return it.workspaceItem;}).forEach(function(it){var dx=previousX-stage.x,dy=previousY-stage.y;it.x+=dx;it.y+=dy;if(it.layout)carryMembers(it,dx,dy);});fit();return;}
    if (drag.t === "divider") { dragDivider(drag, p); return; }
    if (drag.t === "stage") {
      stage.w = Math.max(320, sn(p.x - stage.x)); stage.h = Math.max(240, sn(p.y - stage.y)); applyBaseScaffold(); fit(); save();
    } else if (drag.t === "move") {
      var nx = sn(p.x - stage.x - drag.dx);
      var ny = sn(p.y - stage.y - drag.dy);
      updateAlignment({x:nx,y:ny,w:drag.it.w,h:drag.it.h,parent:drag.it.parent, _source:drag.it});
      alignmentGuides.forEach(function(guide) { if (guide.axis==='x') nx+=guide.delta; else ny+=guide.delta; });
      if (nx !== drag.it.x || ny !== drag.it.y) drag.moved = true;
      if (drag.it.layout) carryMembers(drag.it, nx - drag.it.x, ny - drag.it.y);
      drag.it.x = nx; drag.it.y = ny;
      if(drag.it.parent) {
        var dragParent=byId(drag.it.parent), parentBounds=dragParent && bodyOf(dragParent);
        if(parentBounds && !K.contains({x:stage.x+parentBounds.x,y:stage.y+parentBounds.y,w:parentBounds.w,h:parentBounds.h},p)) adopt(drag.it,null);
      }
      var pointerOutside=p.x<stage.x || p.y<stage.y || p.x>stage.x+stage.w || p.y>stage.y+stage.h;
      if(pointerOutside && !drag.it.parent)drag.it.workspaceItem=true;
      else if(!pointerOutside)drag.it.workspaceItem=false;
      NCTModules.writeData(items,dataStore,drag.it,nx,'x'); NCTModules.writeData(items,dataStore,drag.it,ny,'y');
      NCTAttachments.updateOffsets(items,drag.it);
      resolveAttachments();
      dropPreview = drag.moved ? previewDrop(p, drag.it, null) : null;
      save(); refreshInspector();
    } else if (drag.t === "resize") {
      var ri = drag.it, rp = ri.layout;
      if (!drag.handle) {
        ri.w = Math.max(60, sn(p.x - stage.x - ri.x));
        ri.h = Math.max(40, sn(p.y - stage.y - ri.y));
        if (ri.parent) { var PL = byId(ri.parent); if (PL) relayout(PL); }
      } else {
        var original = drag.start, dx = p.x - drag.pointer.x, dy = p.y - drag.pointer.y, h = drag.handle;
        var bounds = NCTLayout.resizedRect(original, h, dx, dy, sn), right = original.x + original.w;
        var oldX = ri.x, oldY = ri.y;
        ri.x = bounds.x; ri.y = bounds.y; ri.w = bounds.w; ri.h = bounds.h;
        if (rp) carryMembers(ri, ri.x - oldX, ri.y - oldY);
        if (rp && (h.indexOf("n") >= 0 || h.indexOf("s") >= 0)) rp.fixed = true;
        if (rp && rp.type === "matrix" && rp.mode === "fixed") {
          var cell = Math.max(8, Math.round(rp.cell) || 72);
          if (h.indexOf("e") >= 0 || h.indexOf("w") >= 0) {
            rp.columns = Math.max(1, Math.min(12, Math.round((ri.w - 16 + (rp.gutter || 0)) / (cell + (rp.gutter || 0)))));
            ri.w = Math.max(60, 16 + rp.columns * cell + (rp.gutter || 0) * (rp.columns - 1));
            if (h.indexOf("w") >= 0) ri.x = right - ri.w;
          }
        }
        if (rp) relayout(ri);
        else if (ri.parent) { var owner=byId(ri.parent); if(owner) relayout(owner); }
      }
      updateAlignment(ri,drag.handle || 'se');
      save(); refreshInspector();
    } else if (drag.t === "use") {
      if (drag.start && Math.hypot(p.x-drag.start.x,p.y-drag.start.y)>6) drag.moved=true;
      if (drag.it.ctl && drag.it.ctl.move) {var scroll=scrollOffset(drag.it);NCTControlPresentation.pointer(drag.it.ctl,"move",{ x: stage.x + drag.it.x, y: stage.y + drag.it.y, w: drag.it.w, h: drag.it.h },drag.it.presentation,{x:p.x+scroll.x,y:p.y+scroll.y});}
    }
  });
  window.addEventListener("pointerup", function (e) {
    if(workspacePan && workspacePan.id===e.pointerId) {workspacePan=null;canvas.style.cursor='';}
    if(drag && drag.t==='canvas-move') {save();canvas.style.cursor='';}
    if (drag && drag.t === "use" && mode === "play") {
      if(drag.it.ctl && drag.it.ctl.up)drag.it.ctl.up();
      if(drag.it.ctl && (drag.it.ctl.snapshot || drag.it.ctl.kind==='numeric-stepper'||drag.it.ctl.kind==='slider-field')) save();
      var bounds=canvas.getBoundingClientRect(), point={x:(e.clientX-bounds.left)/workspaceZoom,y:(e.clientY-bounds.top)/workspaceZoom};
      var destination=hit(point);
      if (drag.moved && destination && destination!==drag.it && NCTModules.accepts(destination,drag.it)) {
        canvas.dispatchEvent(new CustomEvent("nct-drop",{detail:{source:drag.it.id,target:destination.id,kind:drag.it.kind}}));
      } else if (!drag.moved && destination===drag.it) { NCTModules.activate(drag.it,items); items.forEach(function(obj){NCTModules.writeData(items,dataStore,obj,!obj.hidden,'visible');}); save(); refreshInspector(); }
    }
    if (drag && drag.t === "move" && drag.moved && mode === "arrange") {
      var r = canvas.getBoundingClientRect();
      var p = { x: ((e.clientX || 0) - r.left)/workspaceZoom, y: ((e.clientY || 0) - r.top)/workspaceZoom };
      var empty = drag.it.ctl && !drag.it.layout ? emptySlotAt(p,drag.it.id) : null;
      if (empty) {
        var source=drag.it, oldParent=source.parent && byId(source.parent);
        source.x=drag.originalX; source.y=drag.originalY;
        syncRecordFromItem(source);
        currentDoc().moveComponent(source.boxId,empty.boxId);
        NCTLayoutBox.transfer(items,source,empty);
        // The dragged component's temporary source box is no longer needed.
        // Keep the destination box (and its geometry) as the sole owner.
        var sourceBox=currentDoc().hierarchy.boxes[source.boxId];
        if(sourceBox && !sourceBox.children.length){
          items.forEach(function(item){if(item.attachments)item.attachments=item.attachments.filter(function(link){if(link.target===source.id)link.target=empty.id;return link.target!==item.id;});});
          currentDoc().removeSubtree(source.boxId);
          if(oldParent && oldParent.members)oldParent.members=oldParent.members.filter(function(id){return id!==source.id;});
          items=items.filter(function(item){return item!==source;});
        }
        if(oldParent)relayout(oldParent);
        selectItem(empty);save();refreshInspector();
        drag=null;dropPreview=null;alignmentGuides=[];document.getElementById("ghost").style.display="none";
        return;
      }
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
    drag = null; dropPreview = null; alignmentGuides = []; document.getElementById("ghost").style.display = "none";
  });

  // palette: click to place, drag with ghost to drop.
  // Each card shows a thumbnail preview rendered by the control's own draw().
  var pal = document.getElementById("pal"), ghost = document.getElementById("ghost"), gKind = null, gDown = null;
  var lastGroup = "", groupHost = null;
  var sizeParent=document.getElementById("drop-size-parent"), dropSizeKey="nctg-drop-size-parent";
  try { sizeParent.checked=localStorage.getItem(dropSizeKey)==="true"; } catch(e) { /* default off */ }
  sizeParent.addEventListener("change",function(){try{localStorage.setItem(dropSizeKey,String(sizeParent.checked));}catch(e){ /* session-only */ }});
  var drawThumb = NCTPaletteThumbnails.draw;
  function stockPresentation(d) {
    if(!d.make)return null;
    var p=NCTStockComponentConfig.settings(d), control=d.make();
    return {orientation:p.orientation,labelPosition:p.labelPosition,labelText:p.labelText || '',text:p.text,aspect:p.aspect,options:p.options,style:p.style || null};
  }
  function configuredDimensions(d) {
    var dims=NCTStockComponentConfig.dimensions(d), p=stockPresentation(d);
    if(p && d.kind==='slider-field' && p.orientation==='vertical')return {dw:dims.dw,dh:Math.max(120,dims.dh)};
    if(p && ((d.kind==='fader' && p.orientation==='horizontal') || (d.kind==='trim' && p.orientation==='vertical'))) return {dw:dims.dh,dh:dims.dw};
    return dims;
  }
  KINDS.forEach(function (d) {
    var grp = d.group || "CONTROL PALETTE";
    if (grp !== lastGroup) {
      groupHost=document.createElement("details");groupHost.className="palette-section";groupHost.dataset.category=grp;groupHost.open=true;
      var hh=document.createElement("summary");hh.appendChild(document.createTextNode(grp));var groupGallery=document.createElement('button');groupGallery.type='button';groupGallery.className='gallery-trigger';groupGallery.textContent='Gallery';groupGallery.setAttribute('aria-label',grp+' gallery');groupGallery.addEventListener('click',function(e){e.preventDefault();e.stopPropagation();openGallery(this.parentNode.parentNode.dataset.category);});hh.appendChild(groupGallery);groupHost.appendChild(hh);pal.appendChild(groupHost);lastGroup=grp;
    }
    var el = document.createElement("div");
    el.className = "card"; el.innerHTML = "<div class=\"card-title\"><b></b><button type=\"button\" class=\"gallery-trigger\">Gallery</button></div><canvas class=\"thumb\"></canvas><span></span>";
    el.querySelector("b").textContent = d.label;
    var galleryButton=el.querySelector('.gallery-trigger');galleryButton.setAttribute('aria-label',d.label+' style gallery');galleryButton.addEventListener('pointerdown',function(e){e.stopPropagation();});galleryButton.addEventListener('click',function(e){e.stopPropagation();openGallery(null,d);});
    drawThumb(el.querySelector("canvas"), d);
    el.querySelector("span").textContent = d.dw + "×" + d.dh;
    if(d.make) {
      var config=document.createElement('div');config.className='card-config';
      function refreshThumb(){var dims=configuredDimensions(d);el.querySelector('span').textContent=dims.dw+'×'+dims.dh;drawThumb(el.querySelector('canvas'),Object.assign({},d,dims,{presentation:stockPresentation(d)}));}
      function row(title,control){var label=document.createElement('label');var caption=document.createElement('span');caption.textContent=title;label.appendChild(caption);label.appendChild(control);config.appendChild(label);}
      function selectSetting(title,key,values){var sel=document.createElement('select');sel.setAttribute('aria-label',d.label+' '+title);values.forEach(function(v){var opt=document.createElement('option');opt.value=v;opt.textContent=v[0].toUpperCase()+v.slice(1);sel.appendChild(opt);});sel.value=NCTStockComponentConfig.settings(d)[key] || values[0];sel.addEventListener('change',function(){NCTStockComponentConfig.set(d,key,sel.value);refreshThumb();});row(title,sel);}
      function inputSetting(title,key,fallback,convert){var input=document.createElement('input');input.type='text';input.setAttribute('aria-label',d.label+' '+title);var v=NCTStockComponentConfig.settings(d)[key];input.value=Array.isArray(v)?v.join(', '):(v === undefined ? fallback : v);input.addEventListener('change',function(){var value=convert?convert(input.value):input.value;NCTStockComponentConfig.set(d,key,value);refreshThumb();});row(title,input);}
      if(d.kind==='fader'||d.kind==='trim'||d.kind==='slider-field') {
        var toggle=document.createElement('div');toggle.className='orientation';toggle.setAttribute('role','group');toggle.setAttribute('aria-label',d.label+' orientation');
        ['vertical','horizontal'].forEach(function(value){var button=document.createElement('button');button.type='button';button.textContent=value[0].toUpperCase()+value.slice(1);button.setAttribute('aria-pressed',String(NCTStockComponentConfig.settings(d).orientation===value));button.addEventListener('click',function(){NCTStockComponentConfig.set(d,'orientation',value);Array.prototype.forEach.call(toggle.children,function(b){b.setAttribute('aria-pressed',String(b===button));});refreshThumb();});toggle.appendChild(button);});row('Orientation',toggle);
      }
      selectSetting('Label','labelPosition',['none','above','left','right','below']);
      var sample=d.make();
      inputSetting('Label text','labelText',sample.label || d.label);
      if(sample.kind==='text')inputSetting('Text','text',sample.text);
      if(sample.kind==='image')selectSetting('Aspect','aspect',['16:9','4:3','1:1']);
      if(sample.kind==='seg')inputSetting('Options','options',sample.options.join(', '),function(v){return v.split(',').map(function(x){return x.trim();}).filter(Boolean).slice(0,16);});
      config.addEventListener('pointerdown',function(e){e.stopPropagation();});config.addEventListener('click',function(e){e.stopPropagation();});config.addEventListener('contextmenu',function(e){e.stopPropagation();});el.appendChild(config);refreshThumb();
    }
    el.addEventListener("pointerdown", function (e) { if(e.button!==0)return; gKind = d.kind; gDown = { x: e.clientX, y: e.clientY }; });
    el.addEventListener("contextmenu",function(e){e.preventDefault();gKind=null;gDown=null;NCTStockComponentConfig.open(d,e.clientX,e.clientY);});
    groupHost.appendChild(el);
  });
  var gallery=document.createElement('section');gallery.className='gallery-overlay';gallery.hidden=true;gallery.setAttribute('aria-label','Component gallery');gallery.innerHTML='<div class="gallery-header"><h2></h2><button type="button" class="gallery-back" hidden>Back</button><button type="button" class="gallery-close" aria-label="Close gallery">Close</button></div><div class="gallery-grid"></div>';document.getElementById('workspace-shell').appendChild(gallery);
  var galleryGroup=null;
  var libraryGallery=document.createElement('button');libraryGallery.type='button';libraryGallery.className='gallery-trigger';libraryGallery.textContent='Gallery';libraryGallery.setAttribute('aria-label','Component Library gallery');libraryGallery.addEventListener('click',function(e){e.preventDefault();e.stopPropagation();openGallery('All components');});document.querySelector('#sidebar > details.library > summary').appendChild(libraryGallery);
  function openGallery(group,component) {
    if(group)galleryGroup=group;gallery.hidden=false;gallery.querySelector('h2').textContent=component?component.label+' styles'+(component.classification?' · '+component.classification.control+' / '+component.classification.form:''):galleryGroup;
    var back=gallery.querySelector('.gallery-back');back.hidden=!component || !galleryGroup;var grid=gallery.querySelector('.gallery-grid');grid.replaceChildren();
    var options=component?(component.make?Object.keys(NCTStudioThemes.themes):[]):KINDS.filter(function(d){return galleryGroup==='All components' || (d.group || 'CONTROL PALETTE')===galleryGroup;});
    if(component && !component.make){var message=document.createElement('p');message.textContent='Style variations are not available for this layout yet.';grid.appendChild(message);}
    options.forEach(function(option){var d=component || option, button=document.createElement('button');button.type='button';button.className='gallery-card';var name=document.createElement('strong');name.textContent=component?NCTStudioThemes.themes[option].label:d.label;button.appendChild(name);var thumb=document.createElement('canvas');button.appendChild(thumb);grid.appendChild(button);
      var presentation=stockPresentation(d);if(component && presentation)presentation.style=option;
      drawThumb(thumb,Object.assign({},d,configuredDimensions(d),{presentation:presentation}));
      if(component){button.setAttribute('aria-pressed',String((NCTStockComponentConfig.settings(d).style || NCTStudioThemes.get().id)===option));button.addEventListener('click',function(){NCTStockComponentConfig.set(d,'style',option);Array.from(pal.querySelectorAll('.card')).forEach(function(card,i){if(KINDS[i]===d)drawThumb(card.querySelector('canvas'),Object.assign({},d,configuredDimensions(d),{presentation:stockPresentation(d)}));});openGallery(null,d);});}
      else button.addEventListener('click',function(){openGallery(null,d);});
    });
  }
  gallery.querySelector('.gallery-close').addEventListener('click',function(){gallery.hidden=true;galleryGroup=null;});gallery.querySelector('.gallery-back').addEventListener('click',function(){openGallery(galleryGroup);});
  document.addEventListener('keydown',function(e){if(e.key==='Escape' && !gallery.hidden){gallery.hidden=true;galleryGroup=null;}});
  var libraryCategory=document.getElementById("library-category"), librarySearch=document.getElementById("library-search"),libraryFamily=document.getElementById('library-family'),libraryForm=document.getElementById('library-form'),libraryPurpose=document.getElementById('library-purpose');
  Array.from(new Set(KINDS.flatMap(function(d){return d.classification ? d.classification.purposes : [];}))).sort().forEach(function(value){var o=document.createElement('option');o.value=value;o.textContent=value[0].toUpperCase()+value.slice(1);libraryPurpose.appendChild(o);});
  [['family',libraryFamily],['form',libraryForm]].forEach(function(pair){Array.from(new Set(KINDS.map(function(d){return d.classification && d.classification[pair[0]];}).filter(Boolean))).sort().forEach(function(value){var o=document.createElement('option');o.value=value;o.textContent=value;pair[1].appendChild(o);});});
  var libraryEmpty=document.createElement("div"), savedSectionOpen=null;
  libraryEmpty.id="library-empty";libraryEmpty.hidden=true;libraryEmpty.setAttribute("role","status");libraryEmpty.textContent="No components match your filters.";pal.appendChild(libraryEmpty);
  Array.from(new Set(KINDS.map(function(d){return d.group || "CONTROL PALETTE";}))).forEach(function(group){
    var option=document.createElement("option");option.value=group;option.textContent=group;libraryCategory.appendChild(option);
  });
  function filterLibrary() {
    var category=libraryCategory.value, query=librarySearch.value, filtering=category!=="all" || !!query.trim() || libraryFamily.value!=='all' || libraryForm.value!=='all' || libraryPurpose.value!=='all';
    var sections=Array.from(pal.querySelectorAll(".palette-section"));
    if(filtering && !savedSectionOpen)savedSectionOpen=sections.map(function(section){return section.open;});
    var count=0,cards=pal.querySelectorAll(".card");
    Array.prototype.forEach.call(cards,function(card,i){var c=KINDS[i].classification || {};var visible=NCTLibraryFilter.matches(KINDS[i],category,query) && (libraryFamily.value==='all'||c.family===libraryFamily.value) && (libraryForm.value==='all'||c.form===libraryForm.value) && (libraryPurpose.value==='all'||(c.purposes || []).indexOf(libraryPurpose.value)>=0);card.hidden=!visible;if(visible)count++;});
    sections.forEach(function(section,i){var visible=Array.prototype.some.call(section.querySelectorAll(".card"),function(card){return !card.hidden;});section.hidden=!visible;if(filtering && visible)section.open=true;else if(!filtering && savedSectionOpen)section.open=savedSectionOpen[i];});
    if(!filtering)savedSectionOpen=null;
    libraryEmpty.hidden=count>0;
  }
  librarySearch.addEventListener("input",filterLibrary);
  libraryCategory.addEventListener("change",filterLibrary);
  libraryFamily.addEventListener('change',filterLibrary);libraryForm.addEventListener('change',filterLibrary);
  libraryPurpose.addEventListener('change',filterLibrary);
  // Component themes affect both existing canvas controls and palette previews.
  var themeSelect=document.getElementById("component-theme");
  themeSelect.value=NCTStudioThemes.get().id;
  document.documentElement.dataset.theme=themeSelect.value;
  themeSelect.addEventListener("change",function(){
    NCTStudioThemes.set(themeSelect.value);
    document.documentElement.dataset.theme=themeSelect.value;
    Array.prototype.forEach.call(pal.querySelectorAll(".card"),function(card,i){
      if(KINDS[i]) drawThumb(card.querySelector("canvas"),Object.assign({},KINDS[i],configuredDimensions(KINDS[i]),{presentation:stockPresentation(KINDS[i])}));
    });
  });
  // re-render once webfonts arrive so thumb labels use the real typefaces
  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(function () {
      var cards = pal.querySelectorAll(".card");
      Array.prototype.forEach.call(cards, function (card, i) {
        if (KINDS[i]) drawThumb(card.querySelector("canvas"), Object.assign({},KINDS[i],configuredDimensions(KINDS[i]),{presentation:stockPresentation(KINDS[i])}));
      });
    });
  }
  window.addEventListener("pointermove", function (e) {
    if (!gKind || !gDown) return;
    if (Math.hypot(e.clientX - gDown.x, e.clientY - gDown.y) < 6) return;
    var d = KINDS.filter(function (k) { return k.kind === gKind; })[0];
    ghost.style.display = "block";
    var dims=configuredDimensions(d);
    ghost.style.width = dims.dw + "px"; ghost.style.height = dims.dh + "px";
    ghost.style.left = (e.clientX - dims.dw / 2) + "px"; ghost.style.top = (e.clientY - 20) + "px";
    var bounds = canvas.getBoundingClientRect();
    var previewPoint={x:(e.clientX-bounds.left)/workspaceZoom,y:(e.clientY-bounds.top)/workspaceZoom};
    dropPreview = e.clientX >= bounds.left && e.clientX <= bounds.right && e.clientY >= bounds.top && e.clientY <= bounds.bottom && K.contains(stageRect(),previewPoint)
      ? previewDrop(previewPoint, null, Object.assign({},d,dims)) : null;
  });
  window.addEventListener("pointerup", function (e) {
    if (gKind && ghost.style.display === "block") {
      var r = canvas.getBoundingClientRect();
      if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) {
        var s = toStage({ x: e.clientX, y: e.clientY });
        var d2 = KINDS.filter(function (k) { return k.kind === gKind; })[0];
        var dims2=configuredDimensions(d2), preview=dropPreview;
        var point={x:(e.clientX-r.left)/workspaceZoom,y:(e.clientY-r.top)/workspaceZoom};
        var slot=d2.make && !d2.template ? emptySlotAt(point,null) : null;
        if(slot) {
          insertIntoBox(slot,gKind,stockPresentation(d2));
          gKind=null;gDown=null;dropPreview=null;ghost.style.display="none";
          return;
        }
        var onWorkspace=!K.contains(stageRect(),point);
        if(onWorkspace && currentCanvas()) {
          var workspaceItem=place(gKind,s.x-dims2.dw/2,s.y-20,dims2.dw,dims2.dh,true,{presentation:stockPresentation(d2),workspaceItem:true});
          if(workspaceItem){workspaceItem.workspaceItem=true;save();refreshInspector();}
          gKind=null;gDown=null;dropPreview=null;ghost.style.display='none';return;
        }
        var it2 = place(gKind, Math.max(0, s.x - dims2.dw / 2), Math.max(0, s.y - 20), dims2.dw, dims2.dh,false,{presentation:stockPresentation(d2)});
        if (it2) {
          var pt2 = { x: (e.clientX - r.left)/workspaceZoom, y: (e.clientY - r.top)/workspaceZoom };
          var L2 = layoutAt(pt2, it2);
          if (L2) {
            var colP = columnAt(L2, pt2);
            if (L2.layout.type === 'columns' || L2.layout.type === 'masonry' || L2.layout.type === 'stagger') it2.columnSlot = colP;
            adopt(it2, L2, slotRefAt(L2, pt2, it2.id));
          }
          if(sizeParent.checked) {
            var bounds=L2 ? bodyOf(L2) : {x:0,y:0,w:stage.w,h:stage.h};
            if(L2 && preview && preview.target===L2 && preview.slot && /^(columns|masonry|stagger|matrix)$/.test(L2.layout.type)) {
              bounds={x:preview.slot.x,y:bounds.y,w:preview.slot.w,h:bounds.h};
              if(L2.layout.type==='matrix') bounds=preview.slot;
            }
            var dx=bounds.x-it2.x,dy=bounds.y-it2.y;
            if(it2.layout)carryMembers(it2,dx,dy);
            it2.x=bounds.x;it2.y=bounds.y;it2.w=bounds.w;it2.h=bounds.h;
            if(it2.layout) NCTLayout.relayoutTree(it2,{items:items});
            save();refreshInspector();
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
    var dims=configuredDimensions(d);
    place(d.kind, 24 + cascade * 20, 24 + cascade * 20, dims.dw, dims.dh,false,{presentation:stockPresentation(d)});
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
    var sections = [{ id: "scene", title: "SCENE", icon: "icons/canvas-containers.png", summary: presetLabel(), build: buildSceneBody }];
    var accOpts = { orientation: "vertical", openMode: "multiple", onToggle: refreshInspector };
    if(!selected && currentCanvas()) sections.push({id:'canvas-properties',title:'CANVAS',summary:currentCanvas().name,build:function(body){
      var c=currentCanvas();
      function row(label,value,type,change){var el=document.createElement('label'),caption=document.createElement('span'),input=document.createElement('input');caption.textContent=label;input.type=type;input.value=value;input.setAttribute('aria-label','Canvas '+label);if(type==='number'){input.step='any';}input.addEventListener('change',function(){change(input.value);save();fit();renderCanvasControls();refreshInspector();});el.appendChild(caption);el.appendChild(input);body.appendChild(el);}
      row('Name',c.name,'text',function(v){c.name=v.trim()||'Canvas';});row('Export target',c.exportTarget||'','text',function(v){c.exportTarget=v.trim()||null;});
      row('Inset',c.inset,'number',function(v){var n=Number(v);if(Number.isFinite(n)&&n>=0){c.inset=n;applyBaseScaffold();}});
      [['X','x',24],['Y','y',44],['Width','w',320],['Height','h',240]].forEach(function(a){row(a[0],stage[a[1]],'number',function(v){var n=Number(v);if(Number.isFinite(n)&&n>=a[2]){stage[a[1]]=n;if(a[1]==='w'||a[1]==='h')applyBaseScaffold();}});});
      var scaffold=document.createElement('label'),select=document.createElement('select');scaffold.textContent='Layout';select.setAttribute('aria-label','Canvas layout');[['none','Free placement'],['flow','Flow'],['stack','Stack'],['columns','Columns']].forEach(function(entry){var o=document.createElement('option');o.value=entry[0];o.textContent=entry[1];select.appendChild(o);});select.value=c.baseLayoutScaffold?c.baseLayoutScaffold.config.type:'none';select.addEventListener('change',function(){setCanvasScaffold(select.value);});scaffold.appendChild(select);body.appendChild(scaffold);
    }});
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
      var nameRow=document.createElement('label'),nameInput=document.createElement('input');nameRow.textContent='Name';nameInput.type='text';nameInput.value=it.label;nameInput.setAttribute('aria-label','Object name');nameInput.addEventListener('change',function(){it.label=nameInput.value.trim()||it.label;save();refreshInspector();});nameRow.appendChild(nameInput);body.appendChild(nameRow);
      var identity=document.createElement('div');identity.className='hint';identity.textContent='Box: '+it.boxId+(it.componentId?' · Component: '+it.componentId:'');body.appendChild(identity);
    }});
    if(it.ctl)sections.push({id:'presentation',title:'PRESENTATION',summary:(it.presentation && it.presentation.style)||'Theme default',build:function(body){
      var presentation=it.presentation || (it.presentation={});
      function choice(label,key,entries){var row=document.createElement('label'),select=document.createElement('select');row.textContent=label;select.setAttribute('aria-label',label);entries.forEach(function(entry){var o=document.createElement('option');o.value=entry[0];o.textContent=entry[1];select.appendChild(o);});select.value=presentation[key]||entries[0][0];select.addEventListener('change',function(){presentation[key]=select.value||null;NCTControlPresentation.apply(it.ctl,presentation);save();refreshInspector();});row.appendChild(select);body.appendChild(row);}
      choice('Style','style',[['','Theme default'],['shaded','Shaded'],['flat','Flat']]);
      choice('Label position','labelPosition',[['none','None'],['above','Above'],['left','Left'],['right','Right'],['below','Below']]);
      var row=document.createElement('label'),input=document.createElement('input');row.textContent='Label text';input.type='text';input.value=presentation.labelText||'';input.setAttribute('aria-label','Label text');input.addEventListener('change',function(){presentation.labelText=input.value;save();refreshInspector();});row.appendChild(input);body.appendChild(row);
      if(['fader','trim','slider-field'].indexOf(it.ctl.kind)>=0)choice('Orientation','orientation',it.ctl.kind==='fader'?[['vertical','Vertical'],['horizontal','Horizontal']]:[['horizontal','Horizontal'],['vertical','Vertical']]);
      var def=kindOf(it.kind),c=def && def.classification;if(c){var info=document.createElement('div');info.className='hint';info.textContent=[c.family,c.control,c.form,c.behavior].filter(Boolean).join(' · ');body.appendChild(info);}
    }});
    sections.push({ id: "geometry", title: "GEOMETRY", icon: "icons/ruler.png",
      summary: Math.round(it.x) + "," + Math.round(it.y) + " " + Math.round(it.w) + "×" + Math.round(it.h),
      build: function (body) {
        if (p) {
          numRow(body, "X", -1200, 1200, function () { return it.x; }, function (v) { var d = v - it.x; it.x = v; carryMembers(it,d,0); NCTAttachments.updateOffsets(items,it); resolveAttachments(); });
          numRow(body, "Y", -900, 900, function () { return it.y; }, function (v) { var d = v - it.y; it.y = v; carryMembers(it,0,d); NCTAttachments.updateOffsets(items,it); resolveAttachments(); });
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
    if(it.ctl && it.ctl.generalControl && it.ctl.configFields().length)sections.push({id:'general-settings',title:'CONTROL SETTINGS',summary:it.label,build:function(body){
      var ctl=it.ctl,state=ctl.snapshot();ctl.configFields().forEach(function(key){var row=document.createElement('label'),caption=document.createElement('span'),input;caption.textContent=key.replace(/([A-Z])/g,' $1').replace(/^./,function(c){return c.toUpperCase();});row.appendChild(caption);
        if(key==='dateMode'){input=document.createElement('select');[['date','Date'],['time','Time'],['month','Month'],['datetime-local','Date and time']].forEach(function(pair){var o=document.createElement('option');o.value=pair[0];o.textContent=pair[1];input.appendChild(o);});}
        else if(Array.isArray(state[key])){input=document.createElement('textarea');input.rows=4;input.value=state[key].join('\n');input.title='One entry per line';}
        else {input=document.createElement('input');input.type=typeof state[key]==='boolean'?'checkbox':typeof state[key]==='number'?'number':key==='color'?'color':'text';if(input.type==='number')input.step='any';}
        input.setAttribute('aria-label',it.label+' '+caption.textContent);if(input.type==='checkbox')input.checked=state[key];else if(!Array.isArray(state[key]))input.value=state[key];
        input.addEventListener('change',function(){var updated=ctl.snapshot(),value=input.type==='checkbox'?input.checked:Array.isArray(state[key])?input.value.split('\n').filter(function(v){return v.trim();}):input.type==='number'?Number(input.value):input.value;if(typeof value==='number'&&!Number.isFinite(value))return;if((key==='min'&&value>=updated.max)||(key==='max'&&value<=updated.min)){input.value=state[key];return;}updated[key]=value;ctl.restore(updated);save();refreshInspector();});row.appendChild(input);body.appendChild(row);
      });
    }});
    if(it.ctl && !it.ctl.generalControl && it.ctl.snapshot && it.ctl.restore && Object.keys(it.ctl.snapshot()).some(function(k){return ['min','max','step','options'].indexOf(k)>=0;})) sections.push({id:'gallery-control',title:'CONTROL SETTINGS',summary:it.ctl.kind,build:function(body){
      var ctl=it.ctl,state=ctl.snapshot();
      Object.keys(state).forEach(function(key){
        if(['columns','rows','selected','checked','value','low','high','cells','values','x','y','points','samples','shape'].indexOf(key)>=0)return;
        var row=document.createElement('label'),name=document.createElement('span');name.textContent=key[0].toUpperCase()+key.slice(1);row.appendChild(name);
        var input=document.createElement('input');input.type=Array.isArray(state[key])?'text':'number';input.step='any';input.value=Array.isArray(state[key])?state[key].join(', '):state[key];input.setAttribute('aria-label',it.label+' '+key);
        input.addEventListener('change',function(){var updated=ctl.snapshot();if(Array.isArray(state[key])){var values=input.value.split(',').map(function(v){return v.trim();}).filter(Boolean);if(!values.length){input.value=state[key].join(', ');return;}updated[key]=values;updated.selected=Math.min(updated.selected||0,values.length-1);}else {var v=Number(input.value);if(!Number.isFinite(v)||(key==='columns'||key==='rows')&&(v<1||v>16)||(key==='step'&&v<=0)||(key==='min'&&v>=updated.max)||(key==='max'&&v<=updated.min)){input.value=state[key];return;}updated[key]=(key==='columns'||key==='rows')?Math.round(v):v;if(updated.value!==undefined)updated.value=Math.max(updated.min,Math.min(updated.max,updated.value));}ctl.restore(updated);save();refreshInspector();});
        row.appendChild(input);body.appendChild(row);
      });
    }});
    if(it.ctl && (it.ctl.kind==='numeric-stepper'||it.ctl.kind==='slider-field')) sections.push({id:'combination',title:'VALUE CONTROL',summary:it.ctl.kind==='slider-field'?it.ctl.orientation:'stepper',build:function(body){
      var ctl=it.ctl;
      if(ctl.kind==='slider-field') {
        var orient=document.createElement('label');orient.textContent='Arrangement';var select=document.createElement('select');select.setAttribute('aria-label','Group arrangement');
        ['horizontal','vertical'].forEach(function(v){var option=document.createElement('option');option.value=v;option.textContent=v[0].toUpperCase()+v.slice(1);option.selected=ctl.orientation===v;select.appendChild(option);});
        select.addEventListener('change',function(){setGroupOrientation(it,select.value);save();refreshInspector();});orient.appendChild(select);body.appendChild(orient);
        var label=document.createElement('label');label.textContent='Label';var input=document.createElement('input');input.type='text';input.value=ctl.label;input.setAttribute('aria-label','Group label');input.addEventListener('change',function(){ctl.label=input.value;save();refreshInspector();});label.appendChild(input);body.appendChild(label);
      }
      var unitRow=document.createElement('label');unitRow.textContent='Unit';var unitInput=document.createElement('input');unitInput.type='text';unitInput.value=ctl.unit;unitInput.setAttribute('aria-label','Value unit');unitInput.addEventListener('change',function(){ctl.unit=unitInput.value;save();refreshInspector();});unitRow.appendChild(unitInput);body.appendChild(unitRow);
      ['min','max','step'].forEach(function(key){var row=document.createElement('label');row.textContent=key[0].toUpperCase()+key.slice(1);var input=document.createElement('input');input.type='number';input.step='any';input.value=ctl[key];input.setAttribute('aria-label','Value '+key);input.addEventListener('change',function(){var n=Number(input.value),a=key==='min'?n:ctl.min,b=key==='max'?n:ctl.max,st=key==='step'?n:ctl.step;if(!ctl.setRange(a,b,st))input.value=ctl[key];save();refreshInspector();});row.appendChild(input);body.appendChild(row);});
    }});
    sections.push({id:"modules",title:"MODULE ATTACHMENTS",icon:"icons/module-attachments.png",summary:(it.modules||[]).length+" attached",build:function(body){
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
    if (NCTAttachments.eligible(it)) sections.push({ id:"attachments", title:"EDGE ATTACHMENTS",icon:"icons/alignment-guides.png",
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
    if (p) sections.push({ id: "layout", title: "LAYOUT", icon: "icons/layout-boxes.png",
      summary: layoutSummary(it) + (p.fixed ? " · fixed" : " · auto"),
      build: function (body) {
        var sm = document.createElement("div"); sm.className = "hint";
        sm.textContent = layoutSummary(it) + (p.fixed ? " · fixed height" : " · auto height");
        body.appendChild(sm);
        var clipRow=document.createElement('label'),clipTitle=document.createElement('span'),clipSelect=document.createElement('select');
        clipTitle.textContent='Clipping';clipTitle.style.width='68px';clipSelect.setAttribute('aria-label','Container clipping mode');
        [['clip','Clip'],['scroll','Scroll']].forEach(function(entry){var option=document.createElement('option');option.value=entry[0];option.textContent=entry[1];clipSelect.appendChild(option);});
        clipSelect.value=p.clippingMode || 'clip';clipRow.appendChild(clipTitle);clipRow.appendChild(clipSelect);body.appendChild(clipRow);
        clipSelect.addEventListener('change',function(){p.clippingMode=clipSelect.value;save();refreshInspector();});
        if((p.clippingMode || 'clip')==='scroll') {
          var axesRow=document.createElement('label'),axesTitle=document.createElement('span'),axes=document.createElement('select');
          axesTitle.textContent='Scroll axis';axesTitle.style.width='68px';axes.setAttribute('aria-label','Container scroll axis');
          [['x','Horizontal'],['y','Vertical'],['both','Both']].forEach(function(entry){var option=document.createElement('option');option.value=entry[0];option.textContent=entry[1];axes.appendChild(option);});
          axes.value=p.scrollAxis || 'both';axes.addEventListener('change',function(){p.scrollAxis=axes.value;save();});axesRow.appendChild(axesTitle);axesRow.appendChild(axes);body.appendChild(axesRow);
          var scrollNotice=document.createElement('div');scrollNotice.className='hint';scrollNotice.textContent='In Play mode, scroll over this container to move its content.';body.appendChild(scrollNotice);
        }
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
        if (p.type === "baseline") numRow(body,"Grid",4,96,function(){return p.interval || 16;},function(v){p.interval=v;relayout(it);save();refreshInspector();});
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
          min: it.ctl && it.ctl.min, max: it.ctl && it.ctl.max, presentation:it.presentation,
          galleryState:it.ctl && it.ctl.snapshot ? it.ctl.snapshot() : null,
          combination:it.ctl && (it.ctl.kind==='numeric-stepper'||it.ctl.kind==='slider-field') ? {value:it.ctl.get(),min:it.ctl.min,max:it.ctl.max,step:it.ctl.step,orientation:it.ctl.orientation,label:it.ctl.label,unit:it.ctl.unit} : null });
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
  var alignmentButton=document.getElementById('alignment-guides');
  function syncAlignmentButton() { alignmentButton.classList.toggle('on',alignmentEnabled); alignmentButton.setAttribute('aria-pressed',String(alignmentEnabled)); }
  syncAlignmentButton();
  alignmentButton.addEventListener('click',function(){alignmentEnabled=!alignmentEnabled;alignmentGuides=[];syncAlignmentButton();try { localStorage.setItem('nctg-alignment-guides',alignmentEnabled?'on':'off'); } catch(e) {}});
  var edgeButton=document.getElementById('edge-construction');
  function syncEdgeButton() { edgeButton.classList.toggle('on',edgeConstructionEnabled); edgeButton.setAttribute('aria-pressed',String(edgeConstructionEnabled)); }
  syncEdgeButton();
  edgeButton.addEventListener('click',function(){edgeConstructionEnabled=!edgeConstructionEnabled;syncEdgeButton();try { localStorage.setItem('nctg-edge-construction',edgeConstructionEnabled?'on':'off'); } catch(e) {}});
  var dotGridButton=document.getElementById('canvas-dot-grid');
  function syncDotGridButton() { dotGridButton.classList.toggle('on',dotGridEnabled); dotGridButton.setAttribute('aria-pressed',String(dotGridEnabled)); }
  syncDotGridButton();
  dotGridButton.addEventListener('click',function(){dotGridEnabled=!dotGridEnabled;syncDotGridButton();try { localStorage.setItem('nctg-dot-grid',dotGridEnabled?'on':'off'); } catch(e) {}});
  var rulerButton=document.getElementById('canvas-ruler');
  function syncRulerButton() { rulerButton.classList.toggle('on',rulerEnabled); rulerButton.setAttribute('aria-pressed',String(rulerEnabled)); }
  syncRulerButton();
  rulerButton.addEventListener('click',function(){rulerEnabled=!rulerEnabled;syncRulerButton();try { localStorage.setItem('nctg-canvas-ruler',rulerEnabled?'on':'off'); } catch(e) {}});
  document.querySelector('.ruler-settings').addEventListener('toggle',function(){if(!this.open)return;var r=this.getBoundingClientRect(),panel=this.querySelector('.ruler-settings-panel');panel.style.top=r.bottom+'px';panel.style.left=Math.max(0,Math.min(r.left,window.innerWidth-200))+'px';});
  ['top','bottom','left'].forEach(function(side){['visible','numbers'].forEach(function(setting){var input=document.getElementById('ruler-'+side+'-'+setting),key=side+(setting==='visible'?'Visible':'Numbers');input.checked=rulerSettings[key];input.addEventListener('change',function(){rulerSettings[key]=input.checked;try{localStorage.setItem('nctg-workspace-rulers',JSON.stringify(rulerSettings));}catch(e){}});});});
  function setMode(m) {
    mode = m;
    document.getElementById("mArrange").classList.toggle("on", m === "arrange");
    document.getElementById("mPlay").classList.toggle("on", m === "play");
    hideFontCombo();syncCanvasPerimeter();
  }
  document.getElementById("mArrange").addEventListener("click", function () { setMode("arrange"); });
  document.getElementById("mPlay").addEventListener("click", function () { setMode("play"); });
  function setCfg(on) {
    showCfg = on;
    document.getElementById("cfgHide").classList.toggle("on", !on);
    document.getElementById("cfgShow").classList.toggle("on", on);
    if (!on) hideFontCombo();
    syncCanvasPerimeter();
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
    var rect=this.getBoundingClientRect();presetMenu.style.top=rect.bottom+'px';presetMenu.style.left=Math.max(0,Math.min(rect.left,window.innerWidth-200))+'px';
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
    if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || (e.target && e.target.isContentEditable)) return;
    if(e.code==='Space' && tag!=='BUTTON') {spacePan=true;e.preventDefault();return;}
    if(mode==='arrange' && canvasSelected && (e.key==='Delete'||e.key==='Backspace')) {
      e.preventDefault();var removed=activeCanvasId,index=projectCanvases.findIndex(function(c){return c.id===removed;});if(index<0)return;
      projectCanvases.splice(index,1);delete canvasDocs[removed];items=[];selected=null;selection.clear();canvasSelected=false;activeCanvasId=null;
      var next=projectCanvases[Math.min(index,projectCanvases.length-1)];if(next){activeCanvasId=next.id;uid=0;restoreCanvas(next);}save();fit();renderCanvasControls();refreshInspector();return;
    }
    if (!selected) return;
    if (e.key === "Delete" || e.key === "Backspace") {
      deleteItem(selected);
    } else if (mode === 'arrange' && e.key.indexOf("Arrow") === 0) {
      e.preventDefault();
      var oldX=selected.x,oldY=selected.y;
      var d = e.shiftKey ? 8 : 1;
      if (e.key === "ArrowLeft") selected.x = Math.max(0, selected.x - d);
      if (e.key === "ArrowRight") selected.x += d;
      if (e.key === "ArrowUp") selected.y = Math.max(0, selected.y - d);
      if (e.key === "ArrowDown") selected.y += d;
      if(selected.layout) carryMembers(selected,selected.x-oldX,selected.y-oldY);
      updateAlignment(selected); clearTimeout(alignmentTimer); alignmentTimer=setTimeout(function(){alignmentGuides=[];},900);
      save(); refreshInspector();
    }
  });

  function setupModulePalette() {
    var panel=document.getElementById('module-controls');
    Object.keys(NCTModules.definitions).forEach(function(type){
      var button=document.createElement('button');button.textContent=NCTModules.definitions[type].label;
      button.style.cssText='display:inline-block;margin:2px;background:#323335;color:#d8e2e7;border:1px solid #080909;border-radius:4px;padding:4px;cursor:grab;font-size:10px';
      var suppressClick=false;
      button.addEventListener('click',function(){if(suppressClick){suppressClick=false;return;} if(selected){NCTModules.add(selected,type);save();refreshInspector();}});
      button.addEventListener('pointerdown',function(e){
        var start={x:e.clientX,y:e.clientY};
        function up(event){ window.removeEventListener('pointerup',up); if(Math.hypot(event.clientX-start.x,event.clientY-start.y)<6)return;
          suppressClick=true; setTimeout(function(){suppressClick=false;},0);
          var rect=canvas.getBoundingClientRect(), point={x:(event.clientX-rect.left)/workspaceZoom,y:(event.clientY-rect.top)/workspaceZoom};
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
