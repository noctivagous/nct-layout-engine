/* Reusable definitions; instances remain ordinary editable builder items. */
var NCTTemplateDefinitions = {
  layoutColumns: {label:'Two-column layout',category:'layout',version:1,root:'columnsbox',layout:{columns:2,mode:'slots',fit:true,fixed:true},children:[]},
  componentCard: {label:'Content card',category:'component',version:1,root:'stackbox',children:[{kind:'headline',text:'Card title',height:56},{kind:'bodytext',text:'Description',height:100}]},
  featureInspector: {label:'Inspector pack',category:'feature',version:1,root:'stackbox',children:[{kind:'headline',text:'Inspector',height:56},{kind:'bodytext',text:'Select an object to inspect',height:100}],feature:{name:'Inspector',status:'placeholder'}}
};
