/* A persistent geometry owner, separate from its attached component. */
var NCTLayoutBox = (function () {
  function create(id, rect, componentId) {
    if (typeof id !== 'string' || !id) throw new Error('LayoutBox requires an ID');
    var box={id:id, rect:{x:rect.x,y:rect.y,w:rect.w,h:rect.h}, componentId:componentId == null ? null : componentId};
    if (![rect.x,rect.y,rect.w,rect.h].every(Number.isFinite) || rect.w<0 || rect.h<0) throw new Error('Invalid LayoutBox rectangle');
    return box;
  }
  function bind(item, box) {
    if (box.componentId != null && box.componentId !== item.id) throw new Error('LayoutBox already has a component');
    box.componentId=item.id;
    item.box=box;
    ['x','y','w','h'].forEach(function(key){
      Object.defineProperty(item,key,{enumerable:true,configurable:true,get:function(){return box.rect[key];},set:function(value){box.rect[key]=value;}});
    });
    return item;
  }
  function detach(item) {
    var box=item.box;
    if (!box) return null;
    var rect=Object.assign({},box.rect);
    ['x','y','w','h'].forEach(function(key){delete item[key];item[key]=rect[key];});
    box.componentId=null; delete item.box;
    return box;
  }
  // Move a component between existing boxes. If occupied, exchange components;
  // box geometry and box-level attachments remain with their original boxes.
  function transfer(items, source, destination) {
    if (!source || !destination || source === destination || source.layout || destination.layout || !source.componentId)
      throw new Error('Choose two different component boxes');
    var keys=['kind','label','ctl','modules','componentId','template','hidden','presentation'];
    var src={}, dst={}; keys.forEach(function(k){src[k]=source[k];dst[k]=destination[k];});
    keys.forEach(function(k){destination[k]=src[k]; source[k]=dst[k];});
    if (!source.componentId) {source.kind='emptybox';source.label='Empty Layout Box';source.ctl=null;source.modules=[];source.template=null;}
    // References identify components even though the current runtime uses item IDs.
    items.forEach(function(item){(item.modules||[]).forEach(function(m){
      if(!m.config) return;
      ['target','source'].forEach(function(k){
        if(m.config[k]===source.id)m.config[k]=destination.id;
        else if(dst.componentId && m.config[k]===destination.id)m.config[k]=source.id;
      });
    });});
    return {source:source,destination:destination};
  }
  function documentModel(snapshot) { return NCTBoxHierarchy.create(snapshot); }
  return {create:create,bind:bind,detach:detach,transfer:transfer,documentModel:documentModel};
})();
