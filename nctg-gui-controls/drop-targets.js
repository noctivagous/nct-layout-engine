/* Pure drop-target calculations in canvas coordinates. */
var NCTBuilderDropTargets = (function () {
  // positional drop reference for order-driven layouts: the member id to
  // insert before (null = end), or undefined for slot/append layouts
  // (columns family, tabs, window). Matrix cells map to row-major member
  // order; flow/stack resolve reading order from live member rects.
  function slotRefAt(L, p, excludeId, items, stage) {
    if (!L || !L.layout) return undefined;
    var t = L.layout.type;
    var mems = NCTLayout.membersOf(items, L).filter(function (m) { return m.id !== excludeId; });
    if (t === "matrix") {
      var b = NCTLayout.bodyOf(L);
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
    if (t === "hstack") {
      var x=p.x-stage.x;
      for(var i=0;i<mems.length;i++) if(x<mems[i].x+mems[i].w/2)return mems[i].id;
      return null;
    }
    if (t === "stack" || t === "baseline") {
      var sr = mems.map(function (m) { return { y: m.y, h: m.h }; });
      var si = NCTLayout.stackRefIndex(sr, p.y - stage.y);
      return si >= mems.length ? null : mems[si].id;
    }
    return undefined;
  }
  function emptySlotAt(items, p, stage, excludeId, isVisible, depthOf) {
    var best=null,bestDepth=-1;
    items.forEach(function(it) {
      if(it.id===excludeId || it.kind!=='emptybox' || it.componentId || it.layout || !isVisible(it))return;
      var x=p.x-stage.x,y=p.y-stage.y;
      if(x<it.x || y<it.y || x>it.x+it.w || y>it.y+it.h)return;
      var depth=depthOf(it);
      if(depth>=bestDepth){best=it;bestDepth=depth;}
    });
    return best;
  }
  function headerAt(layouts,p,stage,mode,showCfg) {
    for(var i=layouts.length-1;i>=0;i--) {
      var it=layouts[i], height=it.layout.type==='window'?24:(mode==='arrange' && showCfg?20:0);
      if(height && p.x>=stage.x+it.x && p.x<=stage.x+it.x+it.w && p.y>=stage.y+it.y && p.y<=stage.y+it.y+height)return it;
    }
    return null;
  }
  return {slotRefAt:slotRefAt,emptySlotAt:emptySlotAt,headerAt:headerAt};
})();
