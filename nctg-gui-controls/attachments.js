/* Element-edge links for independent canvas objects. */
var NCTAttachments = (function () {
  var edges = {left:'x',right:'x',top:'y',bottom:'y'};
  function value(item, edge) { return edge === 'left' ? item.x : edge === 'right' ? item.x+item.w : edge === 'top' ? item.y : item.y+item.h; }
  function eligible(item) { return item && !item.parent; }
  function resolve(items) {
    var roots = items.filter(eligible), container = new NCT.LayoutContainer({x:0,y:0,w:1,h:1});
    roots.forEach(function (it) {
      var links = (it.attachments || []).filter(function (a) { return roots.some(function (target) { return target.id === a.target; }); });
      container.add(String(it.id), {x:it.x,y:it.y,w:it.w,h:it.h}, links.map(function (a) {
        return {edge:a.edge,target:String(a.target),target_edge:a.target_edge,offset:a.offset,hard:true};
      }));
    });
    return container.layout();
  }
  function attach(items, item, link) {
    var target = items.find(function (it) { return it.id === link.target; });
    if (!eligible(item) || !eligible(target) || target === item || !edges[link.edge] || edges[link.edge] !== edges[link.target_edge] || !Number.isFinite(link.offset)) return {ok:false,error:'Choose independent objects and compatible edges.'};
    var old = item.attachments || [];
    item.attachments = old.filter(function (a) { return edges[a.edge] !== edges[link.edge]; }).concat([link]);
    var result = resolve(items);
    if (!result.ok) { item.attachments = old; return {ok:false,error:'Attachment would create a dependency cycle.'}; }
    return {ok:true};
  }
  function candidates(items, item, distance) {
    if (!eligible(item)) return [];
    var out=[];
    items.forEach(function (other) {
      if (!eligible(other) || other === item) return;
      [['left','right'],['right','left'],['top','bottom'],['bottom','top'],['left','left'],['right','right'],['top','top'],['bottom','bottom']].forEach(function (pair) {
        var axis=edges[pair[0]], overlap=axis==='x' ? Math.min(item.y+item.h,other.y+other.h)-Math.max(item.y,other.y) : Math.min(item.x+item.w,other.x+other.w)-Math.max(item.x,other.x);
        var offset=value(item,pair[0])-value(other,pair[1]);
        if (overlap>=0 && Math.abs(offset)<=distance) out.push({edge:pair[0],target:other.id,target_edge:pair[1],offset:offset,score:Math.abs(offset)});
      });
    });
    return out.sort(function(a,b){ return a.score-b.score; });
  }
  function updateOffsets(items, item) {
    (item.attachments || []).forEach(function(a) { var target=items.find(function(t){return t.id===a.target;}); if(target) a.offset=value(item,a.edge)-value(target,a.target_edge); });
  }
  return {value:value,eligible:eligible,resolve:resolve,attach:attach,candidates:candidates,updateOffsets:updateOffsets};
})();
