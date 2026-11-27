/* DOM adapter for a LayoutHost result. The supplied viewport owns registered elements. */
class NCTLayoutHostView {
  constructor(viewport) {
    this.viewport = viewport;
    this.content = document.createElement('div');
    Object.assign(viewport.style, {position:'relative', padding:'0'});
    Object.assign(this.content.style, {position:'relative', boxSizing:'border-box', padding:'0'});
    viewport.appendChild(this.content);
    this.elements = new Map();
    this.extent = null;
    this.scrolling = false;
    this.savedPosition = null;
    this.matrices = new Map(); this.boxes = {}; this.guidelines = [];
  }
  register(id, element) {
    this.elements.set(id, element);
    this.content.appendChild(element);
  }
  set_wireframe(enabled) {
    if (enabled && !this.wireCanvas) {
      this.wireCanvas=document.createElement('canvas');
      Object.assign(this.wireCanvas.style,{position:'absolute',left:'0',top:'0',pointerEvents:'none',zIndex:'2147483647'});
      this.content.appendChild(this.wireCanvas);
    }
    if (this.wireCanvas) this.wireCanvas.style.display=enabled ? 'block' : 'none';
    this.wireEnabled=enabled;
    if (enabled && this.extent) this.render_wireframe();
  }
  render_wireframe() {
    this.wireCanvas.width=Math.ceil(this.extent.w); this.wireCanvas.height=Math.ceil(this.extent.h);
    const ctx=this.wireCanvas.getContext('2d'); ctx.strokeStyle='#6495ed'; this.draw_wireframe(ctx);
  }
  wireframe() {
    return {boxes:Object.fromEntries(Object.entries(this.boxes).filter(([id])=>this.matrices.has(id)).map(([id,r])=>[id,NCTVisualTransform.corners(r,this.matrices.get(id))])),
      guidelines:this.guidelines.map(line=>({from:NCTVisualTransform.point(this.parentMatrix,line.from),to:NCTVisualTransform.point(this.parentMatrix,line.to)}))};
  }
  draw_wireframe(ctx) {
    const wire=this.wireframe(), offset=this.extent;
    for (const corners of Object.values(wire.boxes)) { ctx.beginPath(); corners.forEach((p,i)=>i ? ctx.lineTo(p.x-offset.x,p.y-offset.y) : ctx.moveTo(p.x-offset.x,p.y-offset.y)); ctx.closePath(); ctx.stroke(); }
    for (const line of wire.guidelines) { ctx.beginPath(); ctx.moveTo(line.from.x-offset.x,line.from.y-offset.y); ctx.lineTo(line.to.x-offset.x,line.to.y-offset.y); ctx.stroke(); }
  }
  hit_test(id, point) {
    if (!this.matrices.has(id)) return {hit:false,diagnostic:'Unknown element'};
    return NCTVisualTransform.hit_test(this.boxes[id],this.matrices.get(id),point);
  }
  save_position() {
    if (this.scrolling && this.extent) this.savedPosition = {x:this.extent.x + this.viewport.scrollLeft, y:this.extent.y + this.viewport.scrollTop};
    return this.savedPosition ? {...this.savedPosition} : null;
  }
  restore_position(position) {
    if (!position || !Number.isFinite(position.x) || !Number.isFinite(position.y)) throw new Error('Invalid scroll position');
    this.savedPosition = {...position};
    if (this.scrolling && this.extent) {
      this.viewport.scrollLeft = position.x - this.extent.x;
      this.viewport.scrollTop = position.y - this.extent.y;
    }
  }
  apply(result) {
    if (!result?.ok || !result.clip_rect || !result.boxes) throw new Error('A successful host result with boxes and clip_rect is required');
    this.save_position();
    const viewport = result.clip_rect;
    const scrolling = result.overflow === 'scroll';
    const extent = scrolling ? result.scroll_bounds : viewport;
    if (!extent) throw new Error('Scroll bounds are required for scrolling');
    const parent = result.container_transform || [1,0,0,1,0,0];
    this.boxes = result.boxes; this.guidelines = result.guidelines || []; this.parentMatrix = parent;
    this.matrices.clear();
    Object.assign(this.viewport.style, {overflow:scrolling ? 'auto' : 'hidden', width:`${viewport.w}px`, height:`${viewport.h}px`, boxSizing:'content-box'});
    Object.assign(this.content.style, {width:`${extent.w}px`, height:`${extent.h}px`});
    for (const [id, box] of Object.entries(result.boxes)) {
      const element = this.elements.get(id);
      if (!element) continue;
      const matrix = NCTVisualTransform.multiply(parent, result.transforms?.[id] || [1,0,0,1,0,0]);
      this.matrices.set(id,matrix);
      const p = NCTVisualTransform.point(matrix,{x:box.x,y:box.y});
      Object.assign(element.style, {position:'absolute', boxSizing:'border-box', left:`${box.x - extent.x}px`, top:`${box.y - extent.y}px`, width:`${box.w}px`, height:`${box.h}px`, transformOrigin:'0 0', transform:`matrix(${matrix[0]},${matrix[1]},${matrix[2]},${matrix[3]},${p.x-box.x},${p.y-box.y})`});
    }
    this.extent = {...extent}; this.scrolling = scrolling;
    const position = this.savedPosition ?? {x:viewport.x,y:viewport.y};
    this.viewport.scrollLeft = scrolling ? position.x - extent.x : 0;
    this.viewport.scrollTop = scrolling ? position.y - extent.y : 0;
    if (this.wireEnabled) this.render_wireframe();
  }
}

/* Affine geometry shared by renderers and wireframe previews. */
class NCTVisualTransform {
  static multiply(a,b) { return [a[0]*b[0]+a[2]*b[1],a[1]*b[0]+a[3]*b[1],a[0]*b[2]+a[2]*b[3],a[1]*b[2]+a[3]*b[3],a[0]*b[4]+a[2]*b[5]+a[4],a[1]*b[4]+a[3]*b[5]+a[5]]; }
  static point(m,p) { return {x:m[0]*p.x+m[2]*p.y+m[4],y:m[1]*p.x+m[3]*p.y+m[5]}; }
  static make(rect,origin={x:0,y:0},scale={x:1,y:1},degrees=0,shear={x:0,y:0}) {
    const x=rect.x+origin.x,y=rect.y+origin.y,r=degrees*Math.PI/180,c=Math.cos(r),s=Math.sin(r),mul=this.multiply;
    return mul(mul(mul(mul([1,0,0,1,x,y],[c,s,-s,c,0,0]),[1,shear.y,shear.x,1,0,0]),[scale.x,0,0,scale.y,0,0]),[1,0,0,1,-x,-y]);
  }
  static corners(r,m) { return [{x:r.x,y:r.y},{x:r.x+r.w,y:r.y},{x:r.x+r.w,y:r.y+r.h},{x:r.x,y:r.y+r.h}].map(p=>this.point(m,p)); }
  static bounds(r,m) { const p=this.corners(r,m),xs=p.map(q=>q.x),ys=p.map(q=>q.y),x=Math.min(...xs),y=Math.min(...ys); return {x,y,w:Math.max(...xs)-x,h:Math.max(...ys)-y}; }
  static hit_test(r,m,p) { const d=m[0]*m[3]-m[1]*m[2]; if(Math.abs(d)<1e-9)return {hit:false,diagnostic:'Non-invertible transform'}; const x=p.x-m[4],y=p.y-m[5],lx=(m[3]*x-m[2]*y)/d,ly=(-m[1]*x+m[0]*y)/d; return {hit:lx>=r.x&&ly>=r.y&&lx<r.x+r.w&&ly<r.y+r.h,diagnostic:''}; }
}
