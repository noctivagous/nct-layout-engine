/* Per-kind defaults for newly placed palette components. */
var NCTStockComponentConfig = (function () {
  var KEY='nctg-stock-component-config-v1', overrides={};
  try { overrides=JSON.parse(localStorage.getItem(KEY) || '{}') || {}; } catch (e) { overrides={}; }
  function dimensions(def) {
    var o=overrides[def.kind] || {};
    return {dw:Number.isFinite(o.dw) && o.dw>=60 ? o.dw : def.dw, dh:Number.isFinite(o.dh) && o.dh>=40 ? o.dh : def.dh};
  }
  function settings(def){return Object.assign({orientation:def.kind==='fader'?'vertical':'horizontal',labelPosition:'none'},overrides[def.kind] || {});}
  function set(def,key,value){overrides[def.kind]=Object.assign({},overrides[def.kind] || {});overrides[def.kind][key]=value;persist();}
  function persist(){try{localStorage.setItem(KEY,JSON.stringify(overrides));}catch(e){ /* session-only if storage is unavailable */ }}
  var menu=document.createElement('div');menu.className='stock-menu';menu.hidden=true;
  var configure=document.createElement('button');configure.type='button';configure.textContent='Configure Stock Component';menu.appendChild(configure);document.body.appendChild(menu);
  var dialog=document.createElement('dialog');dialog.className='stock-dialog';
  dialog.innerHTML='<form method="dialog"><h2></h2><p>Defaults for new instances of this component.</p><label>Default width <input name="width" type="number" min="60" required></label><label>Default height <input name="height" type="number" min="40" required></label><button type="button" data-reset>Reset defaults</button><button value="cancel" formnovalidate>Cancel</button><button value="save">Save</button></form>';
  document.body.appendChild(dialog);
  var selected=null, form=dialog.querySelector('form'), width=form.elements.width, height=form.elements.height;
  configure.addEventListener('click',function(){
    menu.hidden=true;if(!selected)return; var size=dimensions(selected);
    dialog.querySelector('h2').textContent='Configure ' + selected.label; width.value=size.dw;height.value=size.dh;dialog.showModal();
  });
  form.querySelector('[data-reset]').addEventListener('click',function(){width.value=selected.dw;height.value=selected.dh;});
  form.addEventListener('submit',function(e){
    if(e.submitter && e.submitter.value==='save') {
      var w=Number(width.value),h=Number(height.value);
      if(!Number.isFinite(w)||!Number.isFinite(h)||w<60||h<40){e.preventDefault();return;}
      overrides[selected.kind]=Object.assign({},overrides[selected.kind] || {},{dw:w,dh:h});persist();
    }
  });
  document.addEventListener('pointerdown',function(e){if(!menu.contains(e.target))menu.hidden=true;});
  document.addEventListener('keydown',function(e){if(e.key==='Escape')menu.hidden=true;});
  function open(def,x,y){selected=def;menu.hidden=false;menu.style.left='0px';menu.style.top='0px';var r=menu.getBoundingClientRect();menu.style.left=Math.max(0,Math.min(x,innerWidth-r.width-4))+'px';menu.style.top=Math.max(0,Math.min(y,innerHeight-r.height-4))+'px';}
  return {dimensions:dimensions,settings:settings,set:set,open:open};
}());
