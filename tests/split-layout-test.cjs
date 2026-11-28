const fs = require('fs'), vm = require('vm'), assert = require('assert');
const ctx = {};
vm.runInNewContext(fs.readFileSync(__dirname + '/../web/nct-engine.js', 'utf8'), ctx);
vm.runInNewContext(fs.readFileSync(__dirname + '/../nctg-gui-controls/layout.js', 'utf8'), ctx);
for (const axis of ['horizontal', 'vertical']) {
  const root = {id:1,x:10,y:20,w:300,h:200,layout:{type:'split',axis,fixed:true},members:[2,3]};
  const a = {id:2,x:0,y:0,w:10,h:10}, b = {id:3,x:0,y:0,w:10,h:10};
  ctx.NCTLayout.relayoutTree(root,{items:[root,a,b]});
  assert.equal(root.h,200);
  assert.deepEqual([a.x,a.y,a.w,a.h], axis === 'horizontal' ? [18,28,142,184] : [18,28,284,92]);
  assert.deepEqual([b.x,b.y,b.w,b.h], axis === 'horizontal' ? [160,28,142,184] : [18,120,284,92]);
  root.w=500; root.h=300;
  ctx.NCTLayout.relayoutTree(root,{items:[root,a,b]});
  assert.equal(axis === 'horizontal' ? a.x+a.w : a.y+a.h, axis === 'horizontal' ? b.x : b.y);
}
console.log('Split layout checks passed');
