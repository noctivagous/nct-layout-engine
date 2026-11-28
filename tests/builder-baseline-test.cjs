const fs=require('fs'),vm=require('vm'),assert=require('assert'),c={};
for(const n of ['../web/nct-engine.js','../nctg-gui-controls/layout.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/'+n,'utf8'),c);
const root={id:1,x:10,y:20,w:200,h:200,layout:{type:'baseline',interval:16,gap:8},members:[2,3]};
const text={id:2,w:100,h:30,ctl:{kind:'text',fontSize:14}},control={id:3,w:40,h:20};
c.NCTLayout.relayout(root,{items:[root,text,control]});const origin=28;
assert.equal((text.y+16-origin)%16,0);assert.equal((control.y+10-origin)%16,0);assert(control.y>=text.y+text.h+8);
root.layout.interval=12;c.NCTLayout.relayout(root,{items:[root,text,control]});assert.equal((text.y+16-origin)%12,0);assert.equal((control.y+10-origin)%12,0);
text.presentation={labelPosition:'above'};c.NCTLayout.relayout(root,{items:[root,text,control]});assert.equal((text.y+32-origin)%12,0);
console.log('Builder baseline scaffold checks passed');
