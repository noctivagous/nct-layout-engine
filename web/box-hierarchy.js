/* Platform-neutral box hierarchy with optional component references. */
var NCTBoxHierarchy = (function () {
  // Independent box hierarchy; component IDs are external stable identifiers.
  function documentModel(snapshot) {
    var boxes=Object.create(null), components=Object.create(null);
    function addBox(id,rect,parentId) {
      if (boxes[id]) throw new Error('Duplicate LayoutBox ID');
      if (parentId != null && !boxes[parentId]) throw new Error('Unknown parent LayoutBox');
      var box={id:id,rect:{x:rect.x,y:rect.y,w:rect.w,h:rect.h},componentId:null};
      if(typeof id!=="string" || !id || ![rect.x,rect.y,rect.w,rect.h].every(Number.isFinite) || rect.w<0 || rect.h<0) throw new Error("Invalid LayoutBox");box.parentId=parentId == null ? null : parentId;box.children=[];
      boxes[id]=box;if(box.parentId)boxes[box.parentId].children.push(id);return box;
    }
    function attach(boxId,componentId) {
      var box=boxes[boxId];if(!box) throw new Error('Unknown LayoutBox');
      if(typeof componentId!=='string'||!componentId) throw new Error('Invalid component ID');
      if(box.componentId && box.componentId!==componentId) throw new Error('LayoutBox already occupied');
      if(components[componentId] && components[componentId]!==boxId) throw new Error('Component already attached');
      box.componentId=componentId;components[componentId]=boxId;
    }
    function removeComponent(boxId) {
      var box=boxes[boxId];if(!box) throw new Error('Unknown LayoutBox');
      var old=box.componentId;if(old)delete components[old];box.componentId=null;return old;
    }
    function reparent(boxId,parentId) {
      var box=boxes[boxId],parent=parentId == null ? null : boxes[parentId];
      if(!box || (parentId!=null&&!parent)) throw new Error('Unknown LayoutBox');
      for(var cursor=parent;cursor;cursor=cursor.parentId?boxes[cursor.parentId]:null) if(cursor.id===boxId)throw new Error('LayoutBox cycle');
      if(box.parentId) boxes[box.parentId].children=boxes[box.parentId].children.filter(function(id){return id!==boxId;});
      box.parentId=parentId == null ? null : parentId;if(parent)parent.children.push(boxId);
    }
    function replace(boxId,componentId) {
      var box=boxes[boxId]; if(!box) throw new Error('Unknown LayoutBox');
      if(typeof componentId!=='string'||!componentId) throw new Error('Invalid component ID');
      if(components[componentId] && components[componentId]!==boxId) throw new Error('Component already attached');
      var old=box.componentId;
      if(old) delete components[old];
      box.componentId=componentId; components[componentId]=boxId;
      return old;
    }
    function removeBox(boxId) {
      var box=boxes[boxId]; if(!box) throw new Error('Unknown LayoutBox');
      if(box.children.length) throw new Error('Remove child boxes first');
      if(box.componentId) throw new Error('Detach component first');
      if(box.parentId) boxes[box.parentId].children=boxes[box.parentId].children.filter(function(id){return id!==boxId;});
      delete boxes[boxId];
    }
    // layout config rides on the box record so the document snapshot stays
    // authoritative for scaffold geometry without a side channel.
    function serialize() { return Object.keys(boxes).map(function(id){var b=boxes[id];var out={id:b.id,rect:Object.assign({},b.rect),parentId:b.parentId,children:b.children.slice(),componentId:b.componentId};if(b.layout!==undefined)out.layout=JSON.parse(JSON.stringify(b.layout));if(Number.isInteger(b.columnSlot))out.columnSlot=b.columnSlot;return out;}); }
    if(snapshot) {
      var pending=snapshot.slice();
      while(pending.length) {
        var progress=false;
        pending=pending.filter(function(b){if(b.parentId!=null&&!boxes[b.parentId])return true;var box=addBox(b.id,b.rect,b.parentId);if(b.layout!==undefined)box.layout=JSON.parse(JSON.stringify(b.layout));if(Number.isInteger(b.columnSlot))box.columnSlot=b.columnSlot;if(b.componentId!=null)attach(box.id,b.componentId);progress=true;return false;});
        if(!progress) throw new Error('Invalid or cyclic LayoutBox hierarchy');
      }
      snapshot.forEach(function(b){if(b.children){var existing=boxes[b.id].children;if(b.children.length!==existing.length||new Set(b.children).size!==existing.length||b.children.some(function(id){return existing.indexOf(id)<0;}))throw new Error('Invalid LayoutBox child order');boxes[b.id].children=b.children.slice();}});
    }
    return {boxes:boxes,addBox:addBox,attach:attach,detach:removeComponent,replace:replace,removeBox:removeBox,reparent:reparent,serialize:serialize};
  }
  return {create:documentModel};
})();
