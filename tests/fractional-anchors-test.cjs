const fs=require('fs'),vm=require('vm'),assert=require('assert');
const c={};
for (const path of ['../web/nct-engine.js','../web/authoring-conveniences.js']) vm.runInNewContext(fs.readFileSync(__dirname+'/'+path,'utf8'),c);
const container=new c.NCT.LayoutContainer({x:0,y:0,w:300,h:200});
container.set_guidelines({v:{x1:100,x2:200},h:{y1:80,y2:140}});
container.add('placed',{x:0,y:0,w:60,h:30},c.NCTAuthoring.pointToGuidelines({x:1/3,y:2/3},{x:'x1',y:'y1'},{hard:true}));
container.add('sized',{x:0,y:0,w:10,h:10},[
 ...c.NCTAuthoring.pointToGuidelines({x:0.25,y:0.25},{x:'x1',y:'y1'},{hard:true}),
 ...c.NCTAuthoring.pointToGuidelines({x:0.75,y:0.75},{x:'x2',y:'y2'},{hard:true})]);
let r=container.layout();assert.equal(r.ok,true);
assert.deepEqual([r.boxes.placed.x,r.boxes.placed.y,r.boxes.placed.w,r.boxes.placed.h],[80,60,60,30]);
assert.deepEqual([r.boxes.sized.x,r.boxes.sized.y,r.boxes.sized.w,r.boxes.sized.h],[50,50,200,120]);
const bad=new c.NCT.LayoutContainer({x:0,y:0,w:100,h:100}).set_guidelines({v:{x:10},h:{}});
bad.add('bad',{x:3,y:4,w:10,h:10},[{edge:'left',source_fraction:Infinity,guideline:'x'}]);
r=bad.layout();assert.equal(r.boxes.bad.x,3);assert.match(r.warnings[0],/invalid source fraction/);
const conflict=new c.NCT.LayoutContainer({x:0,y:0,w:100,h:100}).set_guidelines({v:{a:0,b:100},h:{}});
conflict.add('x',{x:0,y:0,w:1,h:1},[{edge:'left',source_fraction:0.25,guideline:'a',hard:true},{edge:'left',source_fraction:0.75,guideline:'b',hard:true}],{max_x:50});
assert.equal(conflict.layout().ok,false);
assert.throws(()=>c.NCTAuthoring.pointToGuidelines({x:NaN,y:0},{x:'x',y:'y'}));
console.log('Fractional anchor checks passed');
