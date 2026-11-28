const fs=require('fs'),vm=require('vm'),assert=require('assert'),c={};
vm.runInNewContext(fs.readFileSync(__dirname+'/../nctg-gui-controls/library-filter.js','utf8'),c);
const f=c.NCTLibraryFilter.matches, d={kind:'slider-field',label:'Label + Slider + Number',group:'COMBINATION GROUPS'};
assert(f(d,'all',''));assert(f(d,'COMBINATION GROUPS','SLIDER number'));assert(f(d,'all','slider-field'));assert(!f(d,'LAYOUT','slider'));assert(!f(d,'all','slider knob'));
assert(f({kind:'fader',label:'Tall Fader'},'CONTROL PALETTE','tall'));
console.log('Component library filter checks passed');
