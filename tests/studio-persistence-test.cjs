const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={localStorage:{getItem(){return null},setItem(){}}};
for(const file of ['studio-themes.js','range-control.js','studio.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/'+file,'utf8'),c);
const S=c.Studio,r={x:0,y:0,w:204,h:100};
const seq=S.TR(2,8);seq.down(r,{x:50,y:10});const pattern=seq.snapshot();const seq2=S.TR(1,4);seq2.restore(pattern);assert.deepEqual(JSON.parse(JSON.stringify(seq2.snapshot())),JSON.parse(JSON.stringify(pattern)));seq2.restore({rows:99,steps:8,grid:[]});assert.equal(seq2.rows,2);
const env=S.ADSR();env.down(r,{x:36.72,y:15});env.move(r,{x:50,y:25});const saved=env.snapshot(),env2=S.ADSR();env2.restore(saved);assert.deepEqual(JSON.parse(JSON.stringify(env2.snapshot())),JSON.parse(JSON.stringify(saved)));env2.restore({points:[{x:NaN,y:0}]});assert.equal(env2.snapshot().points.length,5);
const eq=S.EQ();eq.down(r,{x:30.6,y:60});eq.move(r,{x:50,y:50});const eq2=S.EQ();eq2.restore(eq.snapshot());assert.equal(eq2.snapshot().nodes[0].x,50/204);
const seg=S.Seg(['A','B','C'],true);seg.down(r,{x:100,y:10});const seg2=S.Seg(['A','B','C'],true);seg2.restore(seg.snapshot());assert.deepEqual(Array.from(seg2.get()),Array.from(seg.get()));
const endless=S.Knob('ROT',v=>v,0,true);endless.down(r,{x:0,y:100});endless.move(r,{x:0,y:-220});assert(endless.get()>1);const again=S.Knob('ROT',v=>v,0,true);again.restore(endless.snapshot());assert.equal(again.get(),endless.get());
console.log('Studio control persistence checks passed');
