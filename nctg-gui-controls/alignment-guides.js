/* Matching edges and centers in the canvas's coordinate space. */
var NCTAlignmentGuides = (function () {
  function find(item, candidates, threshold, resizeHandle) {
    var best = {x:null,y:null};
    candidates.forEach(function(other) {
      ['x','y'].forEach(function(axis) {
        if (resizeHandle && !(axis==='x' ? /[ew]/ : /[ns]/).test(resizeHandle)) return;
        var size=axis==='x'?'w':'h', cross=axis==='x'?'y':'x', crossSize=axis==='x'?'h':'w';
        var a=resizeHandle ? [item[axis] + ((axis==='x' ? /e/ : /s/).test(resizeHandle) ? item[size] : 0)] : [item[axis],item[axis]+item[size]/2,item[axis]+item[size]];
        var b=[other[axis],other[axis]+other[size]/2,other[axis]+other[size]];
        a.forEach(function(v) { b.forEach(function(target) {
          var delta=target-v;
          if (Math.abs(delta)>threshold || (best[axis] && Math.abs(delta)>=Math.abs(best[axis].delta))) return;
          best[axis]={axis:axis,position:target,delta:delta,
            from:Math.min(item[cross],other[cross]),to:Math.max(item[cross]+item[crossSize],other[cross]+other[crossSize])};
        }); });
      });
    });
    return [best.x,best.y].filter(Boolean);
  }
  return {find:find};
}());
