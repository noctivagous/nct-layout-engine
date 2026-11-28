/* Reusable definitions; instances remain ordinary editable builder items. */
var NCTTemplateDefinitions = {
  layoutFieldset: {label:'Fieldset',category:'component',version:1,root:'stackbox',layout:{gap:8},children:[]},
  layoutToolbar: {label:'Toolbar',category:'component',version:1,root:'hstackbox',layout:{gap:6},children:[]},
  layoutColumns: {label:'Two-column layout',category:'layout',version:1,root:'columnsbox',layout:{columns:2,mode:'slots',fit:true,fixed:true},children:[]},
  componentCard: {label:'Content card',category:'component',version:1,root:'stackbox',children:[{kind:'headline',text:'Card title',height:56},{kind:'bodytext',text:'Description',height:100}]},
  featureInspector: {label:'Inspector pack',category:'feature',version:1,root:'stackbox',children:[{kind:'headline',text:'Inspector',height:56},{kind:'bodytext',text:'Select an object to inspect',height:100}],feature:{name:'Inspector',status:'placeholder'}}
};
