const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={};
for(const name of ['box-hierarchy.js','box-document.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../web/'+name,'utf8'),c);
const doc=c.NCTBoxDocument.create();const rect={x:0,y:0,w:100,h:100};
doc.hierarchy.addBox('root',rect,null);doc.hierarchy.addBox('window',rect,'root');doc.hierarchy.addBox('nested',rect,'window');doc.hierarchy.addBox('child',rect,'nested');doc.hierarchy.addBox('sibling',rect,'root');
for(const id of ['window','nested','child','sibling']){doc.addComponent({id:'c-'+id});doc.attach(id,'c-'+id);}
const removed=doc.removeSubtree('window');
assert.deepEqual(Array.from(removed.boxes),['child','nested','window']);
assert.deepEqual(Array.from(doc.hierarchy.boxes.root.children),['sibling']);
assert.deepEqual(Object.keys(doc.hierarchy.boxes).sort(),['root','sibling']);
assert.deepEqual(Object.keys(doc.components),['c-sibling']);
const restored=c.NCTBoxDocument.create(JSON.parse(JSON.stringify(doc.snapshot())));
assert.equal(restored.hierarchy.boxes.sibling.componentId,'c-sibling');
assert.throws(()=>doc.removeSubtree('missing'));
console.log('Box document subtree deletion checks passed');
