/* Document-level canvas and optional canvas-wide scaffold configuration. */
class LayoutScaffold extends NCT.Scaffold {
  constructor(config) { super('CanvasBase'); this.config = Object.assign({}, config); }
  toJSON() { return Object.assign({}, this.config); }
}
class CanvasContainerLayoutScaffold extends LayoutScaffold {}
class CanvasContainer {
  constructor(data) {
    this.id = data.id;
    this.name = data.name || 'Canvas';
    this.type = data.type || 'window';
    this.exportTarget = data.exportTarget || null;
    this.inset = Number.isFinite(data.inset) && data.inset >= 0 ? data.inset : 0;
    this.baseLayoutScaffold = data.baseLayoutScaffold ? new CanvasContainerLayoutScaffold(data.baseLayoutScaffold.config || data.baseLayoutScaffold) : null;
    this.stage = data.stage || {w:900,h:640};
    this.items = Array.isArray(data.items) ? data.items : [];
    this.boxes = Array.isArray(data.boxes) ? data.boxes : [];
    this.document = data.document && typeof data.document === 'object' ? data.document : null;
    this.dataFields = data.dataFields && typeof data.dataFields === 'object' ? Object.assign({}, data.dataFields) : {};
  }
  contentBounds(width, height) {
    var x = Math.min(this.inset, width / 2), y = Math.min(this.inset, height / 2);
    return {x:x, y:y, w:Math.max(0, width - 2*x), h:Math.max(0, height - 2*y)};
  }
}
// New canvases follow reading order, two per row. Existing positions are
// retained so manually arranged canvases do not jump when another is added.
function canvasWorkspacePosition(canvases) {
  var index=canvases.length, col=index%2, row=Math.floor(index/2), gap=100;
  var x=40, y=56;
  for(var r=0;r<row;r++) {
    var rowEntries=canvases.slice(r*2,r*2+2);
    y=Math.max(y,Math.max.apply(null,rowEntries.map(function(c){return (Number.isFinite(c.stage.y)?c.stage.y:56)+c.stage.h;}))+gap);
  }
  if(col) {var left=canvases[index-1].stage;x=(Number.isFinite(left.x)?left.x:40)+left.w+gap;}
  return {x:x,y:y};
}
