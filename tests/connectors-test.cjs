const fs=require('fs'),vm=require('vm'),assert=require('assert');
const context={}; vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/connectors.js','utf8'),context);
const c=context.NCTConnectors, src={id:'text',kind:'property',type:'string',readable:true,writable:true}, dst={id:'value',kind:'property',type:'string',readable:true,writable:true};
assert.equal(c.validateConnection(src,dst,'two-way'),'');
assert.ok(c.validateConnection(src,{...dst,type:'number'},'one-way'));
assert.ok(c.validateConnection(src,{...dst,readable:false},'two-way'));
assert.equal(c.validateConnection({id:'click',kind:'event',type:'void'},{id:'run',kind:'action',type:'void'},'event'),'');
assert.ok(c.validateConnection(src,dst,'bad'));
console.log('Connector schema checks passed');
