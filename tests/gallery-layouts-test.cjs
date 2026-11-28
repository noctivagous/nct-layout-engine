const fs=require('fs'),vm=require('vm'),assert=require('assert'),c={};
for(const n of ['../web/nct-engine.js','../nctg-gui-controls/layout.js','../nctg-gui-controls/drop-targets.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/'+n,'utf8'),c);
const a={id:2,x:0,y:0,w:40,h:20},b={id:3,x:0,y:0,w:30,h:30},root={id:1,x:10,y:20,w:200,h:100,layout:{type:'hstack',gap:10},members:[2,3]};
c.NCTLayout.relayout(root,{items:[root,a,b]});assert.deepEqual([a.x,a.y,b.x,b.y],[18,28,68,28]);
assert.equal(c.NCTBuilderDropTargets.slotRefAt(root,{x:30,y:40},null,[root,a,b],{x:0,y:0}),2);
root.layout.type='zstack';c.NCTLayout.relayout(root,{items:[root,a,b]});assert.deepEqual([a.x,a.y,b.x,b.y],[18,28,18,28]);
console.log('Gallery layout scaffold checks passed');
