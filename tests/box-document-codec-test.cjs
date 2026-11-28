const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={};
for(const path of ['web/box-hierarchy.js','web/box-document.js','nctg-gui-controls/box-document-codec.js'])vm.runInNewContext(fs.readFileSync(__dirname+'/../'+path,'utf8'),c);
const boxes=[{id:'a',rect:{x:3,y:4,w:10,h:20},parentId:null,children:['b'],componentId:'c1'},{id:'b',rect:{x:5,y:6,w:3,h:4},parentId:'a',children:[],componentId:null}];
const items=[{boxId:'a',kind:'headline',text:'Hello',componentId:'c1',x:3,y:4,w:10,h:20,parentIdx:-1},{boxId:'b',kind:'emptybox',x:5,y:6,w:3,h:4,parentIdx:0}];
const doc=c.NCTBoxDocumentCodec.encode(boxes,items), out=c.NCTBoxDocumentCodec.decode(JSON.parse(JSON.stringify(doc)));
assert.equal(out[0].text,'Hello');assert.equal(out[1].kind,'emptybox');assert.equal(out[1].parentIdx,0);assert.equal(out[0].x,3);
console.log('Box document codec checks passed');
