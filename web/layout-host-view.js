/* DOM adapter for a LayoutHost result. The supplied viewport owns registered elements. */
class NCTLayoutHostView {
  constructor(viewport) {
    this.viewport = viewport;
    this.content = document.createElement('div');
    Object.assign(viewport.style, {position:'relative', padding:'0'});
    Object.assign(this.content.style, {position:'relative', boxSizing:'border-box', padding:'0'});
    viewport.appendChild(this.content);
    this.elements = new Map();
  }
  register(id, element) {
    this.elements.set(id, element);
    this.content.appendChild(element);
  }
  apply(result) {
    if (!result?.ok || !result.clip_rect || !result.boxes) throw new Error('A successful host result with boxes and clip_rect is required');
    const viewport = result.clip_rect;
    const scrolling = result.overflow === 'scroll';
    const extent = scrolling ? result.scroll_bounds : viewport;
    if (!extent) throw new Error('Scroll bounds are required for scrolling');
    Object.assign(this.viewport.style, {overflow:scrolling ? 'auto' : 'hidden', width:`${viewport.w}px`, height:`${viewport.h}px`, boxSizing:'content-box'});
    Object.assign(this.content.style, {width:`${extent.w}px`, height:`${extent.h}px`});
    for (const [id, box] of Object.entries(result.boxes)) {
      const element = this.elements.get(id);
      if (!element) continue;
      Object.assign(element.style, {position:'absolute', boxSizing:'border-box', left:`${box.x - extent.x}px`, top:`${box.y - extent.y}px`, width:`${box.w}px`, height:`${box.h}px`});
    }
    this.viewport.scrollLeft = scrolling ? viewport.x - extent.x : 0;
    this.viewport.scrollTop = scrolling ? viewport.y - extent.y : 0;
  }
}
