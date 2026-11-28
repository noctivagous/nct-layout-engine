/* Context actions for document-backed layout boxes. */
var NCTBuilderContextMenu = (function () {
  function create(actions) {
    var menu=document.createElement('div');
    menu.className='box-context-menu'; menu.hidden=true; menu.setAttribute('aria-label','Layout box actions');
    document.body.appendChild(menu);
    function close(){menu.hidden=true; menu.replaceChildren();}
    function button(host,label,action,disabled) {
      var b=document.createElement('button'); b.type='button'; b.textContent=label; b.disabled=!!disabled;
      b.addEventListener('click',function(){close(); action();}); host.appendChild(b);
    }
    function section(host,label) {
      var detail=document.createElement('details'), summary=document.createElement('summary');
      summary.textContent=label; detail.appendChild(summary); host.appendChild(detail); return detail;
    }
    function open(it,x,y) {
      menu.replaceChildren();
      if(actions.hasSelection && actions.hasSelection())button(menu,'Wrap Selected Objects in Layout Box',actions.wrapSelected,!actions.canWrap());
      button(menu,'Expand to Parent Bounds',function(){actions.expand(it);});
      var split=section(menu,'Subdivide');
      button(split,'Horizontally',function(){actions.split(it,'horizontal');});
      button(split,'Vertically',function(){actions.split(it,'vertical');});
      var move=section(menu,'Move Layout Box Position');
      ['Left','Right','Up','Down'].forEach(function(dir){button(move,dir,function(){actions.move(it,dir);},!actions.canMove(it,dir));});
      var insert=section(menu,'Insert'), groups={};
      actions.kinds.forEach(function(def){
        if(def.kind==='emptybox' || def.template || (!def.make && !def.layout)) return;
        var name=def.group === 'LAYOUT' ? 'Layout Scaffolds' : def.group === 'PRINT' ? 'Text and Images' : 'Controls';
        (groups[name] || (groups[name]=[])).push(def);
      });
      Object.keys(groups).forEach(function(name){var group=section(insert,name);groups[name].forEach(function(def){button(group,def.label,function(){actions.insert(it,def.kind);});});});
      menu.hidden=false; menu.style.left='0px'; menu.style.top='0px';
      var r=menu.getBoundingClientRect();
      menu.style.left=Math.max(0,Math.min(x,window.innerWidth-r.width-4))+'px';
      menu.style.top=Math.max(0,Math.min(y,window.innerHeight-r.height-4))+'px';
    }
    document.addEventListener('pointerdown',function(e){if(!menu.hidden && !menu.contains(e.target))close();});
    document.addEventListener('keydown',function(e){if(e.key==='Escape')close();});
    window.addEventListener('resize',close);
    return {open:open,close:close};
  }
  return {create:create};
}());
