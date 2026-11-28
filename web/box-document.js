/* Authoritative independent boxes and component records for a canvas document. */
var NCTBoxDocument = (function () {
  function create(snapshot) {
    snapshot=snapshot || {};
    var hierarchy=NCTBoxHierarchy.create(snapshot.boxes || []);
    var components=Object.create(null);
    (snapshot.components || []).forEach(function(component){
      if (!component.id || components[component.id]) throw new Error('Invalid or duplicate component ID');
      components[component.id]=JSON.parse(JSON.stringify(component));
    });
    Object.keys(hierarchy.boxes).forEach(function(id){var component=hierarchy.boxes[id].componentId;if(component && !components[component]) throw new Error('Missing attached component: '+component);});
    function addComponent(component) {
      if(!component || !component.id || components[component.id]) throw new Error('Invalid or duplicate component ID');
      components[component.id]=JSON.parse(JSON.stringify(component));
    }
    function attach(boxId,componentId) {
      if(!components[componentId]) throw new Error('Unknown component');
      hierarchy.attach(boxId,componentId);
    }
    function replace(boxId,componentId) {
      if(!components[componentId]) throw new Error('Unknown component');
      return hierarchy.replace(boxId,componentId);
    }
    function moveComponent(sourceBoxId, destinationBoxId) {
      if (sourceBoxId === destinationBoxId) throw new Error('Choose different boxes');
      var source=hierarchy.boxes[sourceBoxId], destination=hierarchy.boxes[destinationBoxId];
      if (!source || !destination) throw new Error('Unknown LayoutBox');
      if (!source.componentId) throw new Error('Source box is empty');
      var moving=source.componentId, displaced=destination.componentId;
      hierarchy.detach(sourceBoxId);
      if (displaced) hierarchy.detach(destinationBoxId);
      hierarchy.attach(destinationBoxId,moving);
      if (displaced) hierarchy.attach(sourceBoxId,displaced);
      return {moved:moving, displaced:displaced};
    }
    // Remove a complete branch, children first, along with owned components.
    function removeSubtree(boxId) {
      if (!hierarchy.boxes[boxId]) throw new Error('Unknown LayoutBox');
      var ids=[], removedComponents=[];
      function visit(id) {
        var box=hierarchy.boxes[id];
        box.children.slice().forEach(visit);
        var component=hierarchy.detach(id);
        if(component) { removedComponents.push(component); delete components[component]; }
        hierarchy.removeBox(id);
        ids.push(id);
      }
      visit(boxId);
      return {boxes:ids,components:removedComponents};
    }
    function snapshotDocument() {
      return {boxes:hierarchy.serialize(),components:Object.keys(components).map(function(id){return JSON.parse(JSON.stringify(components[id]));})};
    }
    return {hierarchy:hierarchy,components:components,addComponent:addComponent,attach:attach,replace:replace,moveComponent:moveComponent,removeSubtree:removeSubtree,snapshot:snapshotDocument};
  }
  return {create:create};
})();
