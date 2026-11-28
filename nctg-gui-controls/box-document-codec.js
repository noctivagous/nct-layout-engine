/* Convert saved editor records to an independent box/component document. */
var NCTBoxDocumentCodec = (function () {
  function encode(boxes, items) {
    var byBox=Object.create(null), components=[];
    items.forEach(function(item) {
      if(!item.boxId || byBox[item.boxId]) throw new Error('Missing or duplicate box ID');
      byBox[item.boxId]=item;
    });
    var records=boxes.map(function(box) {
      var item=byBox[box.id]; if(!item) throw new Error('Box has no editor record: '+box.id);
      var copy=JSON.parse(JSON.stringify(item));
      delete copy.x;delete copy.y;delete copy.w;delete copy.h;delete copy.parentIdx;delete copy.memberOrder;
      if(box.componentId) {
        copy.id=box.componentId; components.push(copy);
        return Object.assign({},box);
      }
      // Empty boxes need no component record; box metadata is kept on the box.
      var result=Object.assign({},box); result.editor=copy; return result;
    });
    NCTBoxDocument.create({boxes:records,components:components});
    return {boxes:records,components:components};
  }
  function decode(document) {
    var model=NCTBoxDocument.create(document), boxes=document.boxes || [], index=Object.create(null);
    boxes.forEach(function(box,i){index[box.id]=i;});
    return boxes.map(function(box){
      var record=box.componentId ? model.components[box.componentId] : box.editor;
      if(!record) throw new Error('Missing box editor metadata: '+box.id);
      var item=JSON.parse(JSON.stringify(record)); delete item.id;
      item.boxId=box.id;item.componentId=box.componentId;
      item.x=box.rect.x;item.y=box.rect.y;item.w=box.rect.w;item.h=box.rect.h;
      item.parentIdx=box.parentId == null ? -1 : index[box.parentId];
      item.memberOrder=box.parentId == null ? -1 : model.hierarchy.boxes[box.parentId].children.indexOf(box.id);
      return item;
    });
  }
  return {encode:encode,decode:decode};
})();
