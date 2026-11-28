/* Live document invariant audit for the NCTG GUI builder.
 * Pure logic (audit) plus a live hook (auditLive) that reads window.NCTG.
 * Load in the builder page, e.g.:
 *   await NCTDebug.load("../debug/doc-check.js"); NCTDocCheck.auditLive();
 * Classic script; no dependencies beyond the NCTG test hook. */
var NCTDocCheck = (function () {
  function audit(items, doc) {
    var snap = typeof doc.snapshot === "function" ? doc.snapshot() : doc;
    var boxes = {}, comps = {};
    (snap.boxes || []).forEach(function (b) { boxes[b.id] = b; });
    var compList = Array.isArray(snap.components) ? snap.components : Object.keys(snap.components || {}).map(function (k) { return snap.components[k]; });
    compList.forEach(function (r) { comps[r.id] = r; });
    var byId = {};
    items.forEach(function (it) { byId[it.id] = it; });
    function boxIdOf(itemId) { var it = byId[itemId]; return it ? it.boxId : null; }
    var out = { items: items.length, boxes: (snap.boxes || []).length, components: compList.length,
      geoMismatch: [], parentMismatch: [], orderMismatch: [], slotMismatch: [],
      compMismatch: [], orphanBoxes: [], missingBoxes: [], danglingComps: [], unattachedRecords: [] };
    items.forEach(function (it) {
      var b = boxes[it.boxId];
      if (!b) { out.missingBoxes.push(it.id); return; }
      if (!(b.rect.x === it.x && b.rect.y === it.y && b.rect.w === it.w && b.rect.h === it.h)) out.geoMismatch.push(it.id);
      var wantParent = it.parent == null ? null : boxIdOf(it.parent);
      if ((b.parentId || null) !== wantParent) out.parentMismatch.push(it.id);
      var wantSlot = it.columnSlot == null ? null : it.columnSlot;
      var gotSlot = Number.isInteger(b.columnSlot) ? b.columnSlot : null;
      if (wantSlot !== gotSlot) out.slotMismatch.push(it.id);
      var wantComp = it.componentId || null;
      if ((b.componentId || null) !== wantComp) out.compMismatch.push(it.id);
      if (wantComp && !comps[wantComp]) out.danglingComps.push(it.id);
    });
    Object.keys(boxes).forEach(function (id) {
      var used = items.some(function (it) { return it.boxId === id; });
      if (!used) out.orphanBoxes.push(id);
    });
    Object.keys(comps).forEach(function (id) {
      var used = items.some(function (it) { return it.componentId === id; }) ||
        Object.keys(boxes).some(function (bid) { return boxes[bid].componentId === id; });
      if (!used) out.unattachedRecords.push(id);
    });
    items.forEach(function (it) {
      if (!it.members) return;
      var hb = boxes[it.boxId];
      if (!hb) return;
      var want = it.members.map(boxIdOf);
      var got = (hb.children || []).slice();
      if (want.length !== got.length || want.some(function (id, i) { return id !== got[i]; })) out.orderMismatch.push(it.id);
    });
    out.clean = out.geoMismatch.length === 0 && out.parentMismatch.length === 0 &&
      out.orderMismatch.length === 0 && out.slotMismatch.length === 0 &&
      out.compMismatch.length === 0 && out.orphanBoxes.length === 0 &&
      out.missingBoxes.length === 0 && out.danglingComps.length === 0 &&
      out.unattachedRecords.length === 0;
    return out;
  }
  function auditLive() {
    if (!window.NCTG || !window.NCTG.doc) throw new Error("NCTG.doc unavailable — open the builder page first");
    return audit(window.NCTG.items, window.NCTG.doc);
  }
  return { audit: audit, auditLive: auditLive };
})();
