/* Builder palette definitions; component factories are supplied by Studio. */
var NCTBuilderCatalog = (function (K, templates) {
  var KINDS = [
    {kind:"emptybox",label:"Empty Layout Box",dw:160,dh:100,make:null,group:"LAYOUT BOXES"},
    { kind: "fader", label: "Tall Fader", dw: 90, dh: 270, make: function () { return K.Fader("GAIN", function (v) { return v < 0.03 ? "-inf" : (v * 80 - 60).toFixed(1); }); } },
    { kind: "knob", label: "Knob", dw: 110, dh: 140, make: function () { return K.Knob("CUTOFF", function (v) { return Math.round(v * 127); }, 0); } },
    {kind:"rotaryEndless",label:"Knob Endless",dw:130,dh:160,make:function(){return K.Knob("ROTARY",function(v){return Math.round(v*127);},0,true);}},
    { kind: "knobDet", label: "Knob Detent", dw: 110, dh: 140, make: function () { return K.Knob("MODE", function (v) { return Math.round(v * 11); }, 12); } },
    { kind: "vu", label: "VU Meter", dw: 64, dh: 200, make: function () { return K.VU("BUS"); } },
    { kind: "smr", label: "Solo/Mute/Rec", dw: 150, dh: 44, make: function () { return K.SMR(); } },
    { kind: "trim", label: "Trim", dw: 220, dh: 56, make: function () { return K.Trim("PAN"); } },
    { kind: "segs", label: "Segmented", dw: 280, dh: 52, make: function () { return K.Seg(["SINE", "SAW", "SQR", "NOISE"], false); } },
    { kind: "segm", label: "Segmented N", dw: 280, dh: 52, make: function () { return K.Seg(["C", "E", "G", "Bb"], true); } },
    { kind: "pad", label: "Drum Pad", dw: 110, dh: 130, make: function () { return K.Pad("KICK"); } },
    { kind: "tr", label: "TR Sequencer", dw: 520, dh: 220, make: function () { return K.TR(6, 16); } },
    { kind: "adsr", label: "ADSR", dw: 420, dh: 200, make: function () { return K.ADSR(); } },
    { kind: "eq", label: "EQ Curve", dw: 420, dh: 200, make: function () { return K.EQ(); } },
    { kind: "wave", label: "Wave Scrub", dw: 340, dh: 110, make: function () { return K.Wave(); } },
    { kind: "scrub", label: "Value Scrub", dw: 200, dh: 64, make: function () { return K.Scrub("RATE", 20, 2000, " Hz"); } },
    { kind: "jog", label: "Jog Wheel", dw: 150, dh: 170, make: function () { return K.Jog(); } },
  {kind:'numericField',label:'Numeric Field',dw:150,dh:48,make:function(){return NCTGalleryControls.create('numericField');},group:'FORM CONTROLS'},
  {kind:'glossySlider',label:'Glossy Slider',dw:260,dh:48,make:function(){return NCTGalleryControls.create('glossySlider');},group:'FORM CONTROLS'},
  {kind:'dualRange',label:'Dual Range',dw:280,dh:64,make:function(){return NCTGalleryControls.create('dualRange');},group:'FORM CONTROLS'},
  {kind:'checkboxOld',label:'Checkbox',dw:120,dh:50,make:function(){return NCTGalleryControls.create('checkboxOld');},group:'TOGGLES & SELECTION'},
  {kind:'ledButton',label:'LED Button',dw:120,dh:50,make:function(){return NCTGalleryControls.create('ledButton');},group:'TOGGLES & SELECTION'},
  {kind:'rockerSwitch',label:'Rocker Switch',dw:100,dh:65,make:function(){return NCTGalleryControls.create('rockerSwitch');},group:'TOGGLES & SELECTION'},
  {kind:'radioGroup',label:'Radio Group',dw:180,dh:130,make:function(){return NCTGalleryControls.create('radioGroup');},group:'TOGGLES & SELECTION'},
  {kind:'listBox',label:'List Box',dw:240,dh:170,make:function(){return NCTGalleryControls.create('listBox');},group:'TOGGLES & SELECTION'},
  {kind:'dropdown',label:'Dropdown',dw:220,dh:130,make:function(){return NCTGalleryControls.create('dropdown');},group:'TOGGLES & SELECTION'},
  {kind:'matrixButtons',label:'Matrix Buttons',dw:260,dh:160,make:function(){return NCTGalleryControls.create('matrixButtons');},group:'TOGGLES & SELECTION'},
  {kind:'knobOnTopSlider',label:'Knob-on-top Slider',dw:280,dh:110,make:function(){return NCTGalleryControls.create('knobOnTopSlider');},group:'AUDIO CONTROLS'},
  {kind:'xyPad',label:'XY Pad',dw:280,dh:280,make:function(){return NCTGalleryControls.create('xyPad');},group:'AUDIO CONTROLS'},
  {kind:'joystick',label:'Joystick',dw:280,dh:280,make:function(){return NCTGalleryControls.create('joystick');},group:'AUDIO CONTROLS'},
  {kind:'matrix2d',label:'8×8 Matrix',dw:300,dh:300,make:function(){return NCTGalleryControls.create('matrix2d');},group:'AUDIO CONTROLS'},
  {kind:'faderBank',label:'Fader Bank',dw:300,dh:190,make:function(){return NCTGalleryControls.create('faderBank');},group:'AUDIO CONTROLS'},
  {kind:'loopRange',label:'Loop Range',dw:300,dh:64,make:function(){return NCTGalleryControls.create('loopRange');},group:'AUDIO CONTROLS'},
  {kind:'miniPiano',label:'Mini Piano',dw:320,dh:120,make:function(){return NCTGalleryControls.create('miniPiano');},group:'AUDIO CONTROLS'},
  {kind:'levelBar',label:'Level Bar',dw:320,dh:48,make:function(){return NCTGalleryControls.create('levelBar');},group:'AUDIO CONTROLS'},
  {kind:'pianoRoll',label:'Piano Roll',dw:380,dh:220,make:function(){return NCTGalleryEditors.create('pianoRoll');},group:'EDITORS & MUSICAL'},
  {kind:'clipLauncher',label:'Clip Launcher',dw:280,dh:230,make:function(){return NCTGalleryEditors.create('clipLauncher');},group:'EDITORS & MUSICAL'},
  {kind:'modMatrix',label:'Modulation Matrix',dw:400,dh:190,make:function(){return NCTGalleryEditors.create('modMatrix');},group:'EDITORS & MUSICAL'},
  {kind:'automation',label:'Automation Curve',dw:440,dh:220,make:function(){return NCTGalleryEditors.create('automation');},group:'EDITORS & MUSICAL'},
  {kind:'lfo',label:'LFO Editor',dw:440,dh:200,make:function(){return NCTGalleryEditors.create('lfo');},group:'EDITORS & MUSICAL'},
  {kind:'angleWedge',label:'Angle Wedge',dw:220,dh:220,make:function(){return NCTGalleryEditors.create('angleWedge');},group:'EDITORS & MUSICAL'},
  {kind:'rotaryBipolar',label:'Bipolar Knob',dw:130,dh:160,make:function(){return NCTGalleryEditors.create('rotaryBipolar');},group:'EDITORS & MUSICAL'},
  {kind:"numeric-stepper",label:"Numeric Stepper",dw:180,dh:40,make:function(){return NCTCombinationControls.create('numeric-stepper');},group:"COMBINATION GROUPS"},
  {kind:"slider-field",label:"Label + Slider + Number",dw:280,dh:48,make:function(){return NCTCombinationControls.create('slider-field');},group:"COMBINATION GROUPS"},
  {kind:'baselinebox',label:'Baseline Grid Box',dw:320,dh:200,layout:{type:'baseline',interval:16,gap:8},make:null,group:'LAYOUT'},
  {kind:'hstackbox',label:'Horizontal Stack',dw:360,dh:140,layout:{type:'hstack',gap:8},make:null,group:'LAYOUT'},
  {kind:'zstackbox',label:'Overlay Stack',dw:300,dh:200,layout:{type:'zstack',gap:0},make:null,group:'LAYOUT'},
  { kind: "flowbox", label: "Flow Box", dw: 420, dh: 190, layout: { type: "flow", gutter: 8, gap: 10, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "masonrybox", label: "Masonry Box", dw: 420, dh: 260, layout: { type: "masonry", columns: 3, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "staggerbox", label: "Stagger Box", dw: 460, dh: 220, layout: { type: "stagger", columns: 4, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "columnsbox", label: "Columns Box", dw: 460, dh: 240, layout: { type: "columns", columns: 3, gutter: 12, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "matrixbox", label: "Matrix Box", dw: 420, dh: 260, layout: { type: "matrix", columns: 3, rows: 3, gutter: 8, gap: 8, mode: "scale", cell: 72 }, make: null, group: "LAYOUT" },
  { kind: "stackbox", label: "Stack Box", dw: 300, dh: 260, layout: { type: "stack", gutter: 0, gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "windowbox", label: "Window", dw: 360, dh: 260, layout: { type: "window", gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "tabsbox", label: "Tabs", dw: 460, dh: 240, layout: { type: "tabs", tabs: ["EDIT", "MIX", "MOD", "FX"], tab: 0, gutter: 8, gap: 8, align: "left" }, make: null, group: "LAYOUT" },
  {kind:'marginalia',label:'Marginal Note',dw:180,dh:140,make:function(){return K.TextBlock('A note alongside the main content.',false);},group:'PRINT'},
  { kind: "headline", label: "Headline", dw: 420, dh: 64, make: function () { return K.TextBlock("Guideline Gazette", true); }, group: "PRINT" },
  { kind: "bodytext", label: "Body Text", dw: 300, dh: 150, make: function () { return K.TextBlock("Every element on this page is attached to a named guideline. Layout is measurement plus lines — nothing else.", false); }, group: "PRINT" },
  { kind: "imagewell", label: "Image Well", dw: 320, dh: 180, make: function () { return K.ImageWell("16:9", "IMAGE"); }, group: "PRINT" },
  ];
  Object.keys(templates).forEach(function(id) {
    var t=templates[id];
    KINDS.push({kind:id,label:t.label,dw:360,dh:220,layout:{type:t.root==='columnsbox'?'columns':'stack'},template:id,group:t.category==='layout'?'LAYOUT TEMPLATES':t.category==='component'?'COMPONENT TEMPLATES':'FEATURE PACKS'});
  });
  [['scrollbar','Scrollbar',32,180],['popupMenu','Popup Menu',180,112],['dateTimePicker','Date / Time Picker',220,190],['colorPicker','Color Picker',180,42],['filePicker','File Picker',240,42],['disclosure','Disclosure',240,100],['dialog','Dialog',300,180],['tooltip','Tooltip',160,32],['mediaTransport','Media Transport',320,48],['menu','Menu',180,112],['treeView','Tree View',220,150],['dataTable','Data Table',360,130],['spinner','Spinner',48,48],['autocompletePopup','Autocomplete Popup',280,90]].forEach(function(entry){KINDS.push({kind:entry[0],label:entry[1],dw:entry[2],dh:entry[3],group:'GENERAL CONTROLS',make:function(){return NCTBrowserControls.create(entry[0]);}});});
  var audioKinds=['vu','smr','pad','tr','adsr','eq','wave','jog','faderBank','loopRange','miniPiano','pianoRoll','clipLauncher','modMatrix','lfo'];
  var classification={
    fader:['Range','Slider','Linear','bounded',['audio']],knob:['Range','Slider','Circular','bounded',['audio']],knobDet:['Range','Slider','Circular','discrete',['audio']],rotaryEndless:['Range','Rotary','Circular','unbounded',[]],
    trim:['Range','Slider','Linear','bounded',[]],glossySlider:['Range','Slider','Linear','bounded',[]],dualRange:['Range','Range selector','Linear','bounded',[]],scrub:['Range','Value scrubber','Linear','bounded',[]],rotaryBipolar:['Range','Slider','Circular','bipolar',[]],
    matrix2d:['Selection','Matrix control','Matrix','toggle',[]],matrixButtons:['Selection','Matrix control','Matrix','single selection',[]],tr:['Sequencing','Step sequencer','Matrix','sequence',['audio']],
    faderBank:['Range','Slider group','Linear','bounded',['audio']],loopRange:['Range','Range selector','Linear','bounded',['audio']],xyPad:['Range','Two-axis control','Plane','bounded',[]],joystick:['Range','Two-axis control','Plane','spring return',[]],
    segs:['Selection','Segmented control','Segmented','single selection',[]],segm:['Selection','Segmented control','Segmented','multiple selection',[]],
    'numeric-stepper':['Input','Numeric stepper','Field','bounded',[]],'slider-field':['Range','Slider group','Linear','bounded',[]],checkboxOld:['Selection','Checkbox','Box','toggle',[]],radioGroup:['Selection','Radio group','List','single selection',[]],listBox:['Selection','List','List','single selection',[]],dropdown:['Selection','Dropdown','Field','single selection',[]]
  };
  Object.assign(classification,{
    vu:['Display','Level meter','Bar','meter',['audio']],smr:['Selection','Transport toggles','Segmented','multiple selection',['audio']],pad:['Input','Trigger pad','Button','momentary',['audio']],adsr:['Editing','Envelope editor','Graph','curve',['audio']],eq:['Editing','Equalizer','Graph','curve',['audio']],wave:['Navigation','Waveform scrubber','Waveform','seek',['audio']],jog:['Navigation','Jog control','Circular','relative',['audio']],
    miniPiano:['Input','Piano keyboard','Keyboard','notes',['audio']],pianoRoll:['Editing','Piano roll','Timeline','notes',['audio']],clipLauncher:['Sequencing','Clip launcher','Matrix','launch',['audio']],modMatrix:['Editing','Modulation matrix','Matrix','routing',['audio']],automation:['Editing','Automation curve','Graph','curve',['audio']],lfo:['Editing','Oscillator editor','Graph','waveform',['audio']],
    angleWedge:['Range','Angle control','Circular','bounded',[]],numericField:['Input','Numeric field','Field','numeric',[]],ledButton:['Input','Button','Button','toggle',[]],rockerSwitch:['Selection','Switch','Switch','toggle',[]],levelBar:['Display','Level meter','Bar','meter',[]],knobOnTopSlider:['Range','Slider','Linear','bounded',[]],
    scrollbar:['Navigation','Scrollbar','Linear','scroll',[]],popupMenu:['Navigation','Popup menu','Menu','selection',[]],menu:['Navigation','Menu','Menu','selection',[]],autocompletePopup:['Input','Autocomplete','List','suggestions',[]],treeView:['Navigation','Tree view','Tree','hierarchical',[]],dataTable:['Display','Data table','Table','tabular',[]],spinner:['Display','Activity indicator','Circular','indeterminate',[]],
    dateTimePicker:['Input','Date and time picker','Field','date and time',[]],colorPicker:['Input','Color picker','Field','color',[]],filePicker:['Input','File picker','Field','file',[]],disclosure:['Navigation','Disclosure','Section','expand',[]],dialog:['Feedback','Dialog','Panel','modal',[]],tooltip:['Feedback','Tooltip','Popup','hint',[]],mediaTransport:['Navigation','Media transport','Toolbar','playback',['media']],
    marginalia:['Content','Text','Text','display',[]],headline:['Content','Text','Text','display',[]],bodytext:['Content','Text','Text','display',[]],imagewell:['Content','Image','Rectangle','display',[]]
  });
  KINDS.forEach(function(def){var c=classification[def.kind];if(c)def.classification={family:c[0],control:c[1],form:c[2],behavior:c[3],purposes:c[4]};else if(def.layout || def.kind==='emptybox')def.classification={family:def.template?'Template':'Layout',control:def.template?def.label:'Layout box',form:def.layout?def.layout.type:'empty',behavior:'layout',purposes:[]};});
  KINDS.forEach(function(def){if(audioKinds.indexOf(def.kind)>=0)def.group='AUDIO & MUSIC';else if(def.group==='AUDIO CONTROLS'||def.group==='EDITORS & MUSICAL')def.group='ADVANCED CONTROLS';});
  KINDS.sort(function(a,b){return (a.group==='AUDIO & MUSIC'?1:0)-(b.group==='AUDIO & MUSIC'?1:0);});
  function kindOf(k) { return KINDS.filter(function (d) { return d.kind === k; })[0]; }

  return { kinds: KINDS, kindOf: kindOf };
})(Studio, NCTTemplateDefinitions);
