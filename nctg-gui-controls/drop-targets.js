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
    if (t === "stack") {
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
  return {slotRefAt:slotRefAt,emptySlotAt:emptySlotAt};
})();
