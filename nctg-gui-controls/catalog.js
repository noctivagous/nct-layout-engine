/* Builder palette definitions; component factories are supplied by Studio. */
var NCTBuilderCatalog = (function (K, templates) {
  var KINDS = [
    {kind:"emptybox",label:"Empty Layout Box",dw:160,dh:100,make:null,group:"LAYOUT BOXES"},
    { kind: "fader", label: "Tall Fader", dw: 90, dh: 270, make: function () { return K.Fader("GAIN", function (v) { return v < 0.03 ? "-inf" : (v * 80 - 60).toFixed(1); }); } },
    { kind: "knob", label: "Knob", dw: 110, dh: 140, make: function () { return K.Knob("CUTOFF", function (v) { return Math.round(v * 127); }, 0); } },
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
  {kind:"numeric-stepper",label:"Numeric Stepper",dw:180,dh:40,make:function(){return NCTCombinationControls.create('numeric-stepper');},group:"COMBINATION GROUPS"},
  {kind:"slider-field",label:"Label + Slider + Number",dw:280,dh:48,make:function(){return NCTCombinationControls.create('slider-field');},group:"COMBINATION GROUPS"},
  { kind: "flowbox", label: "Flow Box", dw: 420, dh: 190, layout: { type: "flow", gutter: 8, gap: 10, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "masonrybox", label: "Masonry Box", dw: 420, dh: 260, layout: { type: "masonry", columns: 3, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "staggerbox", label: "Stagger Box", dw: 460, dh: 220, layout: { type: "stagger", columns: 4, gutter: 10, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "columnsbox", label: "Columns Box", dw: 460, dh: 240, layout: { type: "columns", columns: 3, gutter: 12, gap: 10 }, make: null, group: "LAYOUT" },
  { kind: "matrixbox", label: "Matrix Box", dw: 420, dh: 260, layout: { type: "matrix", columns: 3, rows: 3, gutter: 8, gap: 8, mode: "scale", cell: 72 }, make: null, group: "LAYOUT" },
  { kind: "stackbox", label: "Stack Box", dw: 300, dh: 260, layout: { type: "stack", gutter: 0, gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "windowbox", label: "Window", dw: 360, dh: 260, layout: { type: "window", gap: 8 }, make: null, group: "LAYOUT" },
  { kind: "tabsbox", label: "Tabs", dw: 460, dh: 240, layout: { type: "tabs", tabs: ["EDIT", "MIX", "MOD", "FX"], tab: 0, gutter: 8, gap: 8, align: "left" }, make: null, group: "LAYOUT" },
  { kind: "headline", label: "Headline", dw: 420, dh: 64, make: function () { return K.TextBlock("Guideline Gazette", true); }, group: "PRINT" },
  { kind: "bodytext", label: "Body Text", dw: 300, dh: 150, make: function () { return K.TextBlock("Every element on this page is attached to a named guideline. Layout is measurement plus lines — nothing else.", false); }, group: "PRINT" },
  { kind: "imagewell", label: "Image Well", dw: 320, dh: 180, make: function () { return K.ImageWell("16:9", "IMAGE"); }, group: "PRINT" },
  ];
  Object.keys(templates).forEach(function(id) {
    var t=templates[id];
    KINDS.push({kind:id,label:t.label,dw:360,dh:220,layout:{type:t.root==='columnsbox'?'columns':'stack'},template:id,group:t.category==='layout'?'LAYOUT TEMPLATES':t.category==='component'?'COMPONENT TEMPLATES':'FEATURE PACKS'});
  });
  function kindOf(k) { return KINDS.filter(function (d) { return d.kind === k; })[0]; }

  return { kinds: KINDS, kindOf: kindOf };
})(Studio, NCTTemplateDefinitions);
