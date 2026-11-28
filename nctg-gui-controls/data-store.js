/* In-memory typed scalar fields; persistence is owned by the document host. */
var NCTDataStore = (function () {
  function create(initial) {
    var values=Object.assign(Object.create(null),initial || {}), listeners=[];
    return {
      has:function(key){return Object.prototype.hasOwnProperty.call(values,key);},
      get:function(key){return values[key];},
      set:function(key,value){
        if(typeof key!=='string'||!key.trim()||key==='__proto__'|| !(['string','number','boolean'].includes(typeof value)) || (typeof value==='number' && !Number.isFinite(value))) throw new Error('Valid field name and scalar value required');
        if (Object.prototype.hasOwnProperty.call(values,key) && typeof values[key]!==typeof value) throw new Error('Field type cannot change');
        if(values[key]===value && Object.prototype.hasOwnProperty.call(values,key)) return;
        values[key]=value; listeners.slice().forEach(function(fn){fn(key,value);});
      },
      subscribe:function(fn){listeners.push(fn);return function(){listeners=listeners.filter(function(f){return f!==fn;});};},
      snapshot:function(){return Object.assign({},values);}
    };
  }
  return {create:create};
})();
