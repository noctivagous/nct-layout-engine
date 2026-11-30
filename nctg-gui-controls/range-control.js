/* Shared value and pointer behavior for linear and circular range controls. */
var NCTRangeControl=(function(){
  function clamp(value,min,max){return Math.max(min,Math.min(max,value));}
  function create(options){
    options=options||{};var min=options.min===undefined?0:options.min,max=options.max===undefined?1:options.max,value=options.value===undefined?min:options.value,startY=0,startValue=value;
    function set(next){if(Number.isFinite(next))value=options.unbounded?next:clamp(next,min,max);}
    set(value);
    return {get value(){return value;},set value(v){set(v);},set:set,
      begin:function(p){startY=p.y;startValue=value;},
      relative:function(p){set(startValue+(startY-p.y)/(options.sensitivity||160)*(max-min));},
      position:function(r,p,axis){var f=axis==='vertical'?1-(p.y-r.y)/Math.max(1,r.h):(p.x-r.x)/Math.max(1,r.w);set(min+f*(max-min));},
      normalized:function(){return options.unbounded?((value%1)+1)%1:(value-min)/(max-min);}};
  }
  function cellAt(r,p,columns,rows){var col=clamp(Math.floor((p.x-r.x)/Math.max(1,r.w)*columns),0,columns-1),row=clamp(Math.floor((p.y-r.y)/Math.max(1,r.h)*rows),0,rows-1);return row*columns+col;}
  function select(current,index,multiple){if(!multiple)return index;var result=current.slice();result[index]=!result[index];return result;}
  function linear(r,value,axis,inset){inset=inset||0;var vertical=axis==='vertical',length=Math.max(0,(vertical?r.h:r.w)-2*inset),f=clamp(value,0,1);return {x:vertical?r.x+r.w/2:r.x+inset+length*f,y:vertical?r.y+inset+length*(1-f):r.y+r.h/2,start:vertical?r.y+inset:r.x+inset,length:length};}
  function circular(r,value){var radius=Math.max(2,Math.min(r.w,r.h-24)/2-3),angle=(-240+clamp(value,0,1)*300)*Math.PI/180;return {x:r.x+r.w/2,y:r.y+r.h/2-6,radius:radius,angle:angle};}
  function paintLinear(g,r,value,style){var p=linear(r,value,'horizontal'),y=p.y;g.fillStyle=style.track;g.fillRect(r.x,y-3,r.w,6);g.fillStyle=style.fill;g.fillRect(r.x+(style.inset||0),y-2,Math.max(0,(r.w-(style.inset||0)*2)*clamp(value,0,1)),4);style.thumb(g,{x:p.x-style.thumbWidth/2,y:y-style.thumbHeight/2,w:style.thumbWidth,h:style.thumbHeight});return p;}
  function faderGeometry(r,value){var x=r.x+r.w/2,width=Math.min(36,Math.max(14,r.w*.55)),track={x:x-width/2,y:r.y+2,w:width,h:Math.max(0,r.h-4)},height=Math.min(34,Math.max(12,track.h*.25)),center=linear(track,value,'vertical').y;return {track:track,centerX:x,thumb:{x:track.x+2,y:Math.max(track.y,Math.min(track.y+track.h-height,center-height/2)),w:Math.max(0,width-4),h:height}};}
  function paintFader(g,r,value,style){var geometry=faderGeometry(r,value),track=geometry.track,thumb=geometry.thumb;style.track(g,track);g.fillStyle=style.rail;g.fillRect(geometry.centerX-1,track.y+4,2,Math.max(0,track.h-8));style.thumb(g,thumb);g.fillStyle=style.mark;g.fillRect(thumb.x+5,thumb.y+thumb.h/2,Math.max(0,thumb.w-10),1);return geometry;}
  return {create:create,clamp:clamp,cellAt:cellAt,select:select,geometry:{linear:linear,circular:circular,fader:faderGeometry},paint:{linear:paintLinear,fader:paintFader}};
}());
