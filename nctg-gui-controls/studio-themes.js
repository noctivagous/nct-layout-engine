/* Component-rendering themes. Layout/editor overlays have their own colors. */
var NCTStudioThemes = (function () {
  var themes={
    shaded:{id:'shaded',label:'Shaded',dimensional:true,accent:'#4a8af4',accentText:'#a9c6ff',accentDark:'#1d355b',surface:'#292c30',well:'#0c0c0d',border:'#454b52',text:'#c8cacc',muted:'#8a8d90',canvas:'#121214',stage:'#1e1f22'},
    flat:{id:'flat',label:'Flat',dimensional:false,accent:'#6ba8ff',accentText:'#d5e6ff',accentDark:'#254673',surface:'#282d33',well:'#171b20',border:'#59616a',text:'#e0e4e8',muted:'#a5afb8',canvas:'#15191e',stage:'#242a31'}
  };
  var key='nctg-component-theme-v1', current='shaded';
  try { var saved=localStorage.getItem(key);if(themes[saved])current=saved; } catch(e) { /* session default */ }
  function get(){return themes[current];}
  function set(id){if(!themes[id])return false;current=id;try{localStorage.setItem(key,id);}catch(e){ /* session only */ }return true;}
  function withTheme(id,fn){var previous=current;if(themes[id])current=id;try{return fn();}finally{current=previous;}}
  return {themes:themes,get:get,set:set,withTheme:withTheme};
}());
