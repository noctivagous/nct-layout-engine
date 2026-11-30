const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={localStorage:{getItem(){return null},setItem(){}}};
for(const n of ['studio-themes.js','range-control.js','gallery-controls.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/'+n,'utf8'),c);
const G=c.NCTGalleryControls,r={x:0,y:0,w:100,h:100};
for(const kind of G.kinds){const x=G.create(kind),s=x.snapshot();x.restore(s);assert.equal(x.kind,kind);}
let n=G.create('numericField');n.set(200);assert.equal(n.get(),100);assert(n.fieldAt(r,{x:10,y:10}));
let dual=G.create('dualRange');dual.down(r,{x:10,y:50});dual.move(r,{x:20,y:50});assert.equal(dual.snapshot().low,20);
let x=G.create('xyPad');x.down(r,{x:75,y:25});assert.equal(x.snapshot().x,.75);assert.equal(x.snapshot().y,.25);
let j=G.create('joystick');j.down(r,{x:75,y:25});j.up();assert.equal(j.snapshot().x,.5);
let m=G.create('matrix2d');m.down(r,{x:20,y:20});assert(m.snapshot().cells[9]);let restored=G.create('matrix2d');restored.restore(m.snapshot());assert(restored.snapshot().cells[9]);
let a=G.create('faderBank');a.down(r,{x:20,y:20});assert.equal(a.snapshot().values[1],.8);
console.log('Gallery controls checks passed');
