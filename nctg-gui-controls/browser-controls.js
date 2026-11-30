/* General UI building blocks. Host services are requested through events. */
var NCTBrowserControls=(function(){
  function create(kind){
    var state={value:0.35,selected:0,open:true,checked:false,playing:false,color:'#4a8af4',date:'2026-01-01',expanded:true},drag=false;
    function rect(g,x,y,w,h,fill){g.fillStyle=fill;g.fillRect(x,y,Math.max(0,w),Math.max(0,h));g.strokeStyle='#59616a';g.strokeRect(x+.5,y+.5,Math.max(0,w-1),Math.max(0,h-1));}
    function text(g,s,x,y,color){g.fillStyle=color||'#d5dce2';g.font='11px Inter, sans-serif';g.textAlign='left';g.textBaseline='middle';g.fillText(s,x,y);}
    function event(name,detail){if(typeof window!=='undefined')window.dispatchEvent(new CustomEvent('nct-control-request',{detail:{type:name,data:detail}}));}
    return {kind:kind,label:'',snapshot:function(){return Object.assign({},state);},restore:function(s){if(s&&typeof s==='object')Object.keys(state).forEach(function(k){if(typeof s[k]===typeof state[k])state[k]=s[k];});},
      draw:function(g,r){var x=r.x,y=r.y,w=r.w,h=r.h,t=NCTStudioThemes.get(),i;g.save();g.beginPath();g.rect(x,y,w,h);g.clip();
        if(kind==='scrollbar'){rect(g,x,y,w,h,t.well);var vertical=h>w, span=vertical?h:w;var thumb=Math.max(16,span*.25),pos=(span-thumb)*state.value;rect(g,x+(vertical?0:pos),y+(vertical?pos:0),vertical?w:thumb,vertical?thumb:h,t.surface);}
        else if(kind==='spinner'){var cx=x+w/2,cy=y+h/2,rad=Math.max(4,Math.min(w,h)*.32);for(i=0;i<8;i++){var a=i*Math.PI/4;g.strokeStyle=i===0?t.accent:'rgba(170,190,205,'+(0.16+i*.06)+')';g.lineWidth=Math.max(2,rad*.16);g.beginPath();g.moveTo(cx+Math.cos(a)*rad*.5,cy+Math.sin(a)*rad*.5);g.lineTo(cx+Math.cos(a)*rad,cy+Math.sin(a)*rad);g.stroke();}}
        else if(kind==='tooltip'){rect(g,x,y,w,h,'#3b3c33');text(g,'Helpful information',x+8,y+h/2,'#f1e9bb');}
        else if(kind==='colorPicker'){rect(g,x,y,w,h,t.well);rect(g,x+5,y+5,Math.min(30,w*.25),h-10,state.color);text(g,state.color,x+42,y+h/2);}
        else if(kind==='filePicker'){rect(g,x,y,w,h,t.well);text(g,'Choose file…',x+8,y+h/2);rect(g,x+w-65,y+3,62,h-6,t.surface);text(g,'Browse',x+w-58,y+h/2);}
        else if(kind==='dateTimePicker'){rect(g,x,y,w,h,t.well);text(g,state.date,x+8,y+14);text(g,'▾',x+w-16,y+14);if(state.expanded&&h>55){var cw=w/7,ch=(h-28)/7;['S','M','T','W','T','F','S'].forEach(function(d,k){text(g,d,x+k*cw+4,y+32);});for(i=0;i<31;i++){var col=i%7,row=Math.floor(i/7);if(i===state.selected){g.fillStyle=t.accentDark;g.fillRect(x+col*cw,y+39+row*ch,cw-2,ch-2);}text(g,String(i+1),x+col*cw+4,y+44+row*ch);}}}
        else if(kind==='disclosure'){rect(g,x,y,w,h,t.well);rect(g,x,y,w,27,t.surface);text(g,(state.expanded?'▾':'▸')+'  Details',x+7,y+14);if(state.expanded&&h>35)text(g,'Section content',x+12,y+44,t.muted);}
        else if(kind==='dialog'){rect(g,x,y,w,h,'rgba(0,0,0,.75)');var dx=x+w*.12,dy=y+h*.14,dw=w*.76,dh=h*.72;rect(g,dx,dy,dw,dh,t.surface);text(g,'Dialog',dx+8,dy+15);text(g,'Message',dx+8,dy+dh*.52);rect(g,dx+dw-64,dy+dh-27,55,21,t.accentDark);text(g,'OK',dx+dw-49,dy+dh-16);}
        else if(kind==='mediaTransport'){rect(g,x,y,w,h,t.surface);text(g,state.playing?'❚❚':'▶',x+8,y+h/2);rect(g,x+34,y+h/2-3,Math.max(10,w-120),6,t.well);g.fillStyle=t.accent;g.fillRect(x+34,y+h/2-3,Math.max(10,w-120)*state.value,6);text(g,'♪  ▣',x+w-65,y+h/2);}
        else if(kind==='treeView'){rect(g,x,y,w,h,t.well);['▾  Bookmarks','    ▸  Folder','       Page','▸  History'].forEach(function(v,k){if(k===state.selected){g.fillStyle=t.accentDark;g.fillRect(x+2,y+k*24+2,w-4,23);}text(g,v,x+8,y+k*24+14);});}
        else if(kind==='dataTable'){rect(g,x,y,w,h,t.well);rect(g,x,y,w,24,t.surface);['Name','Status','Date'].forEach(function(v,k){text(g,v,x+7+k*w/3,y+12);});for(i=0;i<3;i++){if(state.selected===i){g.fillStyle=t.accentDark;g.fillRect(x+2,y+25+i*25,w-4,24);}text(g,['Item '+(i+1),'Ready','Today'][0],x+7,y+38+i*25);text(g,'Ready',x+w/3+7,y+38+i*25);text(g,'Today',x+2*w/3+7,y+38+i*25);}}
        else {rect(g,x,y,w,h,t.surface);var lines=kind==='autocompletePopup'?['Search or enter address','Example result','Another result']:['Open','Save','────────','More  ▸'];lines.forEach(function(v,k){if(k===state.selected){g.fillStyle=t.accentDark;g.fillRect(x+2,y+k*25+2,w-4,24);}text(g,v,x+8,y+k*25+14);});}
        g.restore();},
      down:function(r,p){var n=Math.max(0,Math.floor((p.y-r.y)/25));if(kind==='mediaTransport' && p.x<r.x+30)state.playing=!state.playing;else if(kind==='scrollbar'||kind==='mediaTransport'){drag=true;this.move(r,p);}else if(kind==='disclosure')state.expanded=!state.expanded;else if(kind==='dateTimePicker'){if(p.y<r.y+28)state.expanded=!state.expanded;else{state.selected=Math.max(0,Math.min(30,Math.floor((p.y-r.y-39)/((r.h-28)/7))*7+Math.floor((p.x-r.x)/(r.w/7))));state.date='2026-01-'+String(state.selected+1).padStart(2,'0');}}else if(kind==='colorPicker')event('color-picker',{value:state.color});else if(kind==='filePicker')event('file-picker',{});else if(kind==='dialog')state.open=!state.open;else state.selected=n;return true;},
      move:function(r,p){if(!drag)return;var f=kind==='scrollbar'&&r.h>r.w?(p.y-r.y)/r.h:(p.x-r.x)/r.w;state.value=Math.max(0,Math.min(1,f));},up:function(){drag=false;}};
  }
  return {create:create};
}());
