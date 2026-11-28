const fs = require('fs'), vm = require('vm'), assert = require('assert');
const ctx = {};
vm.runInNewContext(fs.readFileSync(__dirname + '/../web/nct-engine.js', 'utf8'), ctx);
vm.runInNewContext(fs.readFileSync(__dirname + '/../nctg-gui-controls/layout.js', 'utf8'), ctx);
const L = ctx.NCTLayout;

// column targets: inside a track wins, gutters and outside return null
const tracks = [{ l: 0, r: 100 }, { l: 108, r: 208 }, { l: 216, r: 316 }];
assert.equal(L.columnIndexAt(tracks, 50), 0);
assert.equal(L.columnIndexAt(tracks, 150), 1);
assert.equal(L.columnIndexAt(tracks, 300), 2);
assert.equal(L.columnIndexAt(tracks, 104), null);
assert.equal(L.columnIndexAt(tracks, 500), null);
console.log('Column target checks passed');

// matrix cells: 3x2 grid, body 400 wide -> cell 128, gutter/gap 8
const mp = { type: 'matrix', columns: 3, rows: 2, gutter: 8, gap: 8 };
assert.deepEqual(L.matrixCellAt(mp, 400, 10, 10), { r: 0, c: 0, index: 0 });
assert.deepEqual(L.matrixCellAt(mp, 400, 140, 10), { r: 0, c: 1, index: 1 });
assert.deepEqual(L.matrixCellAt(mp, 400, 140, 140), { r: 1, c: 1, index: 4 });
assert.equal(L.matrixCellAt(mp, 400, 130, 10), null); // vertical gutter
assert.equal(L.matrixCellAt(mp, 400, 10, 132), null); // horizontal gutter
assert.equal(L.matrixCellAt(mp, 400, 500, 10), null);
assert.equal(L.matrixCellAt({ type: 'flow' }, 400, 10, 10), null);
console.log('Matrix cell target checks passed');

// flow positions: two across, one below
const rects = [{ x: 0, y: 0, w: 100, h: 50 }, { x: 110, y: 0, w: 100, h: 50 }, { x: 0, y: 60, w: 100, h: 50 }];
assert.equal(L.flowRefIndex(rects, 10, 25), 0);
assert.equal(L.flowRefIndex(rects, 150, 25), 1);
assert.equal(L.flowRefIndex(rects, 10, 80), 2);
assert.equal(L.flowRefIndex(rects, 10, 500), 3);
assert.equal(L.stackRefIndex(rects.map(r => ({ y: r.y, h: r.h })), 10), 0);
assert.equal(L.stackRefIndex(rects.map(r => ({ y: r.y, h: r.h })), 80), 2);
assert.equal(L.stackRefIndex(rects.map(r => ({ y: r.y, h: r.h })), 500), 3);
console.log('Flow/stack position target checks passed');

function box(w, h, slot) {
  const m = { x: 0, y: 0, w: w, h: h };
  if (slot !== undefined) m.columnSlot = slot;
  return m;
}
// masonry: slotted members pin, the rest keep shortest-column flow
const mL = { id: 1, x: 0, y: 0, w: 332, h: 400, members: [10, 11, 12], layout: { type: 'masonry', columns: 2, gutter: 10, gap: 5 } };
const mm = [box(100, 100, 1), box(100, 40), box(100, 40)];
mm.forEach((m, i) => m.id = 10 + i);
L.relayout(mL, { items: [mL].concat(mm) });
const pinned = mm[0];
assert.ok(Math.abs(pinned.x - 171) < 1e-8, 'pinned to column 1, got ' + pinned.x);
assert.equal(pinned.y, 30);
console.log('Masonry slot placement checks passed');

// stagger: slotted span pins its start column, the rest keep row flow
const sL = { id: 2, x: 0, y: 0, w: 476, h: 400, members: [20, 21, 22, 23], layout: { type: 'stagger', columns: 4, gutter: 10, gap: 10 } };
const sm = [box(107.5, 30, 2), box(107.5, 30), box(107.5, 30), box(107.5, 30)];
sm.forEach((m, i) => m.id = 20 + i);
L.relayout(sL, { items: [sL].concat(sm) });
const cw = (460 - 30) / 4;
assert.ok(Math.abs(sm[0].x - (8 + 2 * (cw + 10))) < 1e-8, 'span starts at column 2, got ' + sm[0].x);
assert.equal(sm[0].y, 30);
assert.equal(sm[1].y, 30);
assert.ok(sm[3].y > 0, 'row wraps after pinned span');
console.log('Stagger slot placement checks passed');
