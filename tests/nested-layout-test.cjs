const fs = require('fs'), vm = require('vm'), assert = require('assert');
const ctx = {};
vm.runInNewContext(fs.readFileSync(__dirname + '/../web/nct-engine.js', 'utf8'), ctx);
vm.runInNewContext(fs.readFileSync(__dirname + '/../nctg-gui-controls/layout.js', 'utf8'), ctx);
const child = {id:2,x:50,y:50,w:100,h:100,layout:{type:'stack',gap:4},members:[3]};
const leaf = {id:3,x:60,y:90,w:60,h:20};
const root = {id:1,x:10,y:20,w:300,h:200,layout:{type:'stack',gap:8},members:[2]};
const items = [root,child,leaf];
ctx.NCTLayout.relayoutTree(root,{items});
assert.equal(child.x,18); assert.equal(child.y,50); assert.equal(child.w,284);
assert.equal(leaf.x,26); assert.equal(leaf.y,80); assert.equal(leaf.w,268);
assert.equal(child.h,58); assert.equal(root.h,96);
root.x += 25; root.y += 15;
ctx.NCTLayout.relayoutTree(root,{items});
assert.equal(child.x,43); assert.equal(child.y,65); assert.equal(leaf.x,51); assert.equal(leaf.y,95);
const snap = n => n;
const base = {x:100,y:100,w:200,h:150};
for (const [handle, expected] of Object.entries({
  nw:[120,110,180,140], n:[100,110,200,140], ne:[100,110,220,140],
  e:[100,100,220,150], se:[100,100,220,160], s:[100,100,200,160],
  sw:[120,100,180,160], w:[120,100,180,150]
})) {
  const r=ctx.NCTLayout.resizedRect(base,handle,20,10,snap);
  assert.deepEqual([r.x,r.y,r.w,r.h],expected,handle);
}
const bounded=ctx.NCTLayout.resizedRect(base,'nw',999,999,snap);
assert.equal(bounded.w,60); assert.equal(bounded.h,40);
const canvasFrame={id:'__canvas__',x:-8,y:-30,w:316,h:238,layout:{type:'columns',columns:2,gutter:10,gap:5,mode:'slots',fit:true,fixed:true},members:[10,11]};
const first={id:10,x:0,y:0,w:30,h:20}, second={id:11,x:0,y:0,w:30,h:20};
ctx.NCTLayout.relayoutTree(canvasFrame,{items:[first,second]});
assert.equal(first.x,0); assert.ok(Math.abs(second.x-155)<1e-8); assert.equal(first.w,145);
console.log('Nested layout, canvas scaffold, and resize checks passed');

const cols={id:20,x:0,y:0,w:316,h:200,layout:{type:'columns',columns:3,gutter:0,gap:5,fixed:true},members:[21,22]};
const a={id:21,x:0,y:0,w:500,h:20,columnSlot:2},b={id:22,x:0,y:0,w:500,h:30,columnSlot:0};
ctx.NCTLayout.relayout(cols,{items:[cols,a,b]});
assert.equal(a.x,208);assert.equal(a.w,100);assert.equal(b.x,8);assert.equal(b.w,100);
console.log('Explicit column placement checks passed');
const container={id:30,x:0,y:0,w:316,h:300,layout:{type:'columns',columns:3,gutter:0,gap:8,fixed:true},members:[31]};
const nested={id:31,x:0,y:0,w:400,h:120,columnSlot:1,layout:{type:'stack',gap:4},members:[32]};
const nestedChild={id:32,x:0,y:0,w:50,h:20};
ctx.NCTLayout.relayoutTree(container,{items:[container,nested,nestedChild]});
assert.equal(nested.x,108); assert.equal(nested.w,100);
assert.equal(nestedChild.x,116); assert.equal(nestedChild.w,84);
console.log('Nested scaffold in selected column checks passed');

assert.equal(ctx.NCTLayout.columnIndexAt([{l:0,r:90},{l:100,r:200}],150),1);
assert.equal(ctx.NCTLayout.columnIndexAt([{l:0,r:90},{l:100,r:200}],95),null);
