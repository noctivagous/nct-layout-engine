const fs=require('fs'),vm=require('vm'),assert=require('assert');
const saved={},ctx={localStorage:{getItem:k=>saved[k] ?? null,setItem:(k,v)=>saved[k]=v}};
for(const name of ['studio-themes.js','range-control.js','studio.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/'+name,'utf8'),ctx);
const themes=ctx.NCTStudioThemes;assert.equal(themes.get().id,'shaded');
function canvas(){let gradients=0;const gradient={addColorStop(){}};const target={get gradients(){return gradients;},createLinearGradient(){gradients++;return gradient;},createRadialGradient(){gradients++;return gradient;},measureText(){return {width:10};}};return new Proxy(target,{get(o,k){return k in o?o[k]:()=>{};},set(o,k,v){o[k]=v;return true;}});}
const r={x:10,y:10,w:100,h:120};
for(const make of [()=>ctx.Studio.Fader('GAIN',v=>v),()=>ctx.Studio.Knob('CUT',v=>v,0),()=>ctx.Studio.Trim('PAN'),()=>ctx.Studio.Seg(['A','B'],false),()=>ctx.Studio.Pad('KICK'),()=>ctx.Studio.SMR()]){
  const control=make();themes.set('shaded');const shaded=canvas();control.draw(shaded,r);assert(shaded.gradients>0);
  themes.set('flat');const flat=canvas();control.draw(flat,r);assert.equal(flat.gradients,0);
}
assert.equal(themes.get().id,'flat');assert.equal(themes.set('unknown'),false);assert.equal(saved['nctg-component-theme-v1'],'flat');
console.log('Studio theme checks passed');
