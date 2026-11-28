/* Reusable value-control combinations, rendered inside a single LayoutBox. */
var NCTCombinationControls=(function(){
  function rect(x,y,w,h){return {x:x,y:y,w:Math.max(0,w),h:Math.max(0,h)};}
  function contains(r,p){return p.x>=r.x&&p.x<=r.x+r.w&&p.y>=r.y&&p.y<=r.y+r.h;}
  function parts(kind,r,orientation){
    var gap=4;
    if(kind==='numeric-stepper'){
      var bw=Math.min(30,Math.max(12,(r.w-gap*2)/4));
      return {down:rect(r.x,r.y,bw,r.h),field:rect(r.x+bw+gap,r.y,r.w-2*bw-2*gap,r.h),up:rect(r.x+r.w-bw,r.y,bw,r.h)};
    }
    if(orientation==='vertical'){
      var line=Math.min(24,Math.max(10,(r.h-gap*2)/3));
      return {label:rect(r.x,r.y,r.w,line),slider:rect(r.x,r.y+line+gap,r.w,Math.max(0,r.h-2*line-2*gap)),field:rect(r.x,r.y+r.h-line,r.w,line)};
    }
    var labelWidth=Math.min(60,r.w*.25),fieldWidth=Math.min(64,r.w*.25);
    return {label:rect(r.x,r.y,labelWidth,r.h),slider:rect(r.x+labelWidth+gap,r.y,r.w-labelWidth-fieldWidth-gap*2,r.h),field:rect(r.x+r.w-fieldWidth,r.y,fieldWidth,r.h)};
  }
  function create(kind){
    var value=50,min=0,max=100,step=1,orientation='horizontal',label='Value',unit='',dragging=false;
    function set(v){if(Number.isFinite(v))value=Math.max(min,Math.min(max,v));}
    function fill(g,r,colors,border){if(r.w<=0||r.h<=0)return;var t=NCTStudioThemes.get();g.beginPath();g.roundRect(r.x,r.y,r.w,r.h,Math.min(4,r.w/2,r.h/2));if(t.dimensional&&colors[1]){var grad=g.createLinearGradient(0,r.y,0,r.y+r.h);grad.addColorStop(0,colors[0]);grad.addColorStop(1,colors[1]);g.fillStyle=grad;}else g.fillStyle=colors[0];g.fill();g.strokeStyle=border;g.lineWidth=1;g.stroke();}
    function text(g,t,r,color){g.fillStyle=color;g.font='10px "Inter",sans-serif';g.textAlign='center';g.textBaseline='middle';g.fillText(String(t),r.x+r.w/2,r.y+r.h/2,Math.max(0,r.w-4));}
    function moveSlider(r,p){var s=parts(kind,r,orientation).slider;if(s&&s.w>0)set(min+Math.max(0,Math.min(1,(p.x-s.x)/s.w))*(max-min));}
    return {kind:kind,get orientation(){return orientation;},set orientation(v){if(v==='horizontal'||v==='vertical')orientation=v;},get label(){return label;},set label(v){label=String(v||'Value');},get unit(){return unit;},set unit(v){unit=String(v||'');},get min(){return min;},get max(){return max;},get step(){return step;},get:getValue,set:set,
      setRange:function(a,b,st){if(Number.isFinite(a)&&Number.isFinite(b)&&a<b&&Number.isFinite(st)&&st>0){min=a;max=b;step=st;set(value);return true;}return false;},
      draw:function(g,r){var t=NCTStudioThemes.get(),p=parts(kind,r,orientation);fill(g,p.field,[t.well],t.border);text(g,(Math.round(value*100)/100)+(unit ? ' '+unit : ''),p.field,t.accentText);
        if(kind==='numeric-stepper'){[ ['down','−'],['up','+'] ].forEach(function(a){fill(g,p[a[0]],[t.dimensional?'#3a3d41':t.surface,t.dimensional?'#222529':null],t.border);text(g,a[1],p[a[0]],t.text);});}
        else {text(g,label,p.label,t.text);var track=rect(p.slider.x,p.slider.y+p.slider.h/2-3,p.slider.w,6);fill(g,track,[t.well],t.border);var f=(value-min)/(max-min);fill(g,rect(track.x,track.y,track.w*f,track.h),[t.accent,t.dimensional?t.accentDark:null],t.accentDark);var thumb=rect(track.x+track.w*f-6,track.y-6,12,18);fill(g,thumb,[t.dimensional?'#50565c':t.surface,t.dimensional?'#262a2e':null],t.border);}
      },
      fieldAt:function(r,p){var f=parts(kind,r,orientation).field;return contains(f,p)?f:null;},
      down:function(r,p){var ps=parts(kind,r,orientation);dragging=false;if(kind==='numeric-stepper'){if(contains(ps.down,p))set(value-step);else if(contains(ps.up,p))set(value+step);}else if(contains(ps.slider,p)){dragging=true;moveSlider(r,p);}return true;},
      move:function(r,p){if(dragging)moveSlider(r,p);}
    };
    function getValue(){return value;}
  }
  return {create:create,parts:parts};
}());
