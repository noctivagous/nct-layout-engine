const fs=require('fs'),vm=require('vm'),assert=require('assert');const ctx={localStorage:{getItem(){return null},setItem(){}}};
for(const file of ['studio-themes.js','combination-controls.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/'+file,'utf8'),ctx);
const C=ctx.NCTCombinationControls,step=C.create('numeric-stepper'),r={x:0,y:0,w:180,h:40};
step.setRange(-10,10,2);step.set(0);let p=C.parts(step.kind,r,'horizontal');step.down(r,{x:p.up.x+1,y:5});assert.equal(step.get(),2);step.down(r,{x:p.down.x+1,y:5});assert.equal(step.get(),0);assert(step.fieldAt(r,{x:p.field.x+2,y:5}));
assert.equal(step.setRange(10,-10,1),false);assert.equal(step.min,-10);step.set(999);assert.equal(step.get(),10);
const slider=C.create('slider-field');slider.setRange(0,100,1);const v={x:0,y:0,w:200,h:100};slider.orientation='vertical';p=C.parts(slider.kind,v,slider.orientation);assert(p.label.y<p.slider.y && p.slider.y<p.field.y);slider.down(v,{x:p.slider.x+p.slider.w*.75,y:p.slider.y+2});assert.equal(Math.round(slider.get()),75);slider.move(v,{x:p.slider.x+p.slider.w*.25,y:p.slider.y+2});assert.equal(Math.round(slider.get()),25);
let gradients=0;const g=new Proxy({createLinearGradient(){gradients++;return{addColorStop(){}};}},{get(o,k){return k in o?o[k]:()=>{};},set(o,k,v){o[k]=v;return true;}});slider.draw(g,v);step.draw(g,r);assert(gradients>0);
console.log('Combination control checks passed');
