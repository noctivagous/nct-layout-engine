/* Optional shaded scaffold surfaces, painted behind contents and guides. */
var NCTLayoutSurface = (function () {
  function draw(g,it,stage,env) {
    if(!NCTStudioThemes.get().dimensional || !it.layout) return;
    var b=env.bodyOf(it), p=it.layout, x=stage.x+b.x, y=stage.y+b.y;
    if(b.w<=0 || b.h<=0)return;
    g.save();g.beginPath();g.rect(x,y,b.w,b.h);g.clip();
    // Explicit style attachments retain their own panel fill.
    if(!(it.modules || []).some(function(m){return m.enabled && m.type==='style';})) {
      var panel=g.createLinearGradient(0,y,0,y+b.h);
      panel.addColorStop(0,'rgba(48,51,57,.50)');panel.addColorStop(1,'rgba(22,24,28,.38)');
      g.fillStyle=panel;g.fillRect(x,y,b.w,b.h);
    }
    function cell(cx,cy,w,h,index) {
      if(w<=0 || h<=0)return;
      var tint=g.createLinearGradient(0,cy,0,cy+h);
      tint.addColorStop(0,index%2?'rgba(74,138,244,.15)':'rgba(74,138,244,.11)');
      tint.addColorStop(1,'rgba(74,138,244,.035)');
      g.fillStyle=tint;g.fillRect(cx,cy,w,h);
      g.strokeStyle='rgba(115,167,245,.20)';g.lineWidth=1;
      g.strokeRect(cx+.5,cy+.5,Math.max(0,w-1),Math.max(0,h-1));
    }
    if(/^(columns|masonry|stagger)$/.test(p.type)) {
      var tracks=env.trackGeom(it);
      if(tracks)tracks.tracks.forEach(function(track,i){cell(stage.x+track.l,y,track.r-track.l,b.h,i);});
    } else if(p.type==='matrix') {
      var grid=NCTLayout.matrixGeom(p,b.w), gutter=p.gutter||0, gap=p.gap||0;
      for(var row=0;row<grid.rows;row++) for(var col=0;col<grid.cols;col++)
        cell(x+col*(grid.cell+gutter),y+row*(grid.cell+gap),grid.cell,grid.cell,row+col);
    } else if(p.type==='flow'||p.type==='stack'||p.type==='baseline'||p.type==='hstack'||p.type==='zstack'||p.type==='split') {
      env.memsOf(it).forEach(function(child,i){if(!child._mhidden)cell(stage.x+child.x,stage.y+child.y,child.w,child.h,i);});
    }
    g.restore();
  }
  return {draw:draw};
}());
