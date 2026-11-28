const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={};
for(const name of ['box-hierarchy.js','box-document.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../web/'+name,'utf8'),c);
const doc=c.NCTBoxDocument.create();doc.hierarchy.addBox('a',{x:0,y:0,w:100,h:100},null);doc.hierarchy.addBox('b',{x:0,y:0,w:50,h:50},'a');
doc.addComponent({id:'title',kind:'headline',text:'Hello'});doc.attach('b','title');
const saved=JSON.parse(JSON.stringify(doc.snapshot()));const restored=c.NCTBoxDocument.create(saved);
assert.equal(restored.hierarchy.boxes.b.componentId,'title');assert.equal(restored.components.title.text,'Hello');
assert.equal(restored.hierarchy.boxes.a.componentId,null);assert.throws(()=>restored.attach('a','title'));
console.log('Independent box document checks passed');

restored.addComponent({id:'image',kind:'imagewell'});restored.attach('a','image');
const result=restored.moveComponent('b','a');
assert.equal(result.moved,'title');assert.equal(result.displaced,'image');
assert.equal(restored.hierarchy.boxes.a.componentId,'title');assert.equal(restored.hierarchy.boxes.b.componentId,'image');
assert.equal(c.NCTBoxDocument.create(JSON.parse(JSON.stringify(restored.snapshot()))).hierarchy.boxes.b.componentId,'image');
console.log('Box document component transfer checks passed');
restored.hierarchy.boxes.b.columnSlot=2;
const again=c.NCTBoxDocument.create(JSON.parse(JSON.stringify(restored.snapshot())));
assert.equal(again.hierarchy.boxes.b.columnSlot,2);
console.log('Column placement persistence checks passed');
