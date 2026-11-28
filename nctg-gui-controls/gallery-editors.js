/* Interactive, serializable editor widgets inspired by the gallery references. */
var NCTGalleryEditors=(function(){
  var defaults={
    pianoRoll:{columns:16,rows:8,cells:Array(128).fill(false)},
    clipLauncher:{columns:4,rows:6,selected:-1},
    modMatrix:{columns:6,rows:5,cells:Array(30).fill(false)},
    automation:{points:[{x:.05,y:.7,hx:.1,hy:0},{x:.35,y:.3,hx:-.08,hy:.15},{x:.7,y:.6,hx:.12,hy:-.1},{x:.95,y:.2,hx:0,hy:0}]},
    lfo:{shape:'sine',samples:Array.from({length:40},function(_,i){return .5-.4*Math.sin(i/39*Math.PI*2);})},
    angleWedge:{low:30,high:150},rotaryBipolar:{value:0}
  };
  function copy(v){return JSON.parse(JSON.stringify(v));}
  function clamp(v,a,b){return Math.max(a,Math.min(b,v));}
  function create(kind){
    if(!defaults[kind])throw new Error('Unknown gallery editor');var state=copy(defaults[kind]),drag=null;
    function xy(r,p){return{x:clamp((p.x-r.x)/Math.max(1,r.w),0,1),y:clamp((p.y-r.y)/Math.max(1,r.h),0,1)};}
    function label(g,text,x,y,color){g.fillStyle=color;g.font='10px Inter, sans-serif';g.textAlign='center';g.textBaseline='middle';g.fillText(String(text),x,y);}
    function panel(g,r){var t=NCTStudioThemes.get();g.fillStyle=t.well;g.fillRect(r.x,r.y,r.w,r.h);g.strokeStyle=t.border;g.strokeRect(r.x+.5,r.y+.5,r.w-1,r.h-1);}
    function editorArea(r){return kind==='lfo'?{x:r.x,y:r.y+26,w:r.w,h:Math.max(1,r.h-26)}:r;}
    function graphPoint(r,p){return{x:r.x+p.x*r.w,y:r.y+p.y*r.h};}
    var ctl={kind:kind,snapshot:function(){return copy(state);},restore:function(v){if(!v||typeof v!=='object')return;Object.keys(state).forEach(function(k){if(v[k]!==undefined && typeof v[k]===typeof defaults[kind][k] && (!Array.isArray(defaults[kind][k])||Array.isArray(v[k])))state[k]=copy(v[k]);});},
      draw:function(g,r){var t=NCTStudioThemes.get(),i;panel(g,r);
        if(kind==='pianoRoll'||kind==='clipLauncher'||kind==='modMatrix'){
          var cw=r.w/state.columns,ch=r.h/state.rows;
          for(i=0;i<state.columns*state.rows;i++){
            var x=r.x+(i%state.columns)*cw,y=r.y+Math.floor(i/state.columns)*ch,on=kind==='clipLauncher'?state.selected===i:!!state.cells[i];
            g.fillStyle=on?t.accentDark:((Math.floor(i/state.columns)%2)?'#1a1e23':'#20242a');g.fillRect(x+1,y+1,Math.max(0,cw-2),Math.max(0,ch-2));
            if(on){g.strokeStyle=t.accent;g.strokeRect(x+1.5,y+1.5,Math.max(0,cw-3),Math.max(0,ch-3));}
            if(kind==='clipLauncher' && cw>30 && ch>14)label(g,'CLIP '+(i+1),x+cw/2,y+ch/2,on?t.accentText:t.muted);
          }
        }else if(kind==='automation'){
          function handle(p){return {x:p.x+(Number.isFinite(p.hx)?p.hx:0),y:p.y+(Number.isFinite(p.hy)?p.hy:0)};}
          g.strokeStyle=t.accent;g.lineWidth=2;g.beginPath();state.points.forEach(function(p,i){var q=graphPoint(r,p);if(i){var prev=state.points[i-1],h1=graphPoint(r,handle(prev)),h2=graphPoint(r,{x:p.x-(p.hx||0),y:p.y-(p.hy||0)});g.bezierCurveTo(h1.x,h1.y,h2.x,h2.y,q.x,q.y);}else g.moveTo(q.x,q.y);});g.stroke();
          state.points.forEach(function(p){var q=graphPoint(r,p),h=graphPoint(r,handle(p));g.beginPath();g.moveTo(q.x,q.y);g.lineTo(h.x,h.y);g.strokeStyle=t.muted;g.lineWidth=1;g.stroke();g.beginPath();g.arc(h.x,h.y,4,0,Math.PI*2);g.fillStyle=t.accentDark;g.fill();g.strokeStyle=t.accent;g.stroke();g.beginPath();g.arc(q.x,q.y,5,0,Math.PI*2);g.fillStyle=t.accent;g.fill();});
        }else if(kind==='lfo'){
          ['sine','square','saw','free'].forEach(function(shape,i){var w=r.w/4;g.fillStyle=state.shape===shape?t.accentDark:t.surface;g.fillRect(r.x+i*w+1,r.y+1,w-2,22);label(g,shape.toUpperCase(),r.x+(i+.5)*w,r.y+12,state.shape===shape?t.accentText:t.muted);});
          var a=editorArea(r);g.beginPath();for(i=0;i<state.samples.length;i++){var f=i/(state.samples.length-1),v=state.shape==='free'?state.samples[i]:state.shape==='sine'?.5-.4*Math.sin(f*Math.PI*2):state.shape==='square'?(f<.5?.1:.9):.9-.8*f;if(i)g.lineTo(a.x+f*a.w,a.y+v*a.h);else g.moveTo(a.x,a.y+v*a.h);}g.strokeStyle=t.accent;g.lineWidth=2;g.stroke();
        }else if(kind==='angleWedge'){
          var cx=r.x+r.w/2,cy=r.y+r.h/2,rad=Math.max(0,Math.min(r.w,r.h)/2-12),low=state.low*Math.PI/180,high=state.high*Math.PI/180;
          g.beginPath();g.moveTo(cx,cy);g.arc(cx,cy,rad,low,high);g.closePath();g.fillStyle=t.accentDark;g.fill();g.strokeStyle=t.accent;g.stroke();[low,high].forEach(function(a){g.beginPath();g.arc(cx+Math.cos(a)*rad,cy+Math.sin(a)*rad,5,0,Math.PI*2);g.fillStyle=t.accent;g.fill();});label(g,Math.round(state.low)+'° – '+Math.round(state.high)+'°',cx,r.y+r.h-8,t.text);
        }else if(kind==='rotaryBipolar'){
          var cx2=r.x+r.w/2,cy2=r.y+r.h/2,rr=Math.max(1,Math.min(r.w,r.h)/2-8),angle=(-90+state.value*150)*Math.PI/180;
          g.beginPath();g.arc(cx2,cy2,rr,0,Math.PI*2);g.fillStyle=t.surface;g.fill();g.strokeStyle=t.border;g.stroke();g.beginPath();g.moveTo(cx2,cy2);g.lineTo(cx2+Math.cos(angle)*rr*.75,cy2+Math.sin(angle)*rr*.75);g.strokeStyle=t.accent;g.lineWidth=3;g.stroke();label(g,Math.round(state.value*100),cx2,cy2+rr*.5,t.accentText);
        }
      },
      down:function(r,p){var q=xy(r,p);drag=null;
        if(kind==='pianoRoll'||kind==='modMatrix'||kind==='clipLauncher'){var col=clamp(Math.floor(q.x*state.columns),0,state.columns-1),row=clamp(Math.floor(q.y*state.rows),0,state.rows-1),idx=row*state.columns+col;if(kind==='clipLauncher')state.selected=idx;else state.cells[idx]=!state.cells[idx];}
        else if(kind==='automation'){var best=12;state.points.forEach(function(pt,i){var point=graphPoint(r,pt),handle=graphPoint(r,{x:pt.x+(pt.hx||0),y:pt.y+(pt.hy||0)}),d=Math.hypot(point.x-p.x,point.y-p.y),dh=Math.hypot(handle.x-p.x,handle.y-p.y);if(d<best){best=d;drag={index:i,type:'point'};}if(dh<best){best=dh;drag={index:i,type:'handle'};}});}
        else if(kind==='lfo'){if(p.y<r.y+26)state.shape=['sine','square','saw','free'][clamp(Math.floor(q.x*4),0,3)];else if(state.shape==='free'){drag='draw';ctl.move(r,p);}}
        else if(kind==='angleWedge'){var angle=(Math.atan2(p.y-(r.y+r.h/2),p.x-(r.x+r.w/2))*180/Math.PI+360)%360;drag=Math.abs(angle-state.low)<=Math.abs(angle-state.high)?'low':'high';ctl.move(r,p);}
        else if(kind==='rotaryBipolar'){drag={y:p.y,value:state.value};}return true;},
      move:function(r,p){var q=xy(r,p);if(kind==='automation'&&drag){var index=drag.index,point=state.points[index];if(drag.type==='handle'){point.hx=q.x-point.x;point.hy=q.y-point.y;}else {var lo=index?state.points[index-1].x+.005:0,hi=index<state.points.length-1?state.points[index+1].x-.005:1;point.x=clamp(q.x,lo,hi);point.y=q.y;}}
        else if(kind==='lfo'&&drag==='draw'){var a=editorArea(r),v=xy(a,p);state.samples[Math.round(v.x*(state.samples.length-1))]=v.y;}
        else if(kind==='angleWedge'&&drag){var a2=(Math.atan2(p.y-(r.y+r.h/2),p.x-(r.x+r.w/2))*180/Math.PI+360)%360;if(drag==='low')state.low=Math.min(a2,state.high);else state.high=Math.max(a2,state.low);}
        else if(kind==='rotaryBipolar'&&drag)state.value=clamp(drag.value+(drag.y-p.y)/80,-1,1);
      },up:function(){drag=null;}
    };return ctl;
  }
  return {create:create,kinds:Object.keys(defaults)};
}());
