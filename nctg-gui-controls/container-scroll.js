/* Scroll geometry stays independent of the layout coordinates of children. */
var NCTContainerScroll = (function () {
  function bounds(viewport, children) {
    var left=viewport.x, top=viewport.y, right=viewport.x+viewport.w, bottom=viewport.y+viewport.h;
    children.forEach(function(child){left=Math.min(left,child.x);top=Math.min(top,child.y);right=Math.max(right,child.x+child.w);bottom=Math.max(bottom,child.y+child.h);});
    return {x:left,y:top,w:right-left,h:bottom-top};
  }
  function clamp(viewport, content, offset, axis) {
    var minX=content.x-viewport.x,maxX=content.x+content.w-viewport.x-viewport.w;
    var minY=content.y-viewport.y,maxY=content.y+content.h-viewport.y-viewport.h;
    return {x:axis==='y'?0:Math.max(minX,Math.min(maxX,Number(offset.x)||0)),
      y:axis==='x'?0:Math.max(minY,Math.min(maxY,Number(offset.y)||0))};
  }
  return {bounds:bounds,clamp:clamp};
}());
