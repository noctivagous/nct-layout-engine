/* Shared, case-insensitive palette filtering. Category and search are ANDed. */
var NCTLibraryFilter=(function(){
  function matches(def,category,query){
    var group=def.group || 'CONTROL PALETTE';
    if(category && category!=='all' && group!==category)return false;
    var c=def.classification || {};
    var text=[def.label,def.kind,group,c.family,c.control,c.form,c.behavior,(c.purposes || []).join(' ')].join(' ').toLocaleLowerCase();
    return String(query || '').trim().toLocaleLowerCase().split(/\s+/).filter(Boolean).every(function(word){return text.indexOf(word)>=0;});
  }
  return {matches:matches};
}());
