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
    this.baseLayoutScaffold = data.baseLayoutScaffold ? new CanvasContainerLayoutScaffold(data.baseLayoutScaffold.config || data.baseLayoutScaffold) : null;
    this.stage = data.stage || {w:900,h:640};
    this.items = Array.isArray(data.items) ? data.items : [];
    this.boxes = Array.isArray(data.boxes) ? data.boxes : [];
    this.document = data.document && typeof data.document === 'object' ? data.document : null;
    this.dataFields = data.dataFields && typeof data.dataFields === 'object' ? Object.assign({}, data.dataFields) : {};
  }
}
