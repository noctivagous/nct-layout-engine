const fs=require('fs'),vm=require('vm'),assert=require('assert');const c={};
vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/drop-targets.js','utf8'),c);
const parent={id:1,x:0,y:0,w:200,h:100,layout:{type:'stack'}},nested={id:2,x:20,y:5,w:100,h:80,layout:{type:'stack'}};
const hit=(arr,p,mode='arrange',visible=true)=>c.NCTBuilderDropTargets.headerAt(arr,p,{x:10,y:10},mode,visible);
assert.equal(hit([parent],{x:40,y:25}).id,1); // child content can overlap the visible bar
assert.equal(hit([parent,nested],{x:40,y:20}).id,2); // deepest visible header wins
assert.equal(hit([parent],{x:40,y:31}),null); // below the overlay
assert.equal(hit([parent],{x:40,y:25},'play'),null);
assert.equal(hit([parent],{x:40,y:25},'arrange',false),null);
console.log('Layout header hit checks passed');
