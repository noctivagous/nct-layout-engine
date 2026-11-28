/* Presentation is separate from the component's layout box and control state. */
var NCTControlPresentation = (function () {
  function inner(r, p) {
    var b={x:r.x,y:r.y,w:r.w,h:r.h}, side=p && p.labelPosition;
    if(side==='above'){b.y+=16;b.h=Math.max(1,b.h-16);}
    if(side==='below')b.h=Math.max(1,b.h-16);
    if(side==='left'){b.x+=16;b.w=Math.max(1,b.w-16);}
    if(side==='right')b.w=Math.max(1,b.w-16);
    return b;
  }
  function rotated(ctl,p){return p && ((ctl.kind==='fader' && p.orientation==='horizontal') || (ctl.kind==='trim' && p.orientation==='vertical'));}
  function localRect(b){return {x:0,y:0,w:b.h,h:b.w};}
  function draw(g,ctl,r,p,label) {
    if(p && p.style && !p._drawingStyle) return NCTStudioThemes.withTheme(p.style,function(){draw(g,ctl,r,Object.assign({},p,{_drawingStyle:true}),label);});
    if(!p){ctl.draw(g,r);return;}
    var b=inner(r,p), hide=ctl.label;
    g.save();g.__nctHiddenLabel=hide || '';
    if(rotated(ctl,p)) {g.translate(b.x+b.w,b.y);g.rotate(Math.PI/2);ctl.draw(g,localRect(b));}
    else ctl.draw(g,b);
    g.restore();g.__nctHiddenLabel='';
    if(p.labelPosition && p.labelPosition!=='none') {
      var text=p.labelText || ctl.label || label || '';
      g.save();g.fillStyle='#c8cacc';g.font='10px Inter, sans-serif';g.textAlign='center';g.textBaseline='middle';
      if(p.labelPosition==='left'||p.labelPosition==='right') {
        g.translate(p.labelPosition==='left'?r.x+8:r.x+r.w-8,r.y+r.h/2);g.rotate(-Math.PI/2);g.fillText(text,0,0);
      } else g.fillText(text,r.x+r.w/2,p.labelPosition==='above'?r.y+8:r.y+r.h-8);
      g.restore();
    }
  }
  function pointer(ctl,method,r,p,point) {
    if(!ctl || !ctl[method])return;
    if(!p)return ctl[method](r,point);
    var b=inner(r,p);
    if(rotated(ctl,p))return ctl[method](localRect(b),{x:point.y-b.y,y:b.x+b.w-point.x});
    return ctl[method](b,point);
  }
  function apply(ctl,p) {
    if(!ctl || !p)return;
    if(ctl.kind==='slider-field' && p.orientation)ctl.orientation=p.orientation;
    if(ctl.kind==='text' && typeof p.text==='string')ctl.text=p.text;
    if(ctl.kind==='image' && p.aspect)ctl.aspect=p.aspect;
    if(ctl.kind==='seg' && Array.isArray(p.options) && p.options.length)ctl.options=p.options;
  }
  return {draw:draw,pointer:pointer,apply:apply};
}());
