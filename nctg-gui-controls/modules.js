/* Declarative, serializable module definitions and independent instances. */
var NCTModules = (function () {
  var definitions = {
    style: {label:'Accent style', category:'style', version:1, defaults:{fill:'#294b63',stroke:'#8acaff'}},
    dropArea: {label:'Drop area', category:'feature', version:1, defaults:{accepts:'*',enabled:true}},
    activate: {label:'On activate', category:'behavior', version:1, defaults:{target:null,action:'toggle_visibility'}},
    textBinding: {label:'Text binding', category:'binding', version:1, defaults:{source:null}},
    dataBinding: {label:'Data field binding', category:'binding', version:1, defaults:{field:'',direction:'two-way',property:'text'}}
  };
  function add(item, type) {
    var def=definitions[type]; if (!def) return null;
    var module={id:'module-'+Math.random().toString(36).slice(2,11),type:type,version:def.version,enabled:true,config:Object.assign({},def.defaults)};
    (item.modules || (item.modules=[])).push(module); return module;
  }
  function migrate(module) {
    var result=JSON.parse(JSON.stringify(module));
    if (result.version == null) result.version=1;
    return result;
  }
  function validate(module, items) {
    if (!module || !definitions[module.type]) return 'Unknown module';
    if (module.version != null && module.version !== definitions[module.type].version) return 'Unsupported module version: '+module.version;
    if (!module.config || typeof module.config !== 'object' || Array.isArray(module.config)) return 'Invalid module configuration';
    if (module.type==='textBinding' && (!module.config.source || !items.some(function(x){return x.id===module.config.source && x.ctl && x.ctl.kind==='text';}))) return 'Choose an existing text source';
    if (module.type==='activate' && (!module.config.target || !items.some(function(x){return x.id===module.config.target;}))) return 'Choose an existing target';
    return '';
  }
  function activate(item, items) {
    var diagnostics=[];
    (item.modules || []).forEach(function(m){
      if (!m.enabled || m.type!=='activate') return;
      var issue=validate(m,items); if (issue) { diagnostics.push(issue); return; }
      var target=items.find(function(x){return x.id===m.config.target;});
      if (m.config.action==='toggle_visibility') target.hidden=!target.hidden;
    });
    return diagnostics;
  }
  function connectText(items, target, module, sourceId) {
    var source=items.find(function(x){return x.id===sourceId;});
    if (!source || !source.ctl || source.ctl.kind!=='text' || !target.ctl || target.ctl.kind!=='text') return 'Both endpoints must be text controls';
    if ((target.modules||[]).some(function(m){return m!==module && m.enabled && ((m.type==='textBinding' && m.config.source) || (m.type==='dataBinding' && m.config.field));})) return 'Text already has an active binding';
    var schema={id:'text',kind:'property',type:'string',readable:true,writable:true};
    var error=NCTConnectors.validateConnection(schema,schema,'one-way'); if(error)return error;
    function reaches(id, visited) {
      if (id===target.id) return true;
      if (visited.indexOf(id)>=0) return false;
      visited.push(id);
      var node=items.find(function(x){return x.id===id;});
      return !!node && (node.modules||[]).some(function(m){return m!==module && m.enabled && m.type==='textBinding' && reaches(m.config.source,visited);});
    }
    if (reaches(sourceId,[])) return 'Binding would create a cycle';
    module.config.source=sourceId; target.ctl.text=source.ctl.text; return '';
  }
  function propagateText(items, sourceId) {
    var queue=[sourceId], visited=[];
    while(queue.length) {
      var id=queue.shift(); if(visited.indexOf(id)>=0)continue; visited.push(id);
      var source=items.find(function(x){return x.id===id;}); if(!source||!source.ctl)continue;
      items.forEach(function(target){ if(!target.ctl || target.ctl.kind!=='text')return;
        if((target.modules||[]).some(function(m){return m.enabled && m.type==='textBinding' && m.config.source===id;})) {target.ctl.text=source.ctl.text;queue.push(target.id);}
      });
    }
  }
  // Host adapters expose scalar properties through explicit descriptors.
  function properties(item) {
    var result={visible:{id:'visible',kind:'property',type:'boolean',readable:true,writable:true,
      get:function(){return !item.hidden;},set:function(v){item.hidden=!v;}}};
    if (item.ctl && item.ctl.kind==='text') result.text={id:'text',kind:'property',type:'string',readable:true,writable:true,
      get:function(){return item.ctl.text;},set:function(v){item.ctl.text=v;}};
    if (!item.parent && !item.layout) ['x','y'].forEach(function(key){result[key]={id:key,kind:'property',type:'number',readable:true,writable:true,
      get:function(){return item[key];},set:function(v){item[key]=v;}};});
    return result;
  }
  function dataBindingError(item, module, store) {
    var prop=properties(item)[module.config.property || 'text'], field=module.config.field;
    if(!prop) return 'Property is not available';
    if(!field) return 'Enter a field name';
    if(store.has(field) && typeof store.get(field)!==prop.type) return 'Field and property types do not match';
    var fieldSchema={id:field,kind:'property',type:prop.type,readable:true,writable:true};
    return NCTConnectors.validateConnection(fieldSchema,prop,module.config.direction||'two-way');
  }
  function syncData(items, store, key) {
    items.forEach(function(item){
      (item.modules||[]).forEach(function(m){
        if(!m.enabled || m.type!=='dataBinding' || m.config.field!==key || !store.has(key) || dataBindingError(item,m,store)) return;
        var prop=properties(item)[m.config.property||'text']; prop.set(store.get(key));
        if(prop.id==='text') propagateText(items,item.id);
      });
    });
  }
  function writeData(items, store, item, value, property) {
    property=property||'text';
    var binding=(item.modules||[]).find(function(m){return m.enabled && m.type==='dataBinding' && m.config.field && (m.config.property||'text')===property && m.config.direction==='two-way';});
    if (!binding || dataBindingError(item,binding,store)) return false;
    var prop=properties(item)[property]; if(typeof value!==prop.type || (prop.type==='number'&&!Number.isFinite(value))) return false;
    store.set(binding.config.field,value); syncData(items,store,binding.config.field); return true;
  }
  function accepts(item, source) {
    return (item.modules || []).some(function(m){return m.enabled && m.type==='dropArea' && m.config.enabled!==false && (m.config.accepts==='*' || m.config.accepts===source.kind);});
  }
  return {definitions:definitions,add:add,migrate:migrate,validate:validate,activate:activate,connectText:connectText,propagateText:propagateText,properties:properties,dataBindingError:dataBindingError,syncData:syncData,writeData:writeData,accepts:accepts};
})();
