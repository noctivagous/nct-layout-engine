const fs=require('fs'),vm=require('vm'),assert=require('assert');
const context={};
vm.runInNewContext(fs.readFileSync(__dirname+'/../web/nct-engine.js','utf8'),context);
vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/canvas-model.js','utf8')+'\nthis.CanvasContainer=CanvasContainer;this.CanvasContainerLayoutScaffold=CanvasContainerLayoutScaffold;this.LayoutScaffold=LayoutScaffold;this.canvasWorkspacePosition=canvasWorkspacePosition;',context);
const canvas=new context.CanvasContainer({id:'canvas-1',type:'webpage',baseLayoutScaffold:{type:'flow',gap:8}});
assert.ok(canvas.baseLayoutScaffold instanceof context.LayoutScaffold);
assert.equal(canvas.exportTarget,null);
assert.equal(canvas.inset,0);
assert.deepEqual(JSON.parse(JSON.stringify(canvas.contentBounds(200,100))),{x:0,y:0,w:200,h:100});
canvas.inset=12;
assert.deepEqual(JSON.parse(JSON.stringify(canvas.contentBounds(200,100))),{x:12,y:12,w:176,h:76});
const saved=JSON.parse(JSON.stringify(canvas));
assert.equal(saved.baseLayoutScaffold.type,'flow');
assert.equal(new context.CanvasContainer(saved).baseLayoutScaffold.config.gap,8);
assert.equal(new context.CanvasContainer(saved).inset,12);
const positions=[], canvases=[];
for(let i=0;i<4;i++){const p=context.canvasWorkspacePosition(canvases);positions.push([p.x,p.y]);canvases.push({stage:{...p,w:900,h:640}});}
assert.deepEqual(positions,[[40,56],[1040,56],[40,796],[1040,796]]);
console.log('Canvas model serialization checks passed');
