using Nct.Layout;
using Nct.Layout.Browser;
using Nct.Layout.Tree;
static void Check(bool condition,string name){if(!condition)throw new Exception(name);}
var epochDoc=new BrowserDocument();var epochStart=epochDoc.LayoutEpoch;var epochDetached=epochDoc.CreateElement("div");var epochChild=epochDoc.CreateElement("span");epochDoc.Insert(epochDetached,epochChild);epochDoc.SetAttribute(epochChild,"class","x");Check(epochDoc.LayoutEpoch==epochStart&&epochDoc.Version>epochStart,"detached mutations retain layout epoch but advance document version");epochDoc.Insert(epochDoc.DocumentNode,epochDetached);var epochConnected=epochDoc.LayoutEpoch;Check(epochConnected>epochStart,"insertion into document advances layout epoch");epochDoc.SetAttribute(epochChild,"class","y");Check(epochDoc.LayoutEpoch==epochConnected+1,"connected attribute advances layout epoch");var epochShadow=epochDoc.AttachShadowRoot(epochDetached);var epochShadowBefore=epochDoc.LayoutEpoch;var epochShadowChild=epochDoc.CreateElement("span");epochDoc.Insert(epochShadow,epochShadowChild);Check(epochDoc.LayoutEpoch==epochShadowBefore+1,"connected shadow tree mutation advances layout epoch");epochDoc.Remove(epochDoc.DocumentNode,epochDetached);var epochRemoved=epochDoc.LayoutEpoch;epochDoc.SetAttribute(epochShadowChild,"class","z");Check(epochDoc.LayoutEpoch==epochRemoved,"disconnected shadow tree mutation retains layout epoch");
var importSlot=new BrowserDocumentSlot();var imported=importSlot.Load(new TestHtmlParser(),new byte[]{1,2},"windows-1252");Check(importSlot.Current==imported.Document&&imported.Document.GetElementById("x") is not null&&imported.Document.Mutations.Count==0&&imported.Document.JournalBaseVersion==imported.Document.Version&&imported.Diagnostics.Count==1,"initial HTML import transaction");var initialVersion=imported.Document.Version;imported.Document.SetAttribute(imported.Document.GetElementById("x")!,"class","new");Check(imported.Document.Mutations.Count==1&&imported.Document.Version==initialVersion+1,"post import journal");bool importFailed=false;try{importSlot.Load(new TestHtmlParser(true),new byte[]{3});}catch(InvalidOperationException){importFailed=true;}Check(importFailed&&importSlot.Current==imported.Document,"failed import preserves published document");var tplImported=BrowserSelector.Parse("template").QueryAll(imported.Document,imported.Document.DocumentNode).Single();var tplContent=imported.Document.TemplateContentOf(tplImported);Check(tplContent is not null&&tplContent.Children.Count==1&&tplContent.Children[0].Text=="inert"&&tplImported.Children.Count==0,"template content imports into the contents fragment, not the child list");
var selectorDoc=new BrowserDocument();var selParent=selectorDoc.CreateElement("section");var selChild=selectorDoc.CreateElement("span");selectorDoc.Insert(selectorDoc.DocumentNode,selParent);selectorDoc.Insert(selParent,selChild);selectorDoc.SetAttribute(selChild,"ID","target");var clsSelector=BrowserSelector.Parse(".x");var beforeTree=selectorDoc.StructuralVersion;Check(clsSelector.QueryAll(selectorDoc,selectorDoc.DocumentNode).Count==0,"selector before class mutation");selectorDoc.SetAttribute(selChild,"CLASS","x y");Check(selectorDoc.StructuralVersion==beforeTree&&clsSelector.QueryAll(selectorDoc,selectorDoc.DocumentNode).Single()==selChild,"selector reacts to class mutation");var complex=BrowserSelector.Parse("section > span.x[id=target]",17);Check(complex.Specificity==new SelectorSpecificity(0,2,2)&&complex.StylesheetOrder==17&&complex.QueryAll(selectorDoc,selectorDoc.DocumentNode).Single()==selChild,"selector combinator specificity and order");Check(BrowserSelector.Parse("#target").QueryAll(selectorDoc,selectorDoc.DocumentNode).SequenceEqual(BrowserSelector.Parse("[ID=target]").QueryAll(selectorDoc,selectorDoc.DocumentNode)),"ID and attribute selector agreement");selectorDoc.Remove(selectorDoc.DocumentNode,selParent);Check(clsSelector.QueryAll(selectorDoc,selectorDoc.DocumentNode).Count==0&&clsSelector.QueryAll(selectorDoc,selParent).Single()==selChild,"selector detached scoping");Check(BrowserSelector.Parse("section:has(> span)").Matches(selectorDoc,selectorDoc.DocumentNode,selParent)&&!BrowserSelector.Parse("section:has(> div)").Matches(selectorDoc,selectorDoc.DocumentNode,selParent),":has child anchor matches against the candidate's children");bool unsupportedSelector=false;try{BrowserSelector.Parse("div[class~x]");}catch(FormatException){unsupportedSelector=true;}Check(unsupportedSelector,"unsupported selector rejected");
Check(BrowserSelector.Parse("[class~=x]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[class~=y]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[class~=z]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[class~=\"x y\"]").Matches(selectorDoc,selParent,selChild),"attribute ~= list membership");
Check(BrowserSelector.Parse("[id|=target]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[id|=tar]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[id^=tar]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[id$=get]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[id*=arg]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[id^=\"\"]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[id*=\"\"]").Matches(selectorDoc,selParent,selChild),"attribute |= ^= $= *= operators");
Check(BrowserSelector.Parse("[id=TARGET i]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[id^=TAR i]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[id=TARGET]").Matches(selectorDoc,selParent,selChild)&&!BrowserSelector.Parse("[id=TARGET s]").Matches(selectorDoc,selParent,selChild),"attribute case-insensitivity flag");
selectorDoc.SetAttribute(selChild,"data-q","a\"b");Check(BrowserSelector.Parse("[data-q=\"a\\\"b\"]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[id=\"tar\\67 et\"]").Matches(selectorDoc,selParent,selChild),"attribute value escapes");
selectorDoc.SetAttribute(selChild,"CLASS","z");Check(!BrowserSelector.Parse("[class~=x]").Matches(selectorDoc,selParent,selChild)&&BrowserSelector.Parse("[class~=z]").Matches(selectorDoc,selParent,selChild),"attribute operators react to mutation");
bool badFlag=false;try{BrowserSelector.Parse("div[class~=x q]");}catch(FormatException){badFlag=true;}Check(badFlag,"invalid attribute flag rejected");
Check(CssLength.Parse("1.5em").Resolve(new(10,16,null,800,600))==15&&CssLength.Parse("50%").Resolve(new(10,16,200,800,600))==100&&CssLength.Parse("25vw").Resolve(new(10,16,null,800,600))==200&&CssLength.Parse("50%").Resolve(new(10,16,null,800,600)) is null,"css length resolution");Check(CssShorthand.ParseEdges("1px 2px")==new CssEdges<CssLength>(new(1,CssLengthUnit.Px),new(2,CssLengthUnit.Px),new(1,CssLengthUnit.Px),new(2,CssLengthUnit.Px))&&CssColor.Parse("#0f0")==new CssColor(0,1,0)&&CssColor.Parse("rgba(255,0,0,0.5)")==new CssColor(1,0,0,0.5),"css edges and color");var styleDoc=new BrowserDocument();var styleOuter=styleDoc.CreateElement("div");var styleInner=styleDoc.CreateElement("span");styleDoc.Insert(styleDoc.DocumentNode,styleOuter);styleDoc.Insert(styleOuter,styleInner);styleDoc.SetAttribute(styleOuter,"id","hero");styleDoc.SetAttribute(styleInner,"style","font-weight: bold");var styleSheet=new CssStylesheet().Add("div","color: red; font-size: 10px").Add("#hero","color: blue").Add("span","color: green !important");var computed=Cascade.Compute(styleDoc,styleSheet);Check(computed[styleOuter.Id].Get("color")=="blue"&&computed[styleOuter.Id].Get("font-size")=="10px","cascade specificity wins");Check(computed[styleInner.Id].Get("color")=="green"&&computed[styleInner.Id].Get("font-size")=="10px"&&computed[styleInner.Id].Get("font-weight")=="bold","cascade important inline and inheritance");var uaComputed=Cascade.Compute(styleDoc,CssStylesheet.CreateUserAgent());Check(uaComputed[styleOuter.Id].Get("display")=="block"&&uaComputed[styleInner.Id].Get("display") is null,"user agent display defaults");var nsEl=styleDoc.CreateElement("noscript");styleDoc.Insert(styleDoc.DocumentNode,nsEl);var uaComputed2=Cascade.Compute(styleDoc,CssStylesheet.CreateUserAgent());Check(uaComputed2[nsEl.Id].Get("display")=="none","user agent hides noscript (scripting always on)");
var ffSheet=CssStylesheetParser.Parse("@font-face { font-family: 'Ico'; src: url('ico.woff2') format('woff2'), url(ico.ttf) format('truetype'); font-weight: 100 900; font-style: italic; } @font-face { font-family: Plain; src: local('Plain'); } p { color: red; }");
Check(ffSheet.FontFaces.Count==1&&ffSheet.FontFaces[0].Family=="Ico"&&ffSheet.FontFaces[0].Sources.Count==2&&ffSheet.FontFaces[0].Sources[0]==("ico.woff2","woff2")&&ffSheet.FontFaces[0].Sources[1]==("ico.ttf","truetype")&&ffSheet.FontFaces[0].WeightMin==100&&ffSheet.FontFaces[0].WeightMax==900&&ffSheet.FontFaces[0].Style=="italic","@font-face descriptors parsed");
Check(ffSheet.Diagnostics.Any(d=>d.Contains("@font-face 'Plain' dropped")),"@font-face without url source dropped with diagnostic");
Check(ffSheet.Rules.Count==1,"@font-face does not disturb style rules");
var boxDoc=new BrowserDocument();var boxRoot=boxDoc.CreateElement("div");var boxSpan=boxDoc.CreateElement("span");var boxInner=boxDoc.CreateElement("div");var boxHidden=boxDoc.CreateElement("span");boxDoc.Insert(boxDoc.DocumentNode,boxRoot);boxDoc.Insert(boxRoot,boxDoc.CreateText("hello "));boxDoc.Insert(boxRoot,boxSpan);boxDoc.Insert(boxSpan,boxDoc.CreateText("world"));boxDoc.Insert(boxRoot,boxInner);boxDoc.Insert(boxInner,boxDoc.CreateText("block"));boxDoc.Insert(boxRoot,boxDoc.CreateText("   "));boxDoc.Insert(boxRoot,boxHidden);boxDoc.SetAttribute(boxHidden,"style","display: none");var boxes=BoxGeneration.Generate(boxDoc,Cascade.Compute(boxDoc,CssStylesheet.CreateUserAgent()));Check(boxes.RootId is not null&&boxes.Document.TryGet(boxes.RootId,out var rootBox)&&rootBox is not null&&rootBox.Value.Kind==BoxKind.Block&&rootBox.Children.Count==2&&rootBox.Children[0].Value.Anonymous&&rootBox.Children[0].Children.Count==2&&rootBox.Children[1].Value.SourceNodeId==boxInner.Id,"box generation anonymous wrap");Check(boxes.All.Count==7&&boxes.All.All(b=>b.Value.SourceNodeId!=boxHidden.Id),"box generation prunes display none and whitespace");var flexDoc=new BrowserDocument();var flexRoot=flexDoc.CreateElement("div");flexDoc.Insert(flexDoc.DocumentNode,flexRoot);flexDoc.SetAttribute(flexRoot,"style","display: flex");flexDoc.Insert(flexRoot,flexDoc.CreateElement("span"));var flexBoxes=BoxGeneration.Generate(flexDoc,Cascade.Compute(flexDoc,new CssStylesheet()));Check(flexBoxes.RootId is not null&&flexBoxes.Document.TryGet(flexBoxes.RootId,out var flexBox)&&flexBox is not null&&flexBox.Value.Kind==BoxKind.Flex&&flexBox.Children.Count==1&&!flexBox.Children[0].Value.Anonymous,"box generation flex items not wrapped");
var layDoc=new BrowserDocument();var layRoot=layDoc.CreateElement("div");var layInner=layDoc.CreateElement("div");layDoc.Insert(layDoc.DocumentNode,layRoot);layDoc.SetAttribute(layRoot,"style","width: 200px; padding: 10px");layDoc.Insert(layRoot,layInner);layDoc.SetAttribute(layInner,"style","height: 30px; margin: 5px");var layText=layDoc.CreateText("aa bb");layDoc.Insert(layRoot,layText);var layStyles=Cascade.Compute(layDoc,CssStylesheet.CreateUserAgent());var layout=DocumentLayout.Layout(BoxGeneration.Generate(layDoc,layStyles),layStyles,800,new FixedMeasurer());var rootFrag=layout.Fragments[0];var innerFrag=layout.Fragments.First(f=>f.SourceNodeId==layInner.Id);var aaFrag=layout.Fragments.First(f=>f.Text=="aa");Check(Math.Abs(rootFrag.BorderBox.Width-220)<0.01&&Math.Abs(rootFrag.BorderBox.Height-79.2)<0.01&&innerFrag.BorderBox==new Rect(15,15,190,30),"document layout block stack");Check(Math.Abs(aaFrag.BorderBox.X-10)<0.01&&Math.Abs(aaFrag.BorderBox.Y-50)<0.01&&layout.HitTest(16,16)?.SourceNodeId==layInner.Id&&layout.HitTest(11,51)?.Text=="aa"&&Math.Abs(layout.ContentHeight-79.2)<0.01,"document layout inline and hit test");Check(aaFrag.SourceNodeId==layText.Id&&layout.HitTest(11,51)?.SourceNodeId==layText.Id,"text fragments carry their text node's id");
var flxDoc=new BrowserDocument();var flxRoot=flxDoc.CreateElement("div");var flxA=flxDoc.CreateElement("div");var flxB=flxDoc.CreateElement("div");flxDoc.Insert(flxDoc.DocumentNode,flxRoot);flxDoc.SetAttribute(flxRoot,"style","display: flex; width: 300px");flxDoc.Insert(flxRoot,flxA);flxDoc.SetAttribute(flxA,"style","flex: 0 0 100px; height: 20px");flxDoc.Insert(flxRoot,flxB);flxDoc.SetAttribute(flxB,"style","flex: 1; height: 30px");var flxStyles=Cascade.Compute(flxDoc,new CssStylesheet());var flxLayout=DocumentLayout.Layout(BoxGeneration.Generate(flxDoc,flxStyles),flxStyles,800,new FixedMeasurer());Check(flxLayout.Fragments.First(f=>f.SourceNodeId==flxA.Id).BorderBox==new Rect(0,0,100,20)&&flxLayout.Fragments.First(f=>f.SourceNodeId==flxB.Id).BorderBox==new Rect(100,0,200,30)&&Math.Abs(flxLayout.Fragments[0].BorderBox.Height-30)<0.01,"flex row grow and basis");var grdDoc=new BrowserDocument();var grdRoot=grdDoc.CreateElement("div");var grd1=grdDoc.CreateElement("div");var grd2=grdDoc.CreateElement("div");var grd3=grdDoc.CreateElement("div");grdDoc.Insert(grdDoc.DocumentNode,grdRoot);grdDoc.SetAttribute(grdRoot,"style","display: grid; width: 300px; grid-template-columns: 100px 1fr; gap: 10px");grdDoc.Insert(grdRoot,grd1);grdDoc.SetAttribute(grd1,"style","height: 10px");grdDoc.Insert(grdRoot,grd2);grdDoc.SetAttribute(grd2,"style","height: 20px");grdDoc.Insert(grdRoot,grd3);grdDoc.SetAttribute(grd3,"style","height: 15px");var grdStyles=Cascade.Compute(grdDoc,new CssStylesheet());var grdLayout=DocumentLayout.Layout(BoxGeneration.Generate(grdDoc,grdStyles),grdStyles,800,new FixedMeasurer());Check(grdLayout.Fragments.First(f=>f.SourceNodeId==grd1.Id).BorderBox==new Rect(0,0,100,10)&&grdLayout.Fragments.First(f=>f.SourceNodeId==grd2.Id).BorderBox==new Rect(110,0,190,20)&&grdLayout.Fragments.First(f=>f.SourceNodeId==grd3.Id).BorderBox==new Rect(0,30,100,15)&&Math.Abs(grdLayout.Fragments[0].BorderBox.Height-45)<0.01,"grid tracks and auto placement");
var fltDoc=new BrowserDocument();var fltRoot=fltDoc.CreateElement("div");var fltBox=fltDoc.CreateElement("div");fltDoc.Insert(fltDoc.DocumentNode,fltRoot);fltDoc.SetAttribute(fltRoot,"style","width: 200px");fltDoc.Insert(fltRoot,fltBox);fltDoc.SetAttribute(fltBox,"style","float: left; width: 50px; height: 40px");var fltText=fltDoc.CreateText(string.Join(" ",Enumerable.Repeat("aa",14)));fltDoc.Insert(fltRoot,fltText);var fltStyles=Cascade.Compute(fltDoc,CssStylesheet.CreateUserAgent());var fltLayout=DocumentLayout.Layout(BoxGeneration.Generate(fltDoc,fltStyles),fltStyles,800,new FixedMeasurer());Check(fltLayout.Fragments.First(f=>f.SourceNodeId==fltBox.Id).BorderBox==new Rect(0,0,50,40)&&Math.Abs(fltLayout.Fragments.First(f=>f.Text=="aa").BorderBox.X-50)<0.01&&Math.Abs(fltLayout.Fragments[0].BorderBox.Height-57.6)<0.01,"float placement shortens line boxes");var clrDoc=new BrowserDocument();var clrRoot=clrDoc.CreateElement("div");var clrFloat=clrDoc.CreateElement("div");var clrDiv=clrDoc.CreateElement("div");clrDoc.Insert(clrDoc.DocumentNode,clrRoot);clrDoc.SetAttribute(clrRoot,"style","width: 200px");clrDoc.Insert(clrRoot,clrFloat);clrDoc.SetAttribute(clrFloat,"style","float: left; width: 50px; height: 40px");clrDoc.Insert(clrRoot,clrDiv);clrDoc.SetAttribute(clrDiv,"style","clear: both; height: 10px");var clrStyles=Cascade.Compute(clrDoc,CssStylesheet.CreateUserAgent());var clrLayout=DocumentLayout.Layout(BoxGeneration.Generate(clrDoc,clrStyles),clrStyles,800,new FixedMeasurer());Check(clrLayout.Fragments.First(f=>f.SourceNodeId==clrDiv.Id).BorderBox==new Rect(0,40,200,10)&&Math.Abs(clrLayout.Fragments[0].BorderBox.Height-50)<0.01,"clear pushes below floats");var absDoc=new BrowserDocument();var absRoot=absDoc.CreateElement("div");var absFlow=absDoc.CreateElement("div");var absBox=absDoc.CreateElement("div");absDoc.Insert(absDoc.DocumentNode,absRoot);absDoc.SetAttribute(absRoot,"style","position: relative; width: 200px; height: 100px");absDoc.Insert(absRoot,absFlow);absDoc.SetAttribute(absFlow,"style","height: 30px");absDoc.Insert(absRoot,absBox);absDoc.SetAttribute(absBox,"style","position: absolute; right: 10px; bottom: 10px; width: 50px; height: 20px");var absStyles=Cascade.Compute(absDoc,CssStylesheet.CreateUserAgent());var absLayout=DocumentLayout.Layout(BoxGeneration.Generate(absDoc,absStyles),absStyles,800,new FixedMeasurer());Check(absLayout.Fragments.First(f=>f.SourceNodeId==absBox.Id).BorderBox==new Rect(140,70,50,20)&&absLayout.Fragments.First(f=>f.SourceNodeId==absFlow.Id).BorderBox==new Rect(0,0,200,30),"absolute against positioned ancestor");var relDoc=new BrowserDocument();var relRoot=relDoc.CreateElement("div");var relBox=relDoc.CreateElement("div");var relSib=relDoc.CreateElement("div");relDoc.Insert(relDoc.DocumentNode,relRoot);relDoc.Insert(relRoot,relBox);relDoc.SetAttribute(relBox,"style","position: relative; left: 7px; top: 3px; width: 50px; height: 10px");relDoc.Insert(relRoot,relSib);relDoc.SetAttribute(relSib,"style","height: 5px");var relStyles=Cascade.Compute(relDoc,CssStylesheet.CreateUserAgent());var relLayout=DocumentLayout.Layout(BoxGeneration.Generate(relDoc,relStyles),relStyles,800,new FixedMeasurer());Check(relLayout.Fragments.First(f=>f.SourceNodeId==relBox.Id).BorderBox==new Rect(7,3,50,10)&&Math.Abs(relLayout.Fragments.First(f=>f.SourceNodeId==relSib.Id).BorderBox.Y-10)<0.01,"relative offset does not move siblings");
var tblDoc=new BrowserDocument();var tblRoot=tblDoc.CreateElement("table");var tblTr1=tblDoc.CreateElement("tr");var tblTd1=tblDoc.CreateElement("td");var tblTd2=tblDoc.CreateElement("td");var tblTr2=tblDoc.CreateElement("tr");var tblTd3=tblDoc.CreateElement("td");tblDoc.Insert(tblDoc.DocumentNode,tblRoot);tblDoc.SetAttribute(tblRoot,"style","width: 300px");tblDoc.Insert(tblRoot,tblTr1);tblDoc.Insert(tblTr1,tblTd1);tblDoc.Insert(tblTd1,tblDoc.CreateText("aaaa"));tblDoc.Insert(tblTr1,tblTd2);tblDoc.Insert(tblTd2,tblDoc.CreateText("bb"));tblDoc.Insert(tblRoot,tblTr2);tblDoc.Insert(tblTr2,tblTd3);tblDoc.SetAttribute(tblTd3,"colspan","2");tblDoc.Insert(tblTd3,tblDoc.CreateText("cc"));var tblStyles=Cascade.Compute(tblDoc,CssStylesheet.CreateUserAgent());var tblLayout=DocumentLayout.Layout(BoxGeneration.Generate(tblDoc,tblStyles),tblStyles,800,new FixedMeasurer());var tblR1=tblLayout.Fragments.First(f=>f.SourceNodeId==tblTd1.Id).BorderBox;var tblR2=tblLayout.Fragments.First(f=>f.SourceNodeId==tblTd2.Id).BorderBox;var tblR3=tblLayout.Fragments.First(f=>f.SourceNodeId==tblTd3.Id).BorderBox;
Check(Math.Abs(tblR1.X-2)<0.01&&Math.Abs(tblR1.Y-2)<0.01&&Math.Abs(tblR1.Width-192.23)<0.01&&Math.Abs(tblR2.X-196.23)<0.01&&Math.Abs(tblR2.Width-101.77)<0.01&&Math.Abs(tblR3.X-2)<0.01&&Math.Abs(tblR3.Y-25.2)<0.01&&Math.Abs(tblR3.Width-296)<0.01&&Math.Abs(tblLayout.Fragments[0].BorderBox.Height-48.4)<0.01,"table auto layout with colspan, UA border-spacing at the edges and 1px cell padding (td1="+tblR1+", td3="+tblR3+", h="+tblLayout.Fragments[0].BorderBox.Height+")");
var fixDoc=new BrowserDocument();var fixTable=fixDoc.CreateElement("table");var fixCaption=fixDoc.CreateElement("caption");var fixDiv=fixDoc.CreateElement("div");var fixBody=fixDoc.CreateElement("tbody");var fixTr=fixDoc.CreateElement("tr");var fixSpan=fixDoc.CreateElement("span");var fixTd=fixDoc.CreateElement("td");fixDoc.Insert(fixDoc.DocumentNode,fixTable);fixDoc.Insert(fixTable,fixDoc.CreateText("  \n  "));fixDoc.Insert(fixTable,fixCaption);fixDoc.Insert(fixCaption,fixDoc.CreateText("cap"));fixDoc.Insert(fixTable,fixDiv);fixDoc.Insert(fixDiv,fixDoc.CreateText("misplaced"));fixDoc.Insert(fixTable,fixBody);fixDoc.Insert(fixBody,fixTr);fixDoc.Insert(fixTr,fixSpan);fixDoc.Insert(fixSpan,fixDoc.CreateText("inrow"));fixDoc.Insert(fixTr,fixTd);fixDoc.Insert(fixTd,fixDoc.CreateText("cell"));var fixStyles=Cascade.Compute(fixDoc,CssStylesheet.CreateUserAgent());var fixBoxes=BoxGeneration.Generate(fixDoc,fixStyles);var fixTableBox=fixBoxes.All.First(b=>b.Value.SourceNodeId==fixTable.Id);Check(fixTableBox.Children.Count==3&&fixTableBox.Children[0].Value.Kind==BoxKind.TableCaption&&fixTableBox.Children[1].Value.Kind==BoxKind.TableRow&&fixTableBox.Children[1].Value.Anonymous,"table fixup: whitespace dropped, caption kept as caption, misplaced div wrapped in an anonymous row");Check(fixTableBox.Children[1].Children.Count==1&&fixTableBox.Children[1].Children[0].Value.Kind==BoxKind.TableCell&&fixTableBox.Children[1].Children[0].Children.Any(c=>c.Value.SourceNodeId==fixDiv.Id),"table fixup: the misplaced div sits inside the anonymous cell");var fixRowBox=fixBoxes.All.First(b=>b.Value.SourceNodeId==fixTr.Id);Check(fixRowBox.Children.Count==2&&fixRowBox.Children[0].Value.Kind==BoxKind.TableCell&&fixRowBox.Children[0].Value.Anonymous&&fixRowBox.Children[0].Children.Any(c=>c.Value.SourceNodeId==fixSpan.Id),"table fixup: a non-cell child of a row is wrapped in an anonymous cell");var fixLayout=DocumentLayout.Layout(fixBoxes,fixStyles,800,new FixedMeasurer());Check(!fixLayout.Diagnostics.Any(d=>d.Contains("non-row child")),"table fixup: layout reports no skipped table child");Check(fixLayout.Fragments.Any(f=>f.Text=="misplaced")&&fixLayout.Fragments.Any(f=>f.Text=="inrow")&&fixLayout.Fragments.Any(f=>f.Text=="cell")&&fixLayout.Fragments.Any(f=>f.Text=="cap"),"table fixup: misplaced, in-row, cell and caption text all render");Check(fixLayout.Fragments.First(f=>f.Text=="cap").BorderBox.Y<fixLayout.Fragments.First(f=>f.Text=="cell").BorderBox.Y,"table fixup: the caption renders above the rows");
var paintDoc=new BrowserDocument();var paintRoot=paintDoc.CreateElement("div");var paintTitle=paintDoc.CreateElement("div");paintDoc.Insert(paintDoc.DocumentNode,paintRoot);paintDoc.Insert(paintRoot,paintTitle);paintDoc.SetAttribute(paintTitle,"style","font-size: 30px; color: #1a3a8f");paintDoc.Insert(paintTitle,paintDoc.CreateText("Hi"));var paintStyles=Cascade.Compute(paintDoc,CssStylesheet.CreateUserAgent());var paintLayout=DocumentLayout.Layout(BoxGeneration.Generate(paintDoc,paintStyles),paintStyles,800,new FixedMeasurer());var hiFrag=paintLayout.Fragments.First(f=>f.Text=="Hi");Check(hiFrag.FontSize==30&&hiFrag.Color=="#1a3a8f","text fragments carry resolved font size and color");
var faceDoc=new BrowserDocument();var faceRoot=faceDoc.CreateElement("div");faceDoc.Insert(faceDoc.DocumentNode,faceRoot);faceDoc.SetAttribute(faceRoot,"style","font-family: Foo, sans-serif; font-weight: bold");faceDoc.Insert(faceRoot,faceDoc.CreateText("aa"));var faceStyles=Cascade.Compute(faceDoc,CssStylesheet.CreateUserAgent());var faceMeasurer=new FaceMeasurer();var faceLayout=DocumentLayout.Layout(BoxGeneration.Generate(faceDoc,faceStyles),faceStyles,800,faceMeasurer);var faceFrag=faceLayout.Fragments.First(f=>f.Text=="aa");Check(faceMeasurer.Seen.Count>0&&faceMeasurer.Seen.All(f=>f.Family=="Foo, sans-serif"&&f.Weight==700),"layout measures with the styled face");Check(faceFrag.FontFamily=="Foo, sans-serif"&&faceFrag.FontWeight==700&&!faceFrag.FontItalic,"text fragments carry the face");
Check(CssColor.Parse("light-dark(#eee,#222)")==new CssColor(238/255.0,238/255.0,238/255.0),"light-dark resolves to the light value");Check(CssColor.TryParse("red",out var probeRed)&&probeRed==new CssColor(1,0,0)&&!CssColor.TryParse("url(x.png)",out _),"css color try parse");
bool Approx(CssColor c,double r,double g,double b,double a=1,double tol=0.01)=>Math.Abs(c.R-r)<tol&&Math.Abs(c.G-g)<tol&&Math.Abs(c.B-b)<tol&&Math.Abs(c.A-a)<tol;Check(Approx(CssColor.Parse("hsl(120, 100%, 50%)"),0,1,0),"hsl legacy comma syntax parses to green");Check(Approx(CssColor.Parse("hsl(0 0% 100% / 0.5)"),1,1,1,0.5),"hsl modern space/slash syntax with alpha");Check(Approx(CssColor.Parse("hsla(240, 100%, 50%, 0.25)"),0,0,1,0.25),"hsla legacy alpha");Check(Approx(CssColor.Parse("hsl(0.5turn, 100%, 50%)"),0,1,1),"hsl turn hue unit");Check(Approx(CssColor.Parse("rgb(255 0 0 / 50%)"),1,0,0,0.5),"rgb modern space syntax");Check(Approx(CssColor.Parse("#f008"),1,0,0,0.533),"hex #rgba form");Check(Approx(CssColor.Parse("lab(100% 0 0)"),1,1,1),"lab white point");Check(Approx(CssColor.Parse("lab(0% 0 0)"),0,0,0),"lab black point");Check(Approx(CssColor.Parse("oklch(100% 0 0)"),1,1,1),"oklch white point");Check(Approx(CssColor.Parse("oklab(0% 0 0)"),0,0,0),"oklab black point");Check(Approx(CssColor.Parse("color-mix(in srgb, red, blue)"),0.5,0,0.5),"color-mix default 50/50");Check(Approx(CssColor.Parse("color-mix(in srgb, red 75%, blue)"),0.75,0,0.25),"color-mix weighted percentages");Check(Approx(CssColor.Parse("color-mix(in oklab, white, black)"),0.39,0.39,0.39,1,0.02),"color-mix in oklab mid grey");Check(!CssColor.TryParse("hsl(120, 50, 50)",out _),"hsl without percent saturation rejected");
var bgSheet=CssStylesheetParser.Parse("html { background: light-dark(#eee,#222) } div { background: #123456 url(x.png) } span { background-color: red } span { background: url(y.png) }");var bgDoc=new BrowserDocument();var bgHtml=bgDoc.CreateElement("html");var bgDiv=bgDoc.CreateElement("div");var bgSpan=bgDoc.CreateElement("span");bgDoc.Insert(bgDoc.DocumentNode,bgHtml);bgDoc.Insert(bgHtml,bgDiv);bgDoc.Insert(bgHtml,bgSpan);var bgStyles=Cascade.Compute(bgDoc,[bgSheet]);Check(bgStyles[bgHtml.Id].Get("background-color")=="light-dark(#eee,#222)"&&bgStyles[bgDiv.Id].Get("background-color")=="#123456"&&bgStyles[bgSpan.Id].Get("background-color")=="transparent","background shorthand sets and resets background-color");
Check(bgStyles[bgDiv.Id].Get("background-image")=="url(x.png)"&&bgStyles[bgSpan.Id].Get("background-image")=="url(y.png)","background shorthand carries its first layer's image");
var bgImgSheet=CssStylesheetParser.Parse("div { background: linear-gradient(to right, red, blue) } span { background-image: linear-gradient(90deg, #000 25%, #fff 75%); background: red }");var bgImgDoc=new BrowserDocument();var bgImgDiv=bgImgDoc.CreateElement("div");var bgImgSpan=bgImgDoc.CreateElement("span");bgImgDoc.Insert(bgImgDoc.DocumentNode,bgImgDiv);bgImgDoc.Insert(bgImgDoc.DocumentNode,bgImgSpan);var bgImgStyles=Cascade.Compute(bgImgDoc,[bgImgSheet]);Check(bgImgStyles[bgImgDiv.Id].Get("background-image")=="linear-gradient(to right, red, blue)"&&bgImgStyles[bgImgDiv.Id].Get("background-color")=="transparent","background shorthand carries a gradient image and resets the color");Check(bgImgStyles[bgImgSpan.Id].Get("background-image")=="none"&&bgImgStyles[bgImgSpan.Id].Get("background-color")=="red","a later background shorthand resets an earlier background-image longhand");
var fntSheet=CssStylesheetParser.Parse("body { font: 16px/1.6 system-ui, sans-serif } p { font: italic bold 20px serif }");var fntDoc=new BrowserDocument();var fntBody=fntDoc.CreateElement("body");var fntP=fntDoc.CreateElement("p");fntDoc.Insert(fntDoc.DocumentNode,fntBody);fntDoc.Insert(fntBody,fntP);var fntStyles=Cascade.Compute(fntDoc,[fntSheet]);Check(fntStyles[fntBody.Id].Get("font-size")=="16px"&&fntStyles[fntBody.Id].Get("line-height")=="1.6"&&(fntStyles[fntBody.Id].Get("font-family")??"").Contains("system-ui"),"font shorthand size line height family");Check(fntStyles[fntP.Id].Get("font-style")=="italic"&&fntStyles[fntP.Id].Get("font-weight")=="bold"&&fntStyles[fntP.Id].Get("font-size")=="20px","font shorthand style and weight");
var ctrDoc=new BrowserDocument();var ctrRoot=ctrDoc.CreateElement("div");var ctrBody=ctrDoc.CreateElement("div");ctrDoc.Insert(ctrDoc.DocumentNode,ctrRoot);ctrDoc.Insert(ctrRoot,ctrBody);ctrDoc.SetAttribute(ctrBody,"style","max-width: 416px; padding: 0 32px; margin: auto; height: 10px");var ctrStyles=Cascade.Compute(ctrDoc,CssStylesheet.CreateUserAgent());var ctrLayout=DocumentLayout.Layout(BoxGeneration.Generate(ctrDoc,ctrStyles),ctrStyles,940,new FixedMeasurer());Check(ctrLayout.Fragments.First(f=>f.SourceNodeId==ctrBody.Id).BorderBox==new Rect(230,0,480,10),"max-width and auto margins centre the box");
var vhDoc=new BrowserDocument();var vhRoot=vhDoc.CreateElement("div");var vhInner=vhDoc.CreateElement("div");vhDoc.Insert(vhDoc.DocumentNode,vhRoot);vhDoc.Insert(vhRoot,vhInner);vhDoc.SetAttribute(vhRoot,"style","padding-top: 25vh");vhDoc.SetAttribute(vhInner,"style","height: 10px");var vhStyles=Cascade.Compute(vhDoc,CssStylesheet.CreateUserAgent());var vhLayout=DocumentLayout.Layout(BoxGeneration.Generate(vhDoc,vhStyles),vhStyles,800,768,new FixedMeasurer());Check(Math.Abs(vhLayout.Fragments.First(f=>f.SourceNodeId==vhInner.Id).BorderBox.Y-192)<0.01&&Math.Abs(vhLayout.Fragments[0].BorderBox.Height-202)<0.01,"vh units resolve against the viewport height");
var lhDoc=new BrowserDocument();var lhRoot=lhDoc.CreateElement("div");lhDoc.Insert(lhDoc.DocumentNode,lhRoot);lhDoc.SetAttribute(lhRoot,"style","width: 400px; text-align: center; line-height: 1.6; font-size: 16px");lhDoc.Insert(lhRoot,lhDoc.CreateText("aa"));var lhStyles=Cascade.Compute(lhDoc,CssStylesheet.CreateUserAgent());var lhLayout=DocumentLayout.Layout(BoxGeneration.Generate(lhDoc,lhStyles),lhStyles,800,new FixedMeasurer());var lhWord=lhLayout.Fragments.First(f=>f.Text=="aa");Check(Math.Abs(lhWord.BorderBox.X-192)<0.01&&Math.Abs(lhLayout.Fragments[0].BorderBox.Height-25.6)<0.01,"line-height stretches the line box and text-align centres the line");
var sibSheet=CssStylesheetParser.Parse("p + p { color: red } p ~ p { font-weight: bold }");var sibDoc=new BrowserDocument();var sibDiv=sibDoc.CreateElement("div");var sibP1=sibDoc.CreateElement("p");var sibP2=sibDoc.CreateElement("p");sibDoc.Insert(sibDoc.DocumentNode,sibDiv);sibDoc.Insert(sibDiv,sibP1);sibDoc.Insert(sibDiv,sibDoc.CreateText(" "));sibDoc.Insert(sibDiv,sibP2);var sibStyles=Cascade.Compute(sibDoc,[sibSheet]);Check(sibStyles[sibP1.Id].Get("color") is null&&sibStyles[sibP2.Id].Get("color")=="red","adjacent sibling combinator skips text nodes");Check(sibStyles[sibP2.Id].Get("font-weight")=="bold"&&sibStyles[sibP1.Id].Get("font-weight") is null,"general sibling combinator");
var uaDoc=new BrowserDocument();var uaRoot=uaDoc.CreateElement("div");var uaP1=uaDoc.CreateElement("p");var uaP2=uaDoc.CreateElement("p");uaDoc.Insert(uaDoc.DocumentNode,uaRoot);uaDoc.Insert(uaRoot,uaP1);uaDoc.Insert(uaP1,uaDoc.CreateText("aa"));uaDoc.Insert(uaRoot,uaP2);uaDoc.Insert(uaP2,uaDoc.CreateText("bb"));var uaStyles=Cascade.Compute(uaDoc,CssStylesheet.CreateUserAgent());var uaLayout=DocumentLayout.Layout(BoxGeneration.Generate(uaDoc,uaStyles),uaStyles,800,new FixedMeasurer());var uaW1=uaLayout.Fragments.First(f=>f.Text=="aa");var uaW2=uaLayout.Fragments.First(f=>f.Text=="bb");Check(Math.Abs(uaW2.BorderBox.Y-uaW1.BorderBox.Y-35.2)<0.01,"UA paragraph margins collapse between siblings (gap="+(uaW2.BorderBox.Y-uaW1.BorderBox.Y)+")");
var svgDoc=new BrowserDocument();var svgRoot=svgDoc.CreateElement("div");var svgEl=svgDoc.CreateElement("svg");var svgPath=svgDoc.CreateElement("path");svgDoc.Insert(svgDoc.DocumentNode,svgRoot);svgDoc.Insert(svgRoot,svgEl);svgDoc.SetAttribute(svgEl,"width","44");svgDoc.SetAttribute(svgEl,"height","44");svgDoc.SetAttribute(svgEl,"style","display: block");svgDoc.Insert(svgEl,svgPath);var svgStyles=Cascade.Compute(svgDoc,CssStylesheet.CreateUserAgent());var svgLayout=DocumentLayout.Layout(BoxGeneration.Generate(svgDoc,svgStyles),svgStyles,800,new FixedMeasurer());Check(svgLayout.Fragments.First(f=>f.SourceNodeId==svgEl.Id).BorderBox==new Rect(0,0,44,44)&&!svgLayout.Fragments.Any(f=>f.SourceNodeId==svgPath.Id),"svg is a replaced box and its subtree makes no boxes");
var svgDoc2=new BrowserDocument();var svgRoot2=svgDoc2.CreateElement("div");var svgEl2=svgDoc2.CreateElement("svg");var svgG=svgDoc2.CreateElement("g");var svgPath2=svgDoc2.CreateElement("path");svgDoc2.Insert(svgDoc2.DocumentNode,svgRoot2);svgDoc2.Insert(svgRoot2,svgEl2);svgDoc2.SetAttribute(svgEl2,"width","44");svgDoc2.SetAttribute(svgEl2,"height","44");svgDoc2.SetAttribute(svgEl2,"style","display: block");svgDoc2.SetAttribute(svgG,"transform","translate(1,2)");svgDoc2.Insert(svgEl2,svgG);svgDoc2.Insert(svgG,svgPath2);var svgStyles2=Cascade.Compute(svgDoc2,CssStylesheet.CreateUserAgent());var svgLayout2=DocumentLayout.Layout(BoxGeneration.Generate(svgDoc2,svgStyles2,null,null,null,new StubSvgGeometry()),svgStyles2,800,new FixedMeasurer());Check(svgLayout2.Fragments.First(f=>f.SourceNodeId==svgPath2.Id).BorderBox==new Rect(11,12,20,20)&&svgLayout2.Fragments.First(f=>f.SourceNodeId==svgG.Id).BorderBox==new Rect(11,12,20,20),"with a geometry provider, svg descendants box by their geometry (g unions its children, transforms compose)");
var lnkDoc=new BrowserDocument();var lnkRoot=lnkDoc.CreateElement("div");var lnkA=lnkDoc.CreateElement("a");lnkDoc.Insert(lnkDoc.DocumentNode,lnkRoot);lnkDoc.Insert(lnkRoot,lnkA);lnkDoc.Insert(lnkA,lnkDoc.CreateText("aa bb"));var lnkStyles=Cascade.Compute(lnkDoc,CssStylesheet.CreateUserAgent());var lnkLayout=DocumentLayout.Layout(BoxGeneration.Generate(lnkDoc,lnkStyles),lnkStyles,800,new FixedMeasurer());var lnkFrag=lnkLayout.Fragments.First(f=>f.SourceNodeId==lnkA.Id);Check(lnkFrag.BorderBox==new Rect(0,0,40,19.2),"inline element fragment unions its words");
var lineDoc=new BrowserDocument();var lineBody=lineDoc.CreateElement("body");var lineP=lineDoc.CreateElement("p");lineDoc.Insert(lineDoc.DocumentNode,lineBody);lineDoc.Insert(lineBody,lineP);lineDoc.Insert(lineP,lineDoc.CreateText("one two three four"));var lineStyles=Cascade.Compute(lineDoc,CssStylesheet.CreateUserAgent());var lineLayout=DocumentLayout.Layout(BoxGeneration.Generate(lineDoc,lineStyles),lineStyles,120,new FixedMeasurer());var blockLines=lineLayout.Lines.Where(l=>l.BlockSourceNodeId==lineP.Id).ToList();Check(blockLines.Count==2,"line records: paragraph wraps into two recorded lines (n="+blockLines.Count+")");Check(blockLines[0].Text=="one two three"&&blockLines[1].Text=="four","line records carry each line's words");Check(Math.Abs(blockLines[0].AvailableWidth-104)<0.001,"line records the available width it was broken against (w="+blockLines[0].AvailableWidth+")");Check(blockLines[0].Fragments.Count==3&&blockLines[0].Fragments[0].Text=="one"&&blockLines[1].Bounds.Y>blockLines[0].Bounds.Y&&blockLines[1].Baseline>blockLines[0].Baseline,"line fragments in order; bounds and baselines advance");
var bidiDoc=new BrowserDocument();var bidiDiv=bidiDoc.CreateElement("div");bidiDoc.Insert(bidiDoc.DocumentNode,bidiDiv);bidiDoc.SetAttribute(bidiDiv,"style","width: 400px");bidiDoc.Insert(bidiDiv,bidiDoc.CreateText("aa مرحبا بالعالم bb"));var bidiStyles=Cascade.Compute(bidiDoc,CssStylesheet.CreateUserAgent());var bidiLayout=DocumentLayout.Layout(BoxGeneration.Generate(bidiDoc,bidiStyles),bidiStyles,800,768,new FixedMeasurer(),new FakeBidi());var bidiLine=bidiLayout.Lines.Single(l=>l.BlockSourceNodeId==bidiDiv.Id);Check(string.Join(",",bidiLine.Fragments.Select(f=>f.Text))=="aa,بالعالم,مرحبا,bb","bidi: an RTL run inside an LTR paragraph reverses within the run (visual order)");Check(bidiLine.Fragments[2].SourceOffset==3&&bidiLine.Fragments[1].SourceOffset==9,"bidi: line fragments keep their logical source offsets");Check(Math.Abs(bidiLine.Fragments[1].Rect.X-24)<0.01&&Math.Abs(bidiLine.Fragments[2].Rect.X-80)<0.01,"bidi: visual placement re-places the run's words left to right (an RTL word's box includes its leading space)");Check(Math.Abs(bidiLine.Fragments[2].GlyphOffsetX-8)<0.01&&bidiLine.Fragments[0].GlyphOffsetX==0,"bidi: an RTL word's glyphs start after its (visually leading) trailing space");
var rtlDoc=new BrowserDocument();var rtlDiv=rtlDoc.CreateElement("div");rtlDoc.Insert(rtlDoc.DocumentNode,rtlDiv);rtlDoc.SetAttribute(rtlDiv,"dir","rtl");rtlDoc.SetAttribute(rtlDiv,"style","width: 400px");rtlDoc.Insert(rtlDiv,rtlDoc.CreateText("مرحبا بالعالم hello"));var rtlStyles=Cascade.Compute(rtlDoc,CssStylesheet.CreateUserAgent());var rtlLayout=DocumentLayout.Layout(BoxGeneration.Generate(rtlDoc,rtlStyles),rtlStyles,800,768,new FixedMeasurer(),new FakeBidi());var rtlLine=rtlLayout.Lines.Single(l=>l.BlockSourceNodeId==rtlDiv.Id);Check(string.Join(",",rtlLine.Fragments.Select(f=>f.Text))=="hello,بالعالم,مرحبا","bidi: RTL paragraph (dir attribute) displays Latin leftmost, first Arabic word rightmost");Check(Math.Abs(rtlLine.Fragments[0].Rect.X-248)<0.01&&Math.Abs(rtlLine.Fragments[2].Rect.X-352)<0.01,"bidi: RTL visual placement spans the line in visual order, right-anchored (text-align initial is start; RTL word boxes include their leading space) (x0="+rtlLine.Fragments[0].Rect.X+", x2="+rtlLine.Fragments[2].Rect.X+")");
var wrapDoc=new BrowserDocument();var wrapDiv=wrapDoc.CreateElement("div");wrapDoc.Insert(wrapDoc.DocumentNode,wrapDiv);wrapDoc.SetAttribute(wrapDiv,"dir","rtl");wrapDoc.SetAttribute(wrapDiv,"style","width: 120px");wrapDoc.Insert(wrapDiv,wrapDoc.CreateText("مرحبا بالعالم مرحبا بالعالم"));var wrapStyles=Cascade.Compute(wrapDoc,CssStylesheet.CreateUserAgent());var wrapLayout=DocumentLayout.Layout(BoxGeneration.Generate(wrapDoc,wrapStyles),wrapStyles,800,768,new FixedMeasurer(),new FakeBidi());var wrapLines=wrapLayout.Lines.Where(l=>l.BlockSourceNodeId==wrapDiv.Id).ToList();Check(wrapLines.Count==2&&string.Join(",",wrapLines[0].Fragments.Select(f=>f.SourceOffset))=="6,0"&&string.Join(",",wrapLines[1].Fragments.Select(f=>f.SourceOffset))=="20,14","bidi: wrapped lines reorder independently, in logical line order");
var splitDoc=new BrowserDocument();var splitDiv=splitDoc.CreateElement("div");splitDoc.Insert(splitDoc.DocumentNode,splitDiv);splitDoc.Insert(splitDiv,splitDoc.CreateText("مرح"));splitDoc.Insert(splitDiv,splitDoc.CreateText("با"));splitDoc.Insert(splitDiv,splitDoc.CreateText(" hel"));splitDoc.Insert(splitDiv,splitDoc.CreateText("lo"));var splitStyles=Cascade.Compute(splitDoc,CssStylesheet.CreateUserAgent());var splitLayout=DocumentLayout.Layout(BoxGeneration.Generate(splitDoc,splitStyles),splitStyles,800,768,new FixedMeasurer(),new FakeBidi());var splitFrags=splitLayout.Lines.Single(l=>l.BlockSourceNodeId==splitDiv.Id).Fragments;Check(splitFrags.Count==2&&splitFrags.Any(f=>f.Text=="مرحبا")&&splitFrags.Any(f=>f.Text=="hello"),"text split across adjacent text nodes stays one segment (joining cannot break at the seam)");
var noBidiLayout=DocumentLayout.Layout(BoxGeneration.Generate(rtlDoc,rtlStyles),rtlStyles,800,new FixedMeasurer());Check(string.Join(",",noBidiLayout.Lines.Single(l=>l.BlockSourceNodeId==rtlDiv.Id).Fragments.Select(f=>f.Text))=="مرحبا,بالعالم,hello","without a bidi resolver, layout keeps logical order (unchanged behaviour)");
var hangDoc=new BrowserDocument();var hangRoot=hangDoc.CreateElement("div");hangDoc.Insert(hangDoc.DocumentNode,hangRoot);hangDoc.SetAttribute(hangRoot,"style","width: 68px");hangDoc.Insert(hangRoot,hangDoc.CreateText("aa bb cc dd"));var hangStyles=Cascade.Compute(hangDoc,CssStylesheet.CreateUserAgent());var hangLayout=DocumentLayout.Layout(BoxGeneration.Generate(hangDoc,hangStyles),hangStyles,800,new FixedMeasurer());var hangLines=hangLayout.Lines.Where(l=>l.BlockSourceNodeId==hangRoot.Id).ToList();Check(hangLines.Count==2&&hangLines[0].Text=="aa bb cc","trailing space hangs at a line end: 'cc' fits a 68px line only because its trailing space does not count (lines="+hangLines.Count+", first='"+(hangLines.Count>0?hangLines[0].Text:"")+"')");
var posDoc=new BrowserDocument();var posBody=posDoc.CreateElement("body");var posDiv=posDoc.CreateElement("div");posDoc.Insert(posDoc.DocumentNode,posBody);posDoc.Insert(posBody,posDiv);posDoc.SetAttribute(posDiv,"style","position: absolute; left: 10px; top: 20px; width: 68px");posDoc.Insert(posDiv,posDoc.CreateText("aa bb cc dd"));var posStyles=Cascade.Compute(posDoc,CssStylesheet.CreateUserAgent());var posLayout=DocumentLayout.Layout(BoxGeneration.Generate(posDoc,posStyles),posStyles,800,new FixedMeasurer());var posLines=posLayout.Lines.Where(l=>l.BlockSourceNodeId==posDiv.Id).ToList();Check(posLines.Count==2&&posLines[0].Text=="aa bb cc","line records cover positioned subtrees (n="+posLines.Count+", first='"+(posLines.Count>0?posLines[0].Text:"")+"')");Check(posLines.Count==2&&Math.Abs(posLines[0].Bounds.X-10)<0.001&&Math.Abs(posLines[0].Bounds.Y-20)<0.001,"positioned lines carry the placed position (x="+(posLines.Count>0?posLines[0].Bounds.X:double.NaN)+", y="+(posLines.Count>0?posLines[0].Bounds.Y:double.NaN)+")");
// Intrinsic sizing: "aa bb cc" measures max-content 64, min-content 16
// under FixedMeasurer. Keywords resolve from those contributions at
// any containing-block width; positioned width:auto shrink-wraps.
double IntrinsicWidth(int cbWidth,string childStyle,string text="aa bb cc"){var d=new BrowserDocument();var anc=d.CreateElement("div");var bx=d.CreateElement("div");d.Insert(d.DocumentNode,anc);d.SetAttribute(anc,"style","position: relative; width: "+cbWidth+"px; height: 100px");d.Insert(anc,bx);d.SetAttribute(bx,"style",childStyle);d.Insert(bx,d.CreateText(text));var s=Cascade.Compute(d,CssStylesheet.CreateUserAgent());var l=DocumentLayout.Layout(BoxGeneration.Generate(d,s),s,800,new FixedMeasurer());return l.Fragments.First(f=>f.SourceNodeId==bx.Id).BorderBox.Width;}
Check(Math.Abs(IntrinsicWidth(200,"position: absolute; left: 0; top: 0; width: max-content")-64)<0.01,"intrinsic: positioned width:max-content uses the content contribution (cb 200)");
Check(Math.Abs(IntrinsicWidth(400,"position: absolute; left: 0; top: 0; width: max-content")-64)<0.01,"intrinsic: max-content does not grow with the containing block (cb 400)");
Check(Math.Abs(IntrinsicWidth(200,"position: absolute; left: 0; top: 0; width: min-content")-16)<0.01,"intrinsic: width:min-content is the widest unbreakable unit");
Check(Math.Abs(IntrinsicWidth(200,"position: absolute; left: 0; top: 0; width: fit-content")-64)<0.01,"intrinsic: fit-content takes max-content when it fits");
Check(Math.Abs(IntrinsicWidth(40,"position: absolute; left: 0; top: 0; width: fit-content")-40)<0.01,"intrinsic: fit-content clamps to the available width (cb 40)");
Check(Math.Abs(IntrinsicWidth(200,"position: absolute; left: 0; top: 0")-64)<0.01,"intrinsic: positioned width:auto shrink-wraps (cb 200)");
Check(Math.Abs(IntrinsicWidth(40,"position: absolute; left: 0; top: 0")-40)<0.01,"intrinsic: shrink-to-fit clamps to the available width (cb 40)");
Check(Math.Abs(IntrinsicWidth(10,"position: absolute; left: 0; top: 0")-16)<0.01,"intrinsic: shrink-to-fit never goes below min-content (cb 10)");
var iflDoc=new BrowserDocument();var iflDiv=iflDoc.CreateElement("div");iflDoc.Insert(iflDoc.DocumentNode,iflDiv);iflDoc.SetAttribute(iflDiv,"style","width: max-content");iflDoc.Insert(iflDiv,iflDoc.CreateText("aa bb cc"));var iflStyles=Cascade.Compute(iflDoc,CssStylesheet.CreateUserAgent());var iflLayout=DocumentLayout.Layout(BoxGeneration.Generate(iflDoc,iflStyles),iflStyles,800,new FixedMeasurer());Check(Math.Abs(iflLayout.Fragments.First(f=>f.SourceNodeId==iflDiv.Id).BorderBox.Width-64)<0.01,"intrinsic: width:max-content also applies in flow");
var nstDoc=new BrowserDocument();var nstAnc=nstDoc.CreateElement("div");var nstBox=nstDoc.CreateElement("div");var nstChild=nstDoc.CreateElement("div");nstDoc.Insert(nstDoc.DocumentNode,nstAnc);nstDoc.SetAttribute(nstAnc,"style","position: relative; width: 300px; height: 100px");nstDoc.Insert(nstAnc,nstBox);nstDoc.SetAttribute(nstBox,"style","position: absolute; left: 0; top: 0; width: max-content");nstDoc.Insert(nstBox,nstChild);nstDoc.Insert(nstChild,nstDoc.CreateText("aaaa bbbb"));var nstStyles=Cascade.Compute(nstDoc,CssStylesheet.CreateUserAgent());var nstLayout=DocumentLayout.Layout(BoxGeneration.Generate(nstDoc,nstStyles),nstStyles,800,new FixedMeasurer());Check(Math.Abs(nstLayout.Fragments.First(f=>f.SourceNodeId==nstBox.Id).BorderBox.Width-72)<0.01,"intrinsic: contributions come through block children (nested max-content)");
var brDoc=new BrowserDocument();var brDiv=brDoc.CreateElement("div");brDoc.Insert(brDoc.DocumentNode,brDiv);brDoc.SetAttribute(brDiv,"style","width: 68px");brDoc.Insert(brDiv,brDoc.CreateText("aa bb"));brDoc.Insert(brDiv,brDoc.CreateElement("br"));brDoc.Insert(brDiv,brDoc.CreateText("cc dd"));var brStyles=Cascade.Compute(brDoc,CssStylesheet.CreateUserAgent());var brLayout=DocumentLayout.Layout(BoxGeneration.Generate(brDoc,brStyles),brStyles,800,new FixedMeasurer());var brLines=brLayout.Lines.Where(l=>l.BlockSourceNodeId==brDiv.Id).ToList();Check(brLines.Count==2&&brLines[0].Text=="aa bb"&&brLines[1].Text=="cc dd","br forces a line break (lines="+(brLines.Count>0?string.Join("/",brLines.Select(l=>l.Text)):"none")+")");
var brmDoc=new BrowserDocument();var brmAnc=brmDoc.CreateElement("div");var brmBox=brmDoc.CreateElement("div");brmDoc.Insert(brmDoc.DocumentNode,brmAnc);brmDoc.SetAttribute(brmAnc,"style","position: relative; width: 300px; height: 100px");brmDoc.Insert(brmAnc,brmBox);brmDoc.SetAttribute(brmBox,"style","position: absolute; left: 0; top: 0; width: max-content");brmDoc.Insert(brmBox,brmDoc.CreateText("aa bb"));brmDoc.Insert(brmBox,brmDoc.CreateElement("br"));brmDoc.Insert(brmBox,brmDoc.CreateText("cc dd"));var brmStyles=Cascade.Compute(brmDoc,CssStylesheet.CreateUserAgent());var brmLayout=DocumentLayout.Layout(BoxGeneration.Generate(brmDoc,brmStyles),brmStyles,800,new FixedMeasurer());Check(Math.Abs(brmLayout.Fragments.First(f=>f.SourceNodeId==brmBox.Id).BorderBox.Width-40)<0.01,"br splits max-content into segments (widest wins, not the sum)");
var ctlDoc=new BrowserDocument();var ctlDiv=ctlDoc.CreateElement("div");var ctlInput=ctlDoc.CreateElement("input");var ctlButton=ctlDoc.CreateElement("button");ctlDoc.Insert(ctlDoc.DocumentNode,ctlDiv);ctlDoc.Insert(ctlDiv,ctlInput);ctlDoc.Insert(ctlDiv,ctlButton);ctlDoc.Insert(ctlButton,ctlDoc.CreateText("Save"));var ctlStyles=Cascade.Compute(ctlDoc,CssStylesheet.CreateUserAgent());var ctlBoxes=BoxGeneration.Generate(ctlDoc,ctlStyles,null,new FakeControls());var ctlLayout=DocumentLayout.Layout(ctlBoxes,ctlStyles,800,new FixedMeasurer());Check(ctlBoxes.All.First(b=>b.Value.SourceNodeId==ctlInput.Id).Value.Control==ControlKind.TextInput&&ctlBoxes.All.First(b=>b.Value.SourceNodeId==ctlButton.Id).Value.Control==ControlKind.Button,"controls: input and button are classified through the host contract");Check(Math.Abs(ctlLayout.Fragments.First(f=>f.SourceNodeId==ctlInput.Id).BorderBox.Width-108)<0.01,"controls: host metrics size the replaced boxes in their sizing box (content-box input adds the UA padding+border)");Check(Math.Abs(ctlLayout.Fragments.First(f=>f.SourceNodeId==ctlButton.Id).BorderBox.Width-42.6667)<0.01,"controls: a button with content is sized by its content, not the host metrics (the metrics remain the childless button's size)");Check(ctlLayout.Fragments.Any(f=>f.Text=="Save"),"controls: a button's label is a text box like any other content (the host paints the chrome, not the label)");
var famDoc=new BrowserDocument();var famDiv=famDoc.CreateElement("div");var famCheck=famDoc.CreateElement("input");famDoc.SetAttribute(famCheck,"type","checkbox");var famRadio=famDoc.CreateElement("input");famDoc.SetAttribute(famRadio,"type","radio");var famArea=famDoc.CreateElement("textarea");var famSelect=famDoc.CreateElement("select");var famOption=famDoc.CreateElement("option");famDoc.Insert(famDoc.DocumentNode,famDiv);famDoc.Insert(famDiv,famCheck);famDoc.Insert(famDiv,famRadio);famDoc.Insert(famDiv,famArea);famDoc.Insert(famArea,famDoc.CreateText("prefilled"));famDoc.Insert(famDiv,famSelect);famDoc.Insert(famSelect,famOption);famDoc.Insert(famOption,famDoc.CreateText("One"));var famStyles=Cascade.Compute(famDoc,CssStylesheet.CreateUserAgent());var famBoxes=BoxGeneration.Generate(famDoc,famStyles,null,new FakeControls());ControlKind? FamKind(BrowserDocument.Node n)=>famBoxes.All.First(b=>b.Value.SourceNodeId==n.Id).Value.Control;Check(FamKind(famCheck)==ControlKind.Checkbox&&FamKind(famRadio)==ControlKind.Radio&&FamKind(famArea)==ControlKind.TextArea&&FamKind(famSelect)==ControlKind.Select,"controls: checkbox, radio, textarea and select are classified through the host contract");var famLayout=DocumentLayout.Layout(famBoxes,famStyles,800,new FixedMeasurer());Check(Math.Abs(famLayout.Fragments.First(f=>f.SourceNodeId==famCheck.Id).BorderBox.Width-13)<0.01,"controls: a checkbox takes the host metrics with no UA border added");Check(Math.Abs(famLayout.Fragments.First(f=>f.SourceNodeId==famArea.Id).BorderBox.Width-126)<0.01,"controls: a textarea takes the host metrics plus the UA padding and border");Check(!famLayout.Fragments.Any(f=>f.Text=="prefilled")&&!famLayout.Fragments.Any(f=>f.Text=="One"),"controls: textarea content and select options make no text boxes (the host paints them)");
var typDoc=new BrowserDocument();var typDiv=typDoc.CreateElement("div");BrowserDocument.Node TypInput(string t){var n=typDoc.CreateElement("input");typDoc.SetAttribute(n,"type",t);typDoc.Insert(typDiv,n);return n;}typDoc.Insert(typDoc.DocumentNode,typDiv);var typRange=TypInput("range");var typColor=TypInput("color");var typFile=TypInput("file");var typImage=TypInput("image");var typHidden=TypInput("hidden");var typDate=TypInput("date");var typStyles=Cascade.Compute(typDoc,CssStylesheet.CreateUserAgent());var typBoxes=BoxGeneration.Generate(typDoc,typStyles,null,new FakeControls());ControlKind? TypKind(BrowserDocument.Node n)=>typBoxes.All.First(b=>b.Value.SourceNodeId==n.Id).Value.Control;Check(TypKind(typRange)==ControlKind.Range&&TypKind(typColor)==ControlKind.Color&&TypKind(typFile)==ControlKind.File&&TypKind(typImage)==ControlKind.ImageButton&&TypKind(typHidden)==ControlKind.Hidden,"controls: range, color, file, image and hidden inputs are classified");Check(TypKind(typDate)==ControlKind.TextInput,"controls: date inputs are text-editable controls in this slice");var typLayout=DocumentLayout.Layout(typBoxes,typStyles,800,new FixedMeasurer());var hiddenFrag=typLayout.Fragments.First(f=>f.SourceNodeId==typHidden.Id);Check(hiddenFrag.BorderBox.Width==0&&hiddenFrag.BorderBox.Height==0,"controls: a hidden input's box is zero-sized");
var cbDoc=new BrowserDocument();var cbDiv=cbDoc.CreateElement("div");cbDoc.Insert(cbDoc.DocumentNode,cbDiv);var cbBtn=cbDoc.CreateElement("button");cbDoc.Insert(cbDiv,cbBtn);cbDoc.Insert(cbBtn,cbDoc.CreateText("Go"));var cbStyles=Cascade.Compute(cbDoc,CssStylesheet.CreateUserAgent());var cbBoxes=BoxGeneration.Generate(cbDoc,cbStyles,null,new FakeControls());var cbLayout=DocumentLayout.Layout(cbBoxes,cbStyles,800,new FixedMeasurer());var cbBtnF=cbLayout.Fragments.First(f=>f.SourceNodeId==cbBtn.Id);
Check(Math.Abs(cbLayout.Fragments[0].BorderBox.Height-22)<0.01&&Math.Abs(cbBtnF.BorderBox.Y)<0.01,"controls: a button aligns on its host baseline, so its line takes no strut descent (root h="+cbLayout.Fragments[0].BorderBox.Height+", btn y="+cbBtnF.BorderBox.Y+")");
// Fieldset/legend: the first legend straddles the top border — its
// border box tops at the fieldset's border-box top, shrink-to-fit
// wide; the remaining content stacks from the legend's bottom plus
// the top padding, and the top border never enters the height:
// 19.2 (legend) + 5.6 + 16+19.2+16 (the paragraph and its margins)
// + 10 + 2 (bottom border) = 88.
var fsDoc=new BrowserDocument();var fsBody=fsDoc.CreateElement("body");fsDoc.Insert(fsDoc.DocumentNode,fsBody);var fsEl=fsDoc.CreateElement("fieldset");fsDoc.Insert(fsBody,fsEl);var fsLegend=fsDoc.CreateElement("legend");fsDoc.Insert(fsEl,fsLegend);fsDoc.Insert(fsLegend,fsDoc.CreateText("Group"));var fsP=fsDoc.CreateElement("p");fsDoc.Insert(fsEl,fsP);fsDoc.Insert(fsP,fsDoc.CreateText("content"));var fsStyles=Cascade.Compute(fsDoc,CssStylesheet.CreateUserAgent());var fsLayout=DocumentLayout.Layout(BoxGeneration.Generate(fsDoc,fsStyles,null,new FakeControls()),fsStyles,800,new FixedMeasurer());var fsF=fsLayout.Fragments.First(f=>f.SourceNodeId==fsEl.Id);var lgF=fsLayout.Fragments.First(f=>f.SourceNodeId==fsLegend.Id);var pF=fsLayout.Fragments.First(f=>f.SourceNodeId==fsP.Id);
Check(Math.Abs(lgF.BorderBox.Y-fsF.BorderBox.Y)<0.01&&Math.Abs(lgF.BorderBox.Width-44)<0.01,"fieldset: the legend tops at the border-box top, shrink-to-fit (legend y="+lgF.BorderBox.Y+", w="+lgF.BorderBox.Width+", fs y="+fsF.BorderBox.Y+")");
Check(Math.Abs(pF.BorderBox.Y-(fsF.BorderBox.Y+40.8))<0.01&&Math.Abs(fsF.BorderBox.Height-88)<0.01,"fieldset: content stacks below the legend and the height carries no top border (p dy="+(pF.BorderBox.Y-fsF.BorderBox.Y)+", fs h="+fsF.BorderBox.Height+")");
var cjkDoc=new BrowserDocument();var cjkRoot=cjkDoc.CreateElement("div");cjkDoc.Insert(cjkDoc.DocumentNode,cjkRoot);cjkDoc.SetAttribute(cjkRoot,"style","width: 50px");cjkDoc.Insert(cjkRoot,cjkDoc.CreateText("中文中文中文中文中文"));var cjkStyles=Cascade.Compute(cjkDoc,CssStylesheet.CreateUserAgent());var cjkLayout=DocumentLayout.Layout(BoxGeneration.Generate(cjkDoc,cjkStyles),cjkStyles,800,new FixedMeasurer());Check(Math.Abs(cjkLayout.Fragments[0].BorderBox.Height-38.4)<0.01,"CJK text wraps between characters (h="+cjkLayout.Fragments[0].BorderBox.Height+")");
Check(CssLength.Parse("2ch").Resolve(new(16,16,null,800,600,8))==16&&CssLength.Parse("2ch").Resolve(new(16,16,null,800,600)) is null,"ch resolves against the measured 0 advance, and is unset without one");
var chDoc=new BrowserDocument();var chDiv=chDoc.CreateElement("div");chDoc.Insert(chDoc.DocumentNode,chDiv);chDoc.SetAttribute(chDiv,"style","width: 4ch; height: 2ch");var chStyles=Cascade.Compute(chDoc,CssStylesheet.CreateUserAgent());var chLayout=DocumentLayout.Layout(BoxGeneration.Generate(chDoc,chStyles),chStyles,800,new FixedMeasurer());Check(Math.Abs(chLayout.Fragments.First(f=>f.SourceNodeId==chDiv.Id).BorderBox.Width-32)<0.01&&Math.Abs(chLayout.Fragments.First(f=>f.SourceNodeId==chDiv.Id).BorderBox.Height-16)<0.01,"ch sizes a box from the font's 0 advance (FixedMeasurer: 8px per char)");
var baDoc=new BrowserDocument();var baDiv=baDoc.CreateElement("div");baDoc.Insert(baDoc.DocumentNode,baDiv);baDoc.SetAttribute(baDiv,"style","width: 40px; word-break: break-all");baDoc.Insert(baDiv,baDoc.CreateText("aaaaaaaa"));var baStyles=Cascade.Compute(baDoc,CssStylesheet.CreateUserAgent());var baLayout=DocumentLayout.Layout(BoxGeneration.Generate(baDoc,baStyles),baStyles,800,new FixedMeasurer());var baLines=baLayout.Lines.Where(l=>l.BlockSourceNodeId==baDiv.Id).ToList();Check(baLines.Count==2&&string.Concat(baLines[0].Fragments.Select(f=>f.Text))=="aaaaa"&&string.Concat(baLines[1].Fragments.Select(f=>f.Text))=="aaa","word-break: break-all breaks a word between any two characters (lines="+(baLines.Count>0?string.Join("/",baLines.Select(l=>l.Text)):"none")+")");
var laDoc=new BrowserDocument();var laDiv=laDoc.CreateElement("div");laDoc.Insert(laDoc.DocumentNode,laDiv);laDoc.SetAttribute(laDiv,"style","width: 40px; line-break: anywhere");laDoc.Insert(laDiv,laDoc.CreateText("aa-aa-aa"));var laStyles=Cascade.Compute(laDoc,CssStylesheet.CreateUserAgent());var laLayout=DocumentLayout.Layout(BoxGeneration.Generate(laDoc,laStyles),laStyles,800,new FixedMeasurer());var laLines=laLayout.Lines.Where(l=>l.BlockSourceNodeId==laDiv.Id).ToList();Check(laLines.Count==2&&string.Concat(laLines[0].Fragments.Select(f=>f.Text))=="aa-aa"&&string.Concat(laLines[1].Fragments.Select(f=>f.Text))=="-aa","line-break: anywhere breaks around punctuation too (lines="+(laLines.Count>0?string.Join("/",laLines.Select(l=>l.Text)):"none")+")");
var kernDoc=new BrowserDocument();var kernDiv=kernDoc.CreateElement("div");kernDoc.Insert(kernDoc.DocumentNode,kernDiv);kernDoc.SetAttribute(kernDiv,"style","width: 30px; word-break: break-all");kernDoc.Insert(kernDiv,kernDoc.CreateText("aaaa"));var kernStyles=Cascade.Compute(kernDoc,CssStylesheet.CreateUserAgent());var kernLayout=DocumentLayout.Layout(BoxGeneration.Generate(kernDoc,kernStyles),kernStyles,800,new KernMeasurer());var kernLines=kernLayout.Lines.Where(l=>l.BlockSourceNodeId==kernDiv.Id).ToList();Check(kernLines.Count==1&&Math.Abs(kernLayout.Fragments.Where(f=>f.Text is { Length: 1 }).Sum(f=>f.BorderBox.Width)-23)<0.01,"per-character pieces carry the shaped word's advances (kerning preserved: pieces sum to 23, not 32)");
var bsDoc=new BrowserDocument();var bsDiv=bsDoc.CreateElement("div");bsDoc.Insert(bsDoc.DocumentNode,bsDiv);bsDoc.SetAttribute(bsDiv,"style","width: 24px; white-space: break-spaces");bsDoc.Insert(bsDiv,bsDoc.CreateText("aa  bb"));var bsStyles=Cascade.Compute(bsDoc,CssStylesheet.CreateUserAgent());var bsLayout=DocumentLayout.Layout(BoxGeneration.Generate(bsDoc,bsStyles),bsStyles,800,new FixedMeasurer());var bsLines=bsLayout.Lines.Where(l=>l.BlockSourceNodeId==bsDiv.Id).ToList();Check(bsLines.Count==2&&bsLines[0].Fragments.Select(f=>f.Text).SequenceEqual(new[]{"aa"," "})&&bsLines[1].Fragments.Select(f=>f.Text).SequenceEqual(new[]{" ","bb"}),"break-spaces: preserved spaces wrap like characters and survive at a line start (lines="+(bsLines.Count>0?string.Join("/",bsLines.Select(l=>l.Text)):"none")+")");
var pwDoc=new BrowserDocument();var pwDiv=pwDoc.CreateElement("div");pwDoc.Insert(pwDoc.DocumentNode,pwDiv);pwDoc.SetAttribute(pwDiv,"style","width: 24px; white-space: pre-wrap");pwDoc.Insert(pwDiv,pwDoc.CreateText("aa  bb"));var pwStyles=Cascade.Compute(pwDoc,CssStylesheet.CreateUserAgent());var pwLayout=DocumentLayout.Layout(BoxGeneration.Generate(pwDoc,pwStyles),pwStyles,800,new FixedMeasurer());var pwLines=pwLayout.Lines.Where(l=>l.BlockSourceNodeId==pwDiv.Id).ToList();Check(pwLines.Count==2&&pwLines[0].Fragments.Select(f=>f.Text).SequenceEqual(new[]{"aa"," "," "})&&pwLines[1].Fragments.Select(f=>f.Text).SequenceEqual(new[]{"bb"}),"pre-wrap: preserved spaces hang past the line end instead of wrapping (lines="+(pwLines.Count>0?string.Join("/",pwLines.Select(l=>l.Text)):"none")+")");
var preDoc=new BrowserDocument();var preDiv=preDoc.CreateElement("div");preDoc.Insert(preDoc.DocumentNode,preDiv);preDoc.SetAttribute(preDiv,"style","width: 40px; white-space: pre");preDoc.Insert(preDiv,preDoc.CreateText("aaaaaaaa\nbb"));var preStyles=Cascade.Compute(preDoc,CssStylesheet.CreateUserAgent());var preLayout=DocumentLayout.Layout(BoxGeneration.Generate(preDoc,preStyles),preStyles,800,new FixedMeasurer());var preLines=preLayout.Lines.Where(l=>l.BlockSourceNodeId==preDiv.Id).ToList();Check(preLines.Count==2&&preLines[0].Text=="aaaaaaaa"&&preLines[1].Text=="bb","pre: no soft wrapping (the long line overflows) and the newline forces a break (lines="+(preLines.Count>0?string.Join("/",preLines.Select(l=>l.Text)):"none")+")");
var hngDoc=new BrowserDocument();var hngDiv=hngDoc.CreateElement("div");var hngSpan=hngDoc.CreateElement("span");hngDoc.Insert(hngDoc.DocumentNode,hngDiv);hngDoc.SetAttribute(hngDiv,"style","width: 32px");hngDoc.Insert(hngDiv,hngDoc.CreateText("a a"));hngDoc.Insert(hngDiv,hngSpan);hngDoc.SetAttribute(hngSpan,"style","white-space: pre-wrap");hngDoc.Insert(hngSpan,hngDoc.CreateText("   "));hngDoc.Insert(hngDiv,hngDoc.CreateText(" bbbb"));var hngStyles=Cascade.Compute(hngDoc,CssStylesheet.CreateUserAgent());var hngLayout=DocumentLayout.Layout(BoxGeneration.Generate(hngDoc,hngStyles),hngStyles,800,new FixedMeasurer());var hngLines=hngLayout.Lines.Where(l=>l.BlockSourceNodeId==hngDiv.Id).ToList();Check(hngLines.Count==2&&hngLines[0].Fragments.Select(f=>f.Text).SequenceEqual(new[]{"a","a"," "," "," "})&&hngLines[1].Fragments.Select(f=>f.Text).SequenceEqual(new[]{"bbbb"}),"a run of hanging spaces hangs as a whole, however long it is (lines="+(hngLines.Count>0?string.Join("/",hngLines.Select(l=>l.Text)):"none")+")");
var negmDoc=new BrowserDocument();var negmParent=negmDoc.CreateElement("div");var negmChild=negmDoc.CreateElement("div");negmDoc.Insert(negmDoc.DocumentNode,negmParent);negmDoc.SetAttribute(negmParent,"style","width: 200px");negmDoc.Insert(negmParent,negmChild);negmDoc.SetAttribute(negmChild,"style","margin-left: -40px; width: 100px");negmDoc.Insert(negmChild,negmDoc.CreateText("aaaa bbbb"));var negmStyles=Cascade.Compute(negmDoc,CssStylesheet.CreateUserAgent());var negmLayout=DocumentLayout.Layout(BoxGeneration.Generate(negmDoc,negmStyles),negmStyles,800,new FixedMeasurer());var negmLines=negmLayout.Lines.Where(l=>l.BlockSourceNodeId==negmChild.Id).ToList();Check(negmLines.Count==1,"a negatively-margined child's lines use its own width, not the float context's clipped interval (lines="+negmLines.Count+")");
var negDoc=new BrowserDocument();var negRoot=negDoc.CreateElement("div");var negBox=negDoc.CreateElement("div");negDoc.Insert(negDoc.DocumentNode,negRoot);negDoc.SetAttribute(negRoot,"style","width: 300px");negDoc.Insert(negRoot,negBox);negDoc.SetAttribute(negBox,"style","margin: -10px auto 0; width: 100px; height: 10px");var negStyles=Cascade.Compute(negDoc,CssStylesheet.CreateUserAgent());var negLayout=DocumentLayout.Layout(BoxGeneration.Generate(negDoc,negStyles),negStyles,800,new FixedMeasurer());Check(negLayout.Fragments.First(f=>f.SourceNodeId==negBox.Id).BorderBox==new Rect(100,-10,100,10),"mixed auto and negative margins in one shorthand");
var attributeDoc=new BrowserDocument();var html=attributeDoc.CreateElement("div");attributeDoc.Insert(attributeDoc.DocumentNode,html);var attrVersion=attributeDoc.Version;var attrTreeVersion=attributeDoc.StructuralVersion;attributeDoc.SetAttribute(html,"ID","hero");Check(attributeDoc.Version==attrVersion+1&&attributeDoc.StructuralVersion==attrTreeVersion&&attributeDoc.GetElementById("hero")==html&&html.GetAttribute("Id")=="hero","HTML attribute normalization and version");attributeDoc.SetAttribute(html,"id","hero");Check(attributeDoc.Version==attrVersion+1,"equivalent HTML attribute is unchanged");Check(attributeDoc.RemoveAttribute(html,"iD")&&html.GetAttribute("ID") is null,"HTML attribute removal normalization");var svg=attributeDoc.CreateElement("svg","http://www.w3.org/2000/svg");attributeDoc.SetAttribute(svg,"viewBox","0 0 1 1");Check(svg.GetAttribute("viewBox")=="0 0 1 1"&&svg.GetAttribute("viewbox") is null,"foreign attribute case");var first=attributeDoc.CreateElement("first");var second=attributeDoc.CreateElement("second");var third=attributeDoc.CreateElement("third");attributeDoc.Insert(html,first);attributeDoc.Insert(html,second);attributeDoc.Insert(html,third);attributeDoc.Insert(html,first,2);var moveMutation=attributeDoc.Mutations[^1];Check(html.Children.SequenceEqual(new[]{second,third,first})&&moveMutation.OldIndex==0&&moveMutation.NewIndex==2&&moveMutation.OldParentId==html.Id&&moveMutation.NewParentId==html.Id,"browser same-parent move and journal indices");
var browserDoc=new BrowserDocument();var browserParent=browserDoc.CreateElement("section");var browserChild=browserDoc.CreateElement("span");var browserText=browserDoc.CreateText("hello");browserDoc.SetAttribute(browserChild,"id","target");browserDoc.Insert(browserDoc.DocumentNode,browserParent);browserDoc.Insert(browserParent,browserChild);browserDoc.Insert(browserChild,browserText);Check(browserDoc.GetElementById("target")==browserChild&&browserText.IsConnected,"browser connected lookup");browserDoc.Remove(browserParent,browserChild);Check(!browserChild.IsConnected&&!browserText.IsConnected&&browserDoc.GetElementById("target") is null&&browserDoc.Descendants(browserChild).Single()==browserText,"browser detached subtree");browserDoc.Insert(browserParent,browserChild,0);Check(browserChild.IsConnected&&browserDoc.GetElementById("target")==browserChild&&browserChild.Children.Single()==browserText,"browser reinsert preserves identity");var browserBefore=browserDoc.Version;var browserTreeVersion=browserDoc.StructuralVersion;browserDoc.SetText(browserText,"changed");Check(browserDoc.Version==browserBefore+1&&browserDoc.StructuralVersion==browserTreeVersion,"browser payload version");browserDoc.Remove(browserParent,browserChild);browserDoc.ReleaseDetached(browserChild);bool released=false;try{_=browserText.Text;}catch(ArgumentException){released=true;}Check(released&&browserDoc.Mutations.Count(m=>m.TreeVersion.HasValue)==browserDoc.StructuralVersion,"browser release and structural journal");
var treeDoc=new TreeDocument<string>();var treeEvents=new List<TreeChange>();treeDoc.Changed+=treeEvents.Add;var treeRoot=treeDoc.Add("root","r");var treeChild=treeDoc.Add("child","c",treeRoot);var treeOther=treeDoc.Add("other","o");var treeVersion=treeDoc.Version;bool cycleDenied=false;try{treeDoc.Move(treeRoot,treeChild);}catch(InvalidOperationException){cycleDenied=true;}Check(cycleDenied&&treeRoot.Parent is null&&treeChild.Parent==treeRoot&&treeDoc.Version==treeVersion,"tree cycle rejection is atomic");bool badIndex=false;try{treeDoc.Move(treeChild,treeOther,2);}catch(ArgumentOutOfRangeException){badIndex=true;}Check(badIndex&&treeChild.Parent==treeRoot&&treeDoc.Version==treeVersion,"tree invalid move is atomic");treeDoc.Move(treeChild,treeOther);treeDoc.Detach(treeChild);Check(treeChild.Parent is null&&treeDoc.Roots.Contains(treeChild)&&treeDoc.TryGet("child",out var foundTreeChild)&&foundTreeChild==treeChild,"tree detach retains identity");var removedTree=treeDoc.RemoveSubtree(treeOther);Check(removedTree.Count==1&&!treeDoc.TryGet("other",out _)&&treeEvents.Count==treeDoc.Version,"tree removal and notifications");
var reusableLines=LineBuilder.Layout(new(10,20,100,100),[new("a",new(30,20),15),new("b",new(30,10),7)],(top,height,required)=>new(top,20,80),gap:2);Check(reusableLines.Lines.Count==2&&reusableLines.Boxes["a"].X==20&&reusableLines.Boxes["b"].Y==40&&reusableLines.Guidelines.Resolve(new(10,20,100,100)).Horizontal["a.baseline"]==35,"reusable line scaffold with available space");
var floatFlow=new FloatFormatting(new Rect(10,20,100,100));var fl=floatFlow.Place("left",FloatSide.Left,new Size(40,30),20);var fr=floatFlow.Place("right",FloatSide.Right,new Size(30,20),20);Check(fl.Bounds==new Rect(10,20,40,30)&&fr.Bounds==new Rect(80,20,30,20)&&floatFlow.AvailableAt(20,10).Width==30,"float exclusion");var below=floatFlow.Place("next",FloatSide.Left,new Size(50,10),20);Check(below.Bounds.Y==40&&below.Bounds.X==50,"float moves below obstruction");Check(floatFlow.Clearance(20,ClearSide.Both)==50,"float clearance");Check(floatFlow.Guidelines().Resolve(new Rect(10,20,100,100)).Vertical["right.left"]==80,"float guideline origin");
var intrinsicWidth=new IntrinsicWidths(30,100);Check(intrinsicWidth.FitContent(5)==30&&intrinsicWidth.FitContent(50)==50&&intrinsicWidth.FitContent(200)==100,"intrinsic fit");
var band=floatFlow.FindLineBand(20,10,50);Check(band.Top==50&&band.Interval.Left==10&&band.Interval.Right==110,"line band clears floats");
var hangFloat=new FloatFormatting(new(0,0,150,100));hangFloat.Place("float",FloatSide.Left,new(50,30),0);var hangBeside=InlineFormatting.LayoutAroundFloats(new(0,0,150,100),[new("word",new(103,10),8,4)],hangFloat);Check(hangBeside.Fragments["word"]==new Rect(50,0,103,10),"trailing hang fits the first item beside a float");var noHangBeside=InlineFormatting.LayoutAroundFloats(new(0,0,150,100),[new("word",new(103,10),8)],hangFloat);Check(noHangBeside.Fragments["word"].Y==30,"non-hanging item moves below float");
var inlineFloats=new FloatFormatting(new(10,20,100,100));inlineFloats.Place("picture",FloatSide.Left,new(40,25),20);var wrapped=InlineFormatting.LayoutAroundFloats(new(10,20,100,100),[new("one",new(35,10),8),new("two",new(35,20),15),new("large",new(120,10),8)],inlineFloats,lineGap:2);Check(wrapped.Lines.Count==3&&wrapped.Fragments["one"].X==50&&wrapped.Fragments["two"].X==50&&wrapped.Fragments["large"].Y>=45&&wrapped.Fragments["large"].Width==120,"inline lines around floats");Check(wrapped.Guidelines.Resolve(new(10,20,100,100)).Horizontal["two.baseline"]==wrapped.Lines[1].Baseline,"float inline baseline guideline");
var mixed=InlineFloatFormatting.Layout(new(10,20,100,100),[new InlineTextItem(new("before",new(30,10),8)),new InlineFloatItem("image",FloatSide.Left,new(40,30)),new InlineTextItem(new("after",new(30,10),8))],lineGap:2);Check(mixed.Inline.Fragments["before"].X==50&&mixed.Floats[0].Bounds==new Rect(10,20,40,30)&&mixed.Inline.Fragments["after"].X==80&&mixed.Inline.Fragments["after"].Y==20&&mixed.ContentHeight==30,"source order floats and text");Check(mixed.Guidelines.Resolve(new(10,20,100,100)).Vertical["image.right"]==50,"mixed float guidelines");
var rightMixed=InlineFloatFormatting.Layout(new(0,0,100,100),[new InlineTextItem(new("before",new(30,10),8)),new InlineFloatItem("rightFloat",FloatSide.Right,new(40,20)),new InlineTextItem(new("after",new(20,10),8))]);Check(rightMixed.Floats[0].Bounds==new Rect(60,0,40,20)&&rightMixed.Inline.Fragments["before"].X==0&&rightMixed.Inline.Fragments["after"].X==30,"right float shares line");var deferred=InlineFloatFormatting.Layout(new(0,0,100,100),[new InlineTextItem(new("wide",new(80,10),8)),new InlineFloatItem("float",FloatSide.Right,new(40,20))]);Check(deferred.Floats[0].Bounds.Y==10&&deferred.Inline.Fragments["wide"].Y==0,"float deferred after full line");
var oversized=new FloatFormatting(new Rect(10,20,100,100));oversized.Place("block",FloatSide.Right,new Size(20,10),20);Check(oversized.Place("wide",FloatSide.Left,new Size(120,5),20).Bounds==new Rect(10,30,120,5),"oversized float falls below obstruction");Check(oversized.AvailableAt(35,5).Width==100,"float bottom edge does not exclude");
var table=TableFormatting.Layout(new Point(10,20),2,2,[new("a",0,0,new(20,40),10),new("b",0,1,new(30,60),15),new("wide",1,0,new(70,120),20,ColumnSpan:2)],100,4,2);Check(table.Bounds==new Rect(10,20,100,37)&&Math.Abs(table.Cells["wide"].Width-100)<1e-8&&table.Cells["wide"].Y==37,"table tracks and spans");Check(table.Guidelines.Resolve(table.Bounds).Vertical["a.left"]==10,"table guideline origin");bool overlapRejected=false;try{TableFormatting.Layout(new(0,0),1,1,[new("a",0,0,new(0,0),0),new("b",0,0,new(0,0),0)],10);}catch(ArgumentException){overlapRejected=true;}Check(overlapRejected,"table rejects overlapping cells");
var tallTable=TableFormatting.Layout(new(0,0),2,2,[new("tall",0,0,new(10,10),50,RowSpan:2),new("upper",0,1,new(10,10),10),new("lower",1,1,new(10,10),10)],5,2,4);Check(tallTable.Bounds.Width==22&&tallTable.Cells["tall"].Height==50,"table minimum width and row span");
Check(BlockFormatting.CollapseMargins(new[]{20.0,-7,8})==13,"mixed margin collapse");var blocks=BlockFormatting.Layout(new(100,200,300,400),[new("a",100,20,MarginTop:5,MarginBottom:20),new("b",80,10,MarginTop:-7,MarginBottom:3)]);Check(blocks.Boxes["a"].Y==205&&blocks.Boxes["b"].Y==238&&blocks.ContentHeight==51,"block placement");Check(blocks.Guidelines.Resolve(new(100,200,300,400)).Horizontal["b.top"]==238,"block guideline origin");
var inline=InlineFormatting.Layout(new(20,30,70,100),[new("first",new(40,20),15),new("second",new(40,10),7)],lineGap:3);Check(inline.Lines.Count==2&&inline.Fragments["second"].Y==53&&inline.Guidelines.Resolve(new(20,30,70,100)).Horizontal["first.baseline"]==45,"inline lines and baseline");
var positioned=PositionedFormatting.Layout(new(20,30,200,100),[new("box",10,10,Left:20,Right:30,Top:5)]);Check(positioned.Boxes["box"]==new Rect(40,35,150,10),"positioned stretch");
var c=new LayoutContainer(new(0,0,100,100),"scroll");c.Add("b",new(0,0,10,10),[new(BoxEdge.Left,Target:"a",TargetEdge:BoxEdge.Right,Offset:5)]);c.Add("a",new(-20,-5,10,10));var r=c.Layout();Check(r.Ok&&r.Order.SequenceEqual(new[]{"a","b"})&&r.Boxes!["b"].X==-5&&r.ContentBounds==new Rect(-20,-5,25,15),"dependency and content bounds");
var cycle=new LayoutContainer(new(0,0,10,10));cycle.Add("a",new(0,0,1,1),[new(BoxEdge.Left,Target:"b",TargetEdge:BoxEdge.Right)]);cycle.Add("b",new(0,0,1,1),[new(BoxEdge.Left,Target:"a",TargetEdge:BoxEdge.Right)]);cycle.Add("downstream",new(0,0,1,1),[new(BoxEdge.Left,Target:"a",TargetEdge:BoxEdge.Right)]);var cr=cycle.Layout();Check(!cr.Ok&&cr.Cycle!.SequenceEqual(new[]{"a","b"})&&cr.Blocked!.Count==3,"cycle reporting");
var stretch=new LayoutContainer(new(0,0,200,100)){Guidelines=new(new(){{"left",20},{"right",180}},new(){{"top",10},{"bottom",80}})};stretch.Add("box",new(0,0,10,10),[new(BoxEdge.Left,Guideline:"left"),new(BoxEdge.Right,Guideline:"right"),new(BoxEdge.Top,Guideline:"top"),new(BoxEdge.Bottom,Guideline:"bottom")]);var sr=stretch.Layout();Check(sr.Ok&&sr.Boxes!["box"]==new Rect(20,10,160,70),"opposite edges");
Console.WriteLine("Container parity checks passed");
var flow=new FlowScaffold("flow",10,5);var flowBoxes=flow.LayoutChildren(new Rect(20,30,100,100),[new(60,10),new(60,20)]);Check(flowBoxes[1].Layout(new(20,30,100,100))==new Rect(20,45,60,20)&&flow.ContentHeight==35,"flow wrapping");flow.LayoutChildren(new(0,0,100,100),[]);Check(!flow.Scaffold.Vertical.ContainsKey("item0.left"),"flow clears stale lines");
var glueFlow=new FlowScaffold("glueflow",0,0);var glueBoxes=glueFlow.LayoutChildren(new Rect(0,0,14,100),[new(15,10),new(59,10),new(15,10)],baselines:null,"top",breakAfter:null,aligns:null,noBreakBefore:[false,true,true]);Check(glueBoxes[1].Layout(new(0,0,14,100)).Y==0&&glueBoxes[2].Layout(new(0,0,14,100)).Y==0&&glueFlow.ContentHeight==10,"flow no-break-before glue keeps one row");
var glueLines=LineBuilder.Layout(new(0,0,14,100),[new("ga",new(15,10),5),new("gb",new(59,10),5,NoBreakBefore:true),new("gc",new(15,10),5,NoBreakBefore:true)],(top,height,required)=>new(top,0,14));Check(glueLines.Lines.Count==1&&glueLines.Boxes["gb"].X==15,"line builder no-break-before glue keeps one line");
var masonry=new MasonryScaffold("m",3,10);var mb=masonry.LayoutChildren(new(0,0,5,100),[new(10,10)]);Check(mb[0].Layout(new(0,0,5,100)).Width==0,"narrow masonry");
Console.WriteLine("Dynamic scaffold parity checks passed");
var stagger=new StaggeredScaffold("stagger",2,8,8);stagger.LayoutChildren(new(0,0,100,100),[new(10,100),new(10,40)]);Check(stagger.ContentHeight==100,"staggered height");stagger.LayoutChildren(new(0,0,100,100),[new(10,20)]);Check(!stagger.Scaffold.Vertical.ContainsKey("item1.left"),"staggered clears stale lines");
var text=new TextLineScaffold("text",4,2);var fragments=text.LayoutFragments(new(10,20,100,100),[new(new(30,20),15),new(new(30,10),7)]);Check(fragments[1].Layout(new(10,20,100,100)).Y==28 && text.Scaffold.Resolve(new(10,20,100,100)).Horizontal["line0.baseline"]==35,"text baseline");
var tightLines=LineBuilder.Layout(new(0,0,100,100),[new("t",new(30,20),30),new("s",new(30,10),7)],(top,height,required)=>new(top,20,80));Check(tightLines.Lines.Count==1&&Math.Abs(tightLines.Lines[0].Bounds.Height-33)<1e-9&&Math.Abs(tightLines.Boxes["t"].Y)<1e-9&&Math.Abs(tightLines.Boxes["s"].Y-23)<1e-9,"line builder: a baseline below its box (negative leading) is honoured -- line height = max baseline 30 + max descent 3, items placed by the shared baseline");
var tightText=new TextLineScaffold("tight",0,0);var tightFrags=tightText.LayoutFragments(new(0,0,100,100),[new(new(30,20),30)]);Check(Math.Abs(tightFrags[0].Layout(new(0,0,100,100)).Y)<1e-9&&Math.Abs(tightText.Scaffold.Resolve(new(0,0,100,100)).Horizontal["line0.baseline"]-30)<1e-9&&Math.Abs(tightText.ContentHeight-20)<1e-9,"text scaffold: a baseline below its box keeps the fragment height as the line height");text.LayoutFragments(new(0,0,100,100),[]);Check(!text.Scaffold.Horizontal.ContainsKey("line0.baseline"),"text clears stale lines");
var equal=LinearGroup.Solve(new Dictionary<string,double>{{"a",30},{"b",50}},[new(new Dictionary<string,double>{{"a",1},{"b",-1}},0),new(new Dictionary<string,double>{{"a",1},{"b",1}},100)]);Check(equal.Ok&&equal.Values!["a"]==50&&equal.Values["b"]==50,"equal group");
var soft=LinearGroup.Solve(new Dictionary<string,double>{{"a",0}},[new(new Dictionary<string,double>{{"a",1}},1,false,2),new(new Dictionary<string,double>{{"a",1}},2,false,1)]);Check(soft.Ok&&soft.Values!["a"]==1&&soft.RejectedSoft.SequenceEqual(new[]{1}),"soft priority");
var bad=LinearGroup.Solve(new Dictionary<string,double>{{"a",0}},[new(new Dictionary<string,double>{{"a",1}},1),new(new Dictionary<string,double>{{"a",1}},2)]);Check(!bad.Ok&&bad.Code=="infeasible","infeasible");
var calls=0;var host=new LayoutHost((available,measured)=>new(new(100,100),new(-10,-5,120,110),NextAvailable:new Dictionary<string,AvailableSize>{{"text",new(50,null)}},Boxes:new Dictionary<string,Rect>{{"text",new(0,0,50,measured["text"].Size.Height)}}),"scroll");host.Add("text",a=>{calls++;return new(new(a.Width??100,a.Width==50?40:20),12);});var hr=host.Layout(new(100,null));Check(hr.Ok&&hr.Converged&&calls==2&&hr.ScrollBounds!.Value.X==-10&&hr.Placement!.Boxes!["text"].Height==40,"host measurement and scroll bounds");host.Layout(new(100,null));Check(calls==2,"host cache");host.MarkDirty();host.Layout(new(100,null));Check(calls==4,"host dirty");
var rect=new Rect(0,0,10,20);var rotation=VisualTransform.Make(rect,new(0,0),rotationDegrees:90);var visual=VisualTransform.Bounds(rect,rotation);Check(Math.Abs(visual.X+20)<1e-8&&Math.Abs(visual.Width-20)<1e-8&&VisualTransform.HitTest(rect,rotation,new(-10,5)).Hit&&!VisualTransform.HitTest(rect,rotation,new(10,5)).Hit,"transformed bounds and hit");var zero=VisualTransform.Make(rect,new(0,0),new(0,1));Check(!VisualTransform.HitTest(rect,zero,new(0,0)).Hit&&VisualTransform.HitTest(rect,zero,new(0,0)).Diagnostic!="","singular transform");var parent=VisualTransform.Make(rect,new(0,0),rotationDegrees:90);var child=VisualTransform.Make(rect,new(0,0),new(2,2));var composed=(parent*child).Apply(new(1,0));Check(Math.Abs(composed.Y-2)<1e-8,"nested transforms");
var registry=new ElementRegistry().RegisterBox("center",new(0,10,40,20)).RegisterBox("text",new(0,10,40,20),baselineOffset:14).ToScaffold().Resolve(new(0,0,100,100));Check(registry.Horizontal["center.baseline"]==20&&registry.Horizontal["text.baseline"]==24,"element baseline");
var device=Device.Scaffolds(new(20,30,1440,900),new Insets(30,20,40,10));var lines=device.Scaffold.Resolve(new(20,30,1440,900));Check(lines.Vertical["c0"]==device.Pick.ContentArea.X&&lines.Vertical["c12"]==device.Pick.ContentArea.X+device.Pick.ContentArea.Width&&lines.Horizontal["top"]==60,"device scaffold");
var template=new LayoutTemplate((data,available)=>new(new(available.Width??50,20)),(bounds,data)=>new(Scaffold.InsetFrame("slot",0),[new("content","left","right","top","bottom",Tag:"label")]));var repeated=template.RepeatFlow(new(0,0,110,100),[new("a"),new("b"),new("c")],50,10,5);Check(repeated.Instances.Count==3&&repeated.ContentHeight==45&&repeated.Instances[2].Slots[0].Rect.Y==25,"template flow");var tree=template.RepeatTree(new(0,0,100,100),[new("root",Children:[new("child")])],20,5);Check(tree.Instances[1].Id=="root/child"&&tree.Instances[1].Slots[0].Id=="root/child/content"&&tree.Instances[1].Rect.X==20,"template tree");
var surface=new TestSurface();var adapter=new ViewportAdapter<string>(surface);adapter.Register("text","label");adapter.Apply(hr,transforms:new Dictionary<string,AffineTransform>{{"text",rotation}});Check(surface.Scrollable&&surface.Extent.X==-10&&surface.Applied.ContainsKey("label")&&adapter.Wireframe().Boxes["text"].Count==4,"viewport apply");adapter.RestorePosition(new(-5,3));Check(surface.Offset==new Point(5,8),"viewport position");Check(adapter.HitTest("missing",new(0,0)).Diagnostic=="Unknown element","viewport missing element");
Console.WriteLine("Shell kit checks:");
var coord=new SurfaceCoordinator();coord.AddSurface("main",new(100,100,800,600));coord.AddSurface("keyboard",new(0,0,400,120));coord.Attach("keyboard",BoxEdge.Top,"main",null,BoxEdge.Bottom,8);coord.Attach("keyboard",BoxEdge.Left,"main",null,BoxEdge.Left,0);coord.Attach("keyboard",BoxEdge.Right,"main",null,BoxEdge.Right,0);var cres=coord.Resolve();Check(cres.Ok&&cres.Surfaces!["keyboard"]==new Rect(100,708,800,120),"coordinator keyboard follows main window");coord.SetBoxes("main",new Dictionary<string,Rect>{{"rail",new(796,0,4,600)}});coord.AddSurface("squares",new(0,0,28,200));coord.Attach("squares",BoxEdge.Left,"main","rail",BoxEdge.Right,4);coord.Attach("squares",BoxEdge.Top,"main",null,BoxEdge.Top,40);var cres2=coord.Resolve();Check(cres2.Ok&&cres2.Surfaces!["squares"].X==904&&cres2.Surfaces!["squares"].Y==140,"coordinator attaches to a target box");Check(coord.BoxInShared("main","rail")==new Rect(896,100,4,600),"coordinator shared box translation");var coordCycle=new SurfaceCoordinator();coordCycle.AddSurface("a",new(0,0,10,10));coordCycle.AddSurface("b",new(0,0,10,10));coordCycle.Attach("a",BoxEdge.Left,"b",null,BoxEdge.Right);coordCycle.Attach("b",BoxEdge.Left,"a",null,BoxEdge.Right);var ccres=coordCycle.Resolve();Check(!ccres.Ok&&ccres.Cycle!.Count==2,"coordinator cycle reporting");
Console.WriteLine("Surface coordinator checks passed");
var mid=LayoutInterpolation.Between(new Dictionary<string,Rect>{{"drawer",new(0,-90,200,100)}},new Dictionary<string,Rect>{{"drawer",new(0,0,200,100)}},0.5);Check(mid["drawer"]==new Rect(0,-45,200,100),"interpolation midpoint");var appear=LayoutInterpolation.Between(new Dictionary<string,Rect>(),new Dictionary<string,Rect>{{"x",new(1,2,3,4)}},0.0);Check(appear.Count==0,"interpolation entering box hidden at t=0");var counting=new CountingSurface();var cadapter=new ViewportAdapter<string>(counting);cadapter.Register("text","label");cadapter.Apply(hr);var firstSets=counting.ElementSets;cadapter.Apply(hr);Check(counting.ElementSets==firstSets,"adapter diffing skips unchanged elements");host.MarkDirty();var hr2=host.Layout(new(100,null));cadapter.Apply(hr2);Check(counting.ElementSets==firstSets,"adapter diffing survives identical relayout");Check(cadapter.TryGetBox("text",out var tbox)&&tbox.Height==40&&cadapter.BoxOf("missing") is null,"adapter box accessor");var slideLine=new Guideline(Axis.Horizontal,new GuidelineSpec(GuidelineUnit.Points,0),growable:true);var animator=new GuidelineAnimator(slideLine);Check(animator.Start(100,1.0),"animator starts on a growable line");animator.Step(0.5);Check(Math.Abs(animator.CurrentShift-50)<1e-9,"animator halfway");Check(!animator.Step(0.6)&&Math.Abs(animator.CurrentShift-100)<1e-9,"animator completes at target");var fractionLine=new Guideline(Axis.Vertical,new GuidelineSpec(GuidelineUnit.Fraction,0.5),growable:true);var fanim=new GuidelineAnimator(fractionLine);fanim.Start(10,1.0);Check(!fanim.Step(0.5)&&fanim.CurrentShift==0,"animator refuses fraction line");
Console.WriteLine("Animation checks passed");
Check(LayoutRegions.RoleOf("caption.close",out var cname)==RegionRole.CaptionButton&&cname=="close","region caption role");Check(LayoutRegions.RoleOf("plain",out _)==RegionRole.None,"region none role");var regionBoxes=new Dictionary<string,Rect>{{"drag.titlebar",new(0,0,800,32)},{"caption.close",new(752,0,48,32)},{"resize.e",new(796,0,4,600)},{"canvas",new(0,32,800,568)}};var rhit=LayoutRegions.HitTest(regionBoxes,new Point(770,10));Check(rhit is not null&&rhit.Id=="caption.close","region hit prefers later caption button");var rhit2=LayoutRegions.HitTest(regionBoxes,new Point(400,10));Check(rhit2 is not null&&rhit2.Role==RegionRole.Drag,"region hit drag");Check(LayoutRegions.HitTest(regionBoxes,new Point(400,300)) is null,"region hit none on canvas");Check(LayoutRegions.FromBoxes(regionBoxes).Count==3,"region extraction count");
Console.WriteLine("Region checks passed");
var panel=new LayoutHost((a,m)=>new(new(50,20),new(0,0,50,20),Boxes:new Dictionary<string,Rect>{{"panel.body",new(0,0,50,20)}}));var drawerHome=new LayoutHost((a,m)=>new(new(200,100),new(0,0,200,100)));drawerHome.AddHost("panel",panel);var windowHome=new LayoutHost((a,m)=>new(new(300,100),new(0,0,300,100)));Check(panel.Parent==drawerHome&&drawerHome.HasChild("panel"),"host ownership before move");panel.MoveTo(windowHome,"panel");Check(panel.Parent==windowHome&&!drawerHome.HasChild("panel")&&windowHome.HasChild("panel"),"host re-parented");Check(windowHome.Layout(new(300,null)).Ok,"moved host lays out under new parent");Check(panel.Detach()&&panel.Parent is null,"host detach clears parent");Check(!drawerHome.Remove("missing"),"remove missing child is false");
Console.WriteLine("Host detach checks passed");
var bp=new BreakpointSet().Add("compact",maxWidth:660).Add("full");Check(bp.Select(new AvailableSize(624,null))=="compact"&&bp.Select(new AvailableSize(900,null))=="full"&&bp.Select(new AvailableSize(null,null))=="full","breakpoint selection by own width");var kbScaffolds=new Dictionary<string,Scaffold>{{"compact",Scaffold.InsetFrame("kb-compact",2)},{"full",Scaffold.InsetFrame("kb-full",8)}};Check(bp.ScaffoldFor(new AvailableSize(600,null),kbScaffolds)!.Name=="kb-compact","breakpoint scaffold swap");var auto=new AutomationRegistry().Describe("drawer","panel","Ink Settings").Describe("caption.close","button","Close");var descriptors=auto.Build(new Dictionary<string,Rect>{{"drawer",new(0,-110,200,100)},{"caption.close",new(752,0,48,32)}},new Rect(0,0,800,600));Check(descriptors.Count==2&&descriptors[0].Offscreen&&!descriptors[1].Offscreen&&descriptors[1].Name=="Close","automation descriptors with parked drawer offscreen");
Console.WriteLine("Breakpoint and automation checks passed");

var cssText=CssStylesheetParser.Parse("/* c */ div, .x { color: red; margin: 0 } @media (max-width: 100px) { div { color: blue } } p { not-a-declaration } span { color: green } div:hover { color: pink }");Check(cssText.Rules.Count==5&&cssText.Rules[0].Declarations.Count==2&&cssText.Rules.Any(r=>r.Media is not null),"css text parse rules and selector lists");Check(cssText.Diagnostics.Count==1,"css text parse diagnostics");var originDoc=new BrowserDocument();var originDiv=originDoc.CreateElement("div");originDoc.Insert(originDoc.DocumentNode,originDiv);var uaSheet=new CssStylesheet{Origin=CssOrigin.UserAgent}.Add("div","color: red");var authorSheet=CssStylesheetParser.Parse("div { color: blue }");Check(Cascade.Compute(originDoc,[uaSheet,authorSheet])[originDiv.Id].Get("color")=="blue","author origin beats UA at equal specificity");var uaImportant=new CssStylesheet{Origin=CssOrigin.UserAgent}.Add("div","color: red !important");var authorImportant=CssStylesheetParser.Parse("div { color: blue !important }");Check(Cascade.Compute(originDoc,[uaImportant,authorImportant])[originDiv.Id].Get("color")=="red","UA important beats author important");var sheetOrder1=CssStylesheetParser.Parse("div { color: red }");var sheetOrder2=CssStylesheetParser.Parse("div { color: blue }");Check(Cascade.Compute(originDoc,[sheetOrder1,sheetOrder2])[originDiv.Id].Get("color")=="blue","later stylesheet wins at equal specificity");
var mediaSheet=CssStylesheetParser.Parse("div { color: red } @media (max-width: 500px) { div { color: blue } } @media screen and (min-width: 900px) { div { font-size: 30px } } @media print { div { color: green } }");var mediaDoc=new BrowserDocument();var mediaDiv=mediaDoc.CreateElement("div");mediaDoc.Insert(mediaDoc.DocumentNode,mediaDiv);Check(Cascade.Compute(mediaDoc,[mediaSheet],new CssMediaContext(400,600))[mediaDiv.Id].Get("color")=="blue","media max-width applies");var wideMedia=Cascade.Compute(mediaDoc,[mediaSheet],new CssMediaContext(1000,600));Check(wideMedia[mediaDiv.Id].Get("color")=="red"&&wideMedia[mediaDiv.Id].Get("font-size")=="30px","media min-width and screen type apply print excluded");
var layerDoc=new BrowserDocument();var layerDiv=layerDoc.CreateElement("div");layerDoc.Insert(layerDoc.DocumentNode,layerDiv);layerDoc.SetAttribute(layerDiv,"id","x");layerDoc.SetAttribute(layerDiv,"class","hidden");
var layerSheet1=CssStylesheetParser.Parse("@layer utilities { .hidden { display: none } }");Check(Cascade.Compute(layerDoc,[layerSheet1])[layerDiv.Id].Get("display")=="none","layer: a rule inside @layer applies");
var layerSheet2=CssStylesheetParser.Parse("@layer u { #x { color: red } } div { color: blue }");Check(Cascade.Compute(layerDoc,[layerSheet2])[layerDiv.Id].Get("color")=="blue","layer: unlayered beats layered regardless of specificity");
var layerSheet3=CssStylesheetParser.Parse("@layer a { div { color: red } } @layer b { div { color: blue } }");Check(Cascade.Compute(layerDoc,[layerSheet3])[layerDiv.Id].Get("color")=="blue","layer: a later layer beats an earlier one");
var layerSheet4=CssStylesheetParser.Parse("@layer b, a; @layer a { div { color: red } } @layer b { div { color: blue } }");Check(Cascade.Compute(layerDoc,[layerSheet4])[layerDiv.Id].Get("color")=="red","layer: an @layer statement fixes the order before the blocks");
var layerSheet5=CssStylesheetParser.Parse("@layer a { div { color: red !important } } @layer b { div { color: blue !important } } div { color: green !important }");Check(Cascade.Compute(layerDoc,[layerSheet5])[layerDiv.Id].Get("color")=="red","layer: !important reverses layer order and layered important beats unlayered important");
var layerSheet6=CssStylesheetParser.Parse("@layer outer { @layer inner { div { color: red } } } @layer outer { div { color: blue } }");Check(Cascade.Compute(layerDoc,[layerSheet6])[layerDiv.Id].Get("color")=="red","layer: a nested layer orders after its parent layer's own rules");
var mediaSheet2=CssStylesheetParser.Parse("@media only screen and (min-width: 900px) { div { font-size: 30px } } @media not screen and (max-width: 500px) { div { color: purple } }");Check(Cascade.Compute(mediaDoc,[mediaSheet2],new CssMediaContext(1000,600))[mediaDiv.Id].Get("font-size")=="30px","media: 'only' is a no-op modifier and the query applies");Check(Cascade.Compute(mediaDoc,[mediaSheet2],new CssMediaContext(1000,600))[mediaDiv.Id].Get("color")=="purple","media: 'not' negates - a wide viewport fails the inner query so the negation applies");Check(Cascade.Compute(mediaDoc,[mediaSheet2],new CssMediaContext(400,600))[mediaDiv.Id].Get("color") is null,"media: 'not' negates - a narrow viewport satisfies the inner query so the rule stays off");
var flexClamp=FlexFormatting.ResolveMain([new FlexItem("a",100,0,1,595,391.626)],800,false,0);Check(flexClamp.Placements[0].MainSize==595,"flex: a min greater than the max wins instead of throwing");
var leafDoc=new BrowserDocument();var leafRoot=leafDoc.CreateElement("div");leafDoc.Insert(leafDoc.DocumentNode,leafRoot);var leafCanvas=leafDoc.CreateElement("canvas");leafDoc.Insert(leafRoot,leafCanvas);var leafStyles=Cascade.Compute(leafDoc,CssStylesheet.CreateUserAgent());var leafLayout=DocumentLayout.Layout(BoxGeneration.Generate(leafDoc,leafStyles,new TestImages()),leafStyles,800,new FixedMeasurer());Check(leafLayout.Fragments.First(f=>f.SourceNodeId==leafCanvas.Id).BorderBox==new Rect(0,0,300,150),"canvas: a canvas is a replaced leaf at the default 300x150 object size");
var leafDoc2=new BrowserDocument();var leafRoot2=leafDoc2.CreateElement("div");leafDoc2.Insert(leafDoc2.DocumentNode,leafRoot2);var leafFrame=leafDoc2.CreateElement("iframe");leafDoc2.SetAttribute(leafFrame,"width","200");leafDoc2.SetAttribute(leafFrame,"height","80");leafDoc2.Insert(leafRoot2,leafFrame);var leafStyles2=Cascade.Compute(leafDoc2,CssStylesheet.CreateUserAgent());var leafLayout2=DocumentLayout.Layout(BoxGeneration.Generate(leafDoc2,leafStyles2,new TestImages()),leafStyles2,800,new FixedMeasurer());Check(leafLayout2.Fragments.First(f=>f.SourceNodeId==leafFrame.Id).BorderBox==new Rect(0,0,204,84),"iframe: an iframe is a replaced leaf sized by its attributes plus the UA default border (Chrome-measured, section 264)");var imgDoc=new BrowserDocument();var imgRoot=imgDoc.CreateElement("div");imgDoc.Insert(imgDoc.DocumentNode,imgRoot);var imgEl=imgDoc.CreateElement("img");imgDoc.Insert(imgRoot,imgEl);var imgStyles=Cascade.Compute(imgDoc,CssStylesheet.CreateUserAgent());var imgLayout=DocumentLayout.Layout(BoxGeneration.Generate(imgDoc,imgStyles,new TestImages()),imgStyles,800,new FixedMeasurer());Check(imgLayout.Fragments.First(f=>f.SourceNodeId==imgEl.Id).BorderBox==new Rect(0,0,200,100),"image intrinsic size");var imgDoc2=new BrowserDocument();var imgRoot2=imgDoc2.CreateElement("div");imgDoc2.Insert(imgDoc2.DocumentNode,imgRoot2);var imgEl2=imgDoc2.CreateElement("img");imgDoc2.Insert(imgRoot2,imgEl2);imgDoc2.SetAttribute(imgEl2,"style","width: 100px");var imgStyles2=Cascade.Compute(imgDoc2,CssStylesheet.CreateUserAgent());var imgLayout2=DocumentLayout.Layout(BoxGeneration.Generate(imgDoc2,imgStyles2,new TestImages()),imgStyles2,800,new FixedMeasurer());Check(imgLayout2.Fragments.First(f=>f.SourceNodeId==imgEl2.Id).BorderBox==new Rect(0,0,100,50),"image css width scales height by ratio");

var pseudoDoc=new BrowserDocument();var pHtml=pseudoDoc.CreateElement("html");pseudoDoc.Insert(pseudoDoc.DocumentNode,pHtml);var pBody=pseudoDoc.CreateElement("body");pseudoDoc.Insert(pHtml,pBody);var pUl=pseudoDoc.CreateElement("ul");pseudoDoc.Insert(pBody,pUl);var pLis=new List<BrowserDocument.Node>();for(int k=0;k<4;k++){var li=pseudoDoc.CreateElement("li");pseudoDoc.Insert(pUl,li);pLis.Add(li);}pseudoDoc.SetAttribute(pLis[0],"class","a");pseudoDoc.SetAttribute(pLis[1],"class","b");var pEmpty=pseudoDoc.CreateElement("p");pseudoDoc.Insert(pBody,pEmpty);var pLink=pseudoDoc.CreateElement("a");pseudoDoc.Insert(pBody,pLink);pseudoDoc.SetAttribute(pLink,"href","/x");var pCheck=pseudoDoc.CreateElement("input");pseudoDoc.Insert(pBody,pCheck);pseudoDoc.SetAttribute(pCheck,"type","checkbox");pseudoDoc.SetAttribute(pCheck,"checked","");var pDis=pseudoDoc.CreateElement("input");pseudoDoc.Insert(pBody,pDis);pseudoDoc.SetAttribute(pDis,"disabled","");var pSpan=pseudoDoc.CreateElement("span");pseudoDoc.Insert(pLis[2],pSpan);
int Q(string s)=>BrowserSelector.Parse(s).QueryAll(pseudoDoc,pseudoDoc.DocumentNode).Count;
Check(Q(":root")==1&&Q("li:first-child")==1&&Q("li:last-child")==1&&Q("li:only-child")==0,"structural child pseudo-classes");
Check(Q("li:nth-child(2n)")==2&&Q("li:nth-child(odd)")==2&&Q("li:nth-child(-n+2)")==2&&Q("li:nth-child(3)")==1&&Q("li:nth-last-child(1)")==1,"nth-child an+b matching");
Check(Q("li:first-of-type")==1&&Q("span:first-of-type")==1&&Q("span:only-of-type")==1&&Q("p:empty")==1,"of-type and empty pseudo-classes");
Check(Q("li:not(.a)")==3&&Q("li:is(.a, .b)")==2&&Q("li:where(.a)")==1&&Q("ul > li:nth-child(2)")==1,"not is where combinators");
Check(BrowserSelector.Parse(":where(.a)").Specificity==new SelectorSpecificity(0,0,0)&&BrowserSelector.Parse(":not(#x)").Specificity==new SelectorSpecificity(1,0,0)&&BrowserSelector.Parse("li:first-child").Specificity==new SelectorSpecificity(0,1,1),"pseudo-class specificity rules");
Check(Q("li:hover")==0&&Q("a::before")==0&&Q("a:before")==0,"dynamic selectors without interaction state, and pseudo-elements, parse but never match");
Check(Q("a:link")==1&&Q(":any-link")==1&&Q("input:checked")==1&&Q("input:disabled")==1&&Q("input:enabled")==1&&Q("input:read-only")==1,"document state pseudo-classes");
bool nthOfRejected=false;try{BrowserSelector.Parse("li:nth-child(2 of .a)");}catch(FormatException){nthOfRejected=true;}Check(nthOfRejected,"nth of clause rejected");
Check(Q("li:has(span)")==1&&Q("li:has(> span)")==1&&Q("ul:has(> li.b)")==1&&Q("ul:has(li span)")==1,":has descendant and child anchors");
Check(Q("body:has(> ul)")==1&&Q("body:has(> span)")==0&&Q("li.a:has(+ li.b)")==1&&Q("li.a:has(~ li)")==1&&Q("li:has(+ span)")==0,":has sibling anchors and strict child semantics");
Check(BrowserSelector.Parse(":has(#x)").Specificity==new SelectorSpecificity(1,0,0),":has specificity is its most specific argument");
Check(Cascade.Compute(pseudoDoc,[CssStylesheetParser.Parse("ul:has(> li.b) { color: red }")])[pUl.Id].Get("color")=="red",":has rule applies in the cascade");
var genDoc=new BrowserDocument();var genDiv=genDoc.CreateElement("div");genDoc.Insert(genDoc.DocumentNode,genDiv);genDoc.SetAttribute(genDiv,"class","note");genDoc.SetAttribute(genDiv,"data-x","!");genDoc.Insert(genDiv,genDoc.CreateText("aa"));
var genSheet=CssStylesheetParser.Parse(".note::before { content: \"bb \"; color: red } .note::after { content: attr(data-x) } .note::marker { content: \"zz\" }");
var (genStyles,genPseudos)=Cascade.ComputeWithPseudos(genDoc,[CssStylesheet.CreateUserAgent(),genSheet],CssMediaContext.Default);
Check(genPseudos.TryGetValue(genDiv.Id+"::before",out var genBefore)&&genBefore.Get("content")=="\"bb \""&&genBefore.Get("color")=="red","::before style computes against the origin element");
Check(genPseudos.ContainsKey(genDiv.Id+"::after")&&!genPseudos.ContainsKey(genDiv.Id+"::marker"),"::after computes; a pseudo with no box generation path still reports its style");
var genBoxes=BoxGeneration.Generate(genDoc,genStyles,null,null,genPseudos);var genLayout=DocumentLayout.Layout(genBoxes,genStyles.Concat(genPseudos).ToDictionary(kv=>kv.Key,kv=>kv.Value),800,new FixedMeasurer());
var genBb=genLayout.Fragments.FirstOrDefault(f=>f.Text=="bb");var genAa=genLayout.Fragments.FirstOrDefault(f=>f.Text=="aa");var genBang=genLayout.Fragments.FirstOrDefault(f=>f.Text=="!");
Check(genBb is not null&&genBb.SourceNodeId==genDiv.Id+"::before"&&genAa is not null&&genBb.BorderBox.X<genAa.BorderBox.X,"::before content lays out before the element's text");
Check(genBang is not null&&genBang.BorderBox.X>genAa.BorderBox.X,"::after content lays out after, attr() resolved");
var genSheet2=CssStylesheetParser.Parse(".note::before { content: none }");
var (_,genPseudos2)=Cascade.ComputeWithPseudos(genDoc,[genSheet2],CssMediaContext.Default);
var genLayout2=DocumentLayout.Layout(BoxGeneration.Generate(genDoc,genStyles,null,null,genPseudos2),genStyles,800,new FixedMeasurer());
Check(!genLayout2.Fragments.Any(f=>f.SourceNodeId==genDiv.Id+"::before"),"content: none generates no pseudo box");
var valDoc=new BrowserDocument();var valForm=valDoc.CreateElement("form");valDoc.Insert(valDoc.DocumentNode,valForm);
BrowserDocument.Node ValInput(string attrs){var n=valDoc.CreateElement("input");foreach(var pair in attrs.Split(' ',StringSplitOptions.RemoveEmptyEntries)){var kv=pair.Split('=',2);valDoc.SetAttribute(n,kv[0],kv.Length>1?kv[1]:"");}valDoc.Insert(valForm,n);return n;}
var vReq=ValInput("required");var vOk=ValInput("required value=ok");var vMail=ValInput("type=email value=bad");var vNum=ValInput("type=number min=1 max=10 value=5");var vOver=ValInput("type=number min=1 max=10 value=50");var vHid=ValInput("type=hidden required");
bool VQ(string s,BrowserDocument.Node n)=>BrowserSelector.Parse(s).Matches(valDoc,valDoc.DocumentNode,n);
Check(VQ(":invalid",vReq)&&VQ(":valid",vOk)&&VQ(":invalid",vMail),"validity from required and type constraints");
Check(VQ(":valid",vNum)&&VQ(":in-range",vNum)&&VQ(":invalid",vOver)&&VQ(":out-of-range",vOver),"range validity and in-range/out-of-range");
Check(!VQ(":valid",vHid)&&!VQ(":invalid",vHid)&&!VQ(":valid",valForm)&&!VQ(":invalid",valForm),"barred and non-candidate elements match neither valid nor invalid");
Check(Cascade.Compute(originDoc,[cssText])[originDiv.Id].Get("color")=="red","hover rule parses but never applies");

// Dynamic pseudo-classes match against the interaction state the
// host supplies: :hover/:active cover the pointed-at element and
// its ancestors, :focus is the focused element, :focus-within its
// ancestors, :target the URL fragment's element.
var dynDoc=new BrowserDocument();var dynWrap=dynDoc.CreateElement("div");dynDoc.Insert(dynDoc.DocumentNode,dynWrap);var dynLink=dynDoc.CreateElement("a");dynDoc.Insert(dynWrap,dynLink);dynDoc.SetAttribute(dynLink,"href","/x");var dynInner=dynDoc.CreateElement("span");dynDoc.Insert(dynLink,dynInner);var dynForm=dynDoc.CreateElement("form");dynDoc.Insert(dynDoc.DocumentNode,dynForm);var dynInput=dynDoc.CreateElement("input");dynDoc.Insert(dynForm,dynInput);dynDoc.SetAttribute(dynInput,"id","field");
bool DQ(string sel,BrowserDocument.Node n,InteractionState? st)=>BrowserSelector.Parse(sel).Matches(dynDoc,dynDoc.DocumentNode,n,st);
var dynHover=new InteractionState(HoveredNodeId:dynInner.Id);
Check(DQ(":hover",dynInner,dynHover)&&DQ(":hover",dynLink,dynHover)&&DQ(":hover",dynWrap,dynHover)&&!DQ(":hover",dynInput,dynHover),":hover matches the hovered element and its ancestors");
Check(!DQ(":hover",dynInner,null)&&!DQ(":hover",dynInner,InteractionState.None),":hover never matches without interaction state");
var dynFocus=new InteractionState(FocusedNodeId:dynInput.Id);
Check(DQ(":focus",dynInput,dynFocus)&&DQ(":focus-visible",dynInput,dynFocus)&&!DQ(":focus",dynLink,dynFocus),":focus and :focus-visible match the focused element");
Check(DQ(":focus-within",dynForm,dynFocus)&&DQ(":focus-within",dynInput,dynFocus)&&!DQ(":focus-within",dynWrap,dynFocus),":focus-within matches the focused element and its ancestors");
Check(DQ(":target",dynInput,new InteractionState(FragmentId:"field"))&&!DQ(":target",dynLink,new InteractionState(FragmentId:"field")),":target matches the fragment's element");
var dynSheet=CssStylesheetParser.Parse("a:hover { color: pink } input:focus { color: teal } form:focus-within { color: olive }");
var dynState=new InteractionState(HoveredNodeId:dynLink.Id,FocusedNodeId:dynInput.Id);
var dynStyles=Cascade.Compute(dynDoc,[dynSheet],CssMediaContext.Default,null,dynState);
Check(dynStyles[dynLink.Id].Get("color")=="pink"&&dynStyles[dynInput.Id].Get("color")=="teal"&&dynStyles[dynForm.Id].Get("color")=="olive","the cascade applies :hover, :focus and :focus-within rules from interaction state");
Check(Cascade.Compute(dynDoc,[dynSheet])[dynLink.Id].Get("color") is null,"the same rules stay inert without interaction state");
Console.WriteLine("Pseudo-class selector checks passed");

var varDoc=new BrowserDocument();var varRoot=varDoc.CreateElement("div");varDoc.Insert(varDoc.DocumentNode,varRoot);varDoc.SetAttribute(varRoot,"id","v");var varChild=varDoc.CreateElement("span");varDoc.Insert(varRoot,varChild);
var varSheet=CssStylesheetParser.Parse("#v { --brand: #123456; --gap: 7px; color: var(--brand) } span { color: var(--brand); margin-top: var(--gap); background-color: var(--missing, red); border-color: var(--missing2) }");
var varComputed=Cascade.Compute(varDoc,[varSheet]);
Check(varComputed[varRoot.Id].Get("color")=="#123456","var resolves from own custom property");
Check(varComputed[varChild.Id].Get("color")=="#123456"&&varComputed[varChild.Id].Get("margin-top")=="7px","var resolves inherited custom properties");
Check(varComputed[varChild.Id].Get("background-color")=="red","var fallback used when undefined");
Check(varComputed[varChild.Id].Get("border-color") is null,"var undefined without fallback unsets the property");
var varSheet2=CssStylesheetParser.Parse("#v { --a: var(--b); --b: var(--a); --c: var(--d); --d: 3px; --Brand: blue; width: var(--a); height: var(--c) } span { color: var(--brand, green) }");
var varComputed2=Cascade.Compute(varDoc,[varSheet2]);
Check(varComputed2[varRoot.Id].Get("width") is null,"var cycle invalidates the declaration");
Check(varComputed2[varRoot.Id].Get("height")=="3px","var chain through custom properties");
Check(varComputed2[varChild.Id].Get("color")=="green","custom property names are case-sensitive");
var varInline=varDoc.CreateElement("em");varDoc.Insert(varRoot,varInline);varDoc.SetAttribute(varInline,"style","--x: 9px; width: var(--x)");
Check(Cascade.Compute(varDoc,[varSheet])[varInline.Id].Get("width")=="9px","var in inline style with inline custom property");
var varSheet3=CssStylesheetParser.Parse("#v { --f: italic bold 20px/2 serif; --b: 2px dashed red; --bg: url(x.png) blue; font: var(--f); border: var(--b); background: var(--bg) }");
var varComputed3=Cascade.Compute(varDoc,[varSheet3]);
Check(varComputed3[varRoot.Id].Get("font-size")=="20px"&&varComputed3[varRoot.Id].Get("font-weight")=="bold"&&varComputed3[varRoot.Id].Get("font-style")=="italic"&&varComputed3[varRoot.Id].Get("font-family")=="serif","var in the font shorthand expands after substitution");
Check(varComputed3[varRoot.Id].Get("line-height")=="2","var font shorthand line-height component survives (a number inherits as a number)");
Check(varComputed3[varRoot.Id].Get("border-width")=="2px"&&varComputed3[varRoot.Id].Get("border-style")=="dashed"&&varComputed3[varRoot.Id].Get("border-color")=="red","var in the border shorthand expands after substitution");
Check(varComputed3[varRoot.Id].Get("background-color")=="blue","var in the background shorthand carries its color");
var varSheet4=CssStylesheetParser.Parse("#v { --w: bold; font: var(--w) 18px serif } span { font: var(--nope) }");
var varComputed4=Cascade.Compute(varDoc,[varSheet4]);
Check(varComputed4[varRoot.Id].Get("font-size")=="18px"&&varComputed4[varRoot.Id].Get("font-weight")=="bold","var as one component of a shorthand value");
Check(varComputed4[varChild.Id].Get("font-size")=="18px","undefined var in a shorthand unsets its longhands (inherited value stands)");
var varSheet5=CssStylesheetParser.Parse("#v { --f: 20px serif; font: var(--f); font-size: 9px }");
Check(Cascade.Compute(varDoc,[varSheet5])[varRoot.Id].Get("font-size")=="9px","a later longhand beats the var shorthand's component");
var varSheet6=CssStylesheetParser.Parse("#v { --f: 20px serif; font-size: 9px; font: var(--f) }");
Check(Cascade.Compute(varDoc,[varSheet6])[varRoot.Id].Get("font-size")=="20px","a later var shorthand beats an earlier longhand");
var varSheet7=CssStylesheetParser.Parse("div { margin-bottom: 10px } #v { --gap: 6px; margin: var(--gap) 0 }");
Check(Cascade.Compute(varDoc,[varSheet7])[varRoot.Id].Get("margin-bottom")=="6px","var margin shorthand expands into longhands at its cascade position");
var varSheet8=CssStylesheetParser.Parse("#v { margin-bottom: 10px } div { --gap: 6px; margin: var(--gap) 0 }");
Check(Cascade.Compute(varDoc,[varSheet8])[varRoot.Id].Get("margin-bottom")=="10px","a stronger longhand beats a weaker var shorthand's component");
var varSheet9=CssStylesheetParser.Parse("div { margin-bottom: 10px } #v { margin: 6px 0 }");
Check(Cascade.Compute(varDoc,[varSheet9])[varRoot.Id].Get("margin-bottom")=="6px","a literal margin shorthand also expands into longhands");
Console.WriteLine("CSS var() checks passed");

// --- Google homepage repro checks (2026-12-01): the divergences the
// same-document box comparison against Chrome for Testing measured ---
var ptCtx=new CssLengthContext(16,16,null,800,600);
Check(Math.Abs((CssLength.Parse("10pt").Resolve(ptCtx)??-1)-40.0/3)<0.01,"pt unit resolves at 4/3 px per point");
Check(Math.Abs((CssLength.Parse("1pc").Resolve(ptCtx)??-1)-16)<0.01,"pc unit resolves at 12pt");
var calcCtx=new CssLengthContext(16,16,200,800,600);
Check(CssCalc.Parse("calc(100% - 10px)").ResolveLength(calcCtx)==190&&CssCalc.Parse("calc(1em + 4px)").ResolveLength(calcCtx)==20&&CssCalc.Parse("calc(2 * 10px)").ResolveLength(calcCtx)==20&&CssCalc.Parse("calc(10px * 2 + 5%)").ResolveLength(calcCtx)==30&&CssCalc.Parse("calc((10px + 5px) * 2)").ResolveLength(calcCtx)==30&&CssCalc.Parse("calc(calc(10px) + 5px)").ResolveLength(calcCtx)==15&&CssCalc.Parse("calc(100px / 4)").ResolveLength(calcCtx)==25,"calc arithmetic: mixed units, precedence, nesting");
Check(CssCalc.Parse("calc(3 * 4)").IsNumber&&CssCalc.Parse("calc(3 * 4)").Number==12&&CssCalc.Parse("calc(0)").ResolveLength(calcCtx)==0&&CssCalc.Parse("calc(5)").ResolveLength(calcCtx) is null,"calc number typing: a pure number is not a length (zero excepted)");
Check(CssCalc.Parse("calc(50% + 10px)").ResolveLength(new(16,16,null,800,600)) is null&&CssCalc.Parse("10px").ResolveLength(calcCtx)==10&&CssCalc.Parse("50%").ResolveLength(calcCtx)==100,"calc percent needs a base; plain values route through");
Check(!CssCalc.TryParse("calc(10px + 5)",out _ )&&!CssCalc.TryParse("calc(10px * 2px)",out _ )&&!CssCalc.TryParse("calc(10px / 0)",out _ )&&!CssCalc.TryParse("calc(10px / (5 - 5))",out _ )&&!CssCalc.TryParse("calc(100% -10px)",out _ )&&!CssCalc.TryParse("calc(10px + )",out _ )&&!CssCalc.TryParse("calc()",out _ ),"calc invalid forms rejected: type mixing, length*length, zero divisors, attached-sign operands, dangling operator");
var ibDoc=new BrowserDocument();var ibRoot=ibDoc.CreateElement("div");ibDoc.Insert(ibDoc.DocumentNode,ibRoot);ibDoc.SetAttribute(ibRoot,"style","width: 400px");
var ibA=ibDoc.CreateElement("span");ibDoc.SetAttribute(ibA,"style","display: inline-block");ibDoc.Insert(ibRoot,ibA);ibDoc.Insert(ibA,ibDoc.CreateText("hello"));
var ibB=ibDoc.CreateElement("span");ibDoc.SetAttribute(ibB,"style","display: inline-block");ibDoc.Insert(ibRoot,ibB);ibDoc.Insert(ibB,ibDoc.CreateText("world!"));
var ibStyles=Cascade.Compute(ibDoc,CssStylesheet.CreateUserAgent());var ibLayout=DocumentLayout.Layout(BoxGeneration.Generate(ibDoc,ibStyles),ibStyles,800,new FixedMeasurer());
var ibFA=ibLayout.Fragments.First(f=>f.SourceNodeId==ibA.Id);var ibFB=ibLayout.Fragments.First(f=>f.SourceNodeId==ibB.Id);
Check(Math.Abs(ibFA.BorderBox.Width-40)<0.01&&Math.Abs(ibFB.BorderBox.Width-48)<0.01,"inline-block with width auto shrink-wraps its content (w="+ibFA.BorderBox.Width+"/"+ibFB.BorderBox.Width+")");
Check(Math.Abs(ibFA.BorderBox.Y-ibFB.BorderBox.Y)<0.01&&Math.Abs(ibFB.BorderBox.X-40)<0.01,"inline-blocks pack onto one line side by side");
var eoDoc=new BrowserDocument();var eoRoot=eoDoc.CreateElement("div");eoDoc.Insert(eoDoc.DocumentNode,eoRoot);eoDoc.SetAttribute(eoRoot,"style","width: 400px");
var eoA=eoDoc.CreateElement("a");eoDoc.Insert(eoRoot,eoA);eoDoc.Insert(eoA,eoDoc.CreateText("One"));
var eoB=eoDoc.CreateElement("a");eoDoc.Insert(eoRoot,eoB);eoDoc.Insert(eoB,eoDoc.CreateText("Two"));
var eoC=eoDoc.CreateElement("a");eoDoc.Insert(eoRoot,eoC);eoDoc.Insert(eoC,eoDoc.CreateText("Three"));
var eoStyles=Cascade.Compute(eoDoc,CssStylesheet.CreateUserAgent());var eoLayout=DocumentLayout.Layout(BoxGeneration.Generate(eoDoc,eoStyles),eoStyles,800,new FixedMeasurer());
var eoFA=eoLayout.Fragments.First(f=>f.SourceNodeId==eoA.Id);var eoFB=eoLayout.Fragments.First(f=>f.SourceNodeId==eoB.Id);var eoFC=eoLayout.Fragments.First(f=>f.SourceNodeId==eoC.Id);
Check(Math.Abs(eoFA.BorderBox.Width-24)<0.01&&Math.Abs(eoFB.BorderBox.Width-24)<0.01&&Math.Abs(eoFC.BorderBox.Width-40)<0.01,"element-only inline run: unions hug their text (w="+eoFA.BorderBox.Width+"/"+eoFB.BorderBox.Width+"/"+eoFC.BorderBox.Width+")");
Check(Math.Abs(eoFA.BorderBox.Y-eoFB.BorderBox.Y)<0.01&&Math.Abs(eoFB.BorderBox.Y-eoFC.BorderBox.Y)<0.01&&Math.Abs(eoFB.BorderBox.X-24)<0.01&&Math.Abs(eoFC.BorderBox.X-48)<0.01,"element-only inline run packs its elements on one line");
var gbrDoc=new BrowserDocument();var gbrRoot=gbrDoc.CreateElement("div");gbrDoc.Insert(gbrDoc.DocumentNode,gbrRoot);gbrDoc.Insert(gbrRoot,gbrDoc.CreateText("aa"));gbrDoc.Insert(gbrRoot,gbrDoc.CreateElement("br"));gbrDoc.Insert(gbrRoot,gbrDoc.CreateElement("br"));gbrDoc.Insert(gbrRoot,gbrDoc.CreateText("bb"));
var gbrStyles=Cascade.Compute(gbrDoc,CssStylesheet.CreateUserAgent());var gbrLayout=DocumentLayout.Layout(BoxGeneration.Generate(gbrDoc,gbrStyles),gbrStyles,800,new FixedMeasurer());
var gbrAa=gbrLayout.Fragments.First(f=>f.Text=="aa");var gbrBb=gbrLayout.Fragments.First(f=>f.Text=="bb");
Check(Math.Abs(gbrBb.BorderBox.Y-gbrAa.BorderBox.Y-38.4)<0.01,"a br-ended empty line takes the strut height (dy="+(gbrBb.BorderBox.Y-gbrAa.BorderBox.Y)+")");
var brDoc2=new BrowserDocument();var brRoot2=brDoc2.CreateElement("div");brDoc2.Insert(brDoc2.DocumentNode,brRoot2);brDoc2.Insert(brRoot2,brDoc2.CreateElement("br"));
var brStyles2=Cascade.Compute(brDoc2,CssStylesheet.CreateUserAgent());var brLayout2=DocumentLayout.Layout(BoxGeneration.Generate(brDoc2,brStyles2),brStyles2,800,new FixedMeasurer());
Check(Math.Abs(brLayout2.Fragments[0].BorderBox.Height-19.2)<0.01,"a lone br gives its block one line of height (h="+brLayout2.Fragments[0].BorderBox.Height+")");
var brDoc3=new BrowserDocument();var brRoot3=brDoc3.CreateElement("div");brDoc3.Insert(brDoc3.DocumentNode,brRoot3);brDoc3.Insert(brRoot3,brDoc3.CreateText("aa"));brDoc3.Insert(brRoot3,brDoc3.CreateElement("br"));var brZero=brDoc3.CreateElement("br");brDoc3.SetAttribute(brZero,"style","line-height: 0");brDoc3.Insert(brRoot3,brZero);brDoc3.Insert(brRoot3,brDoc3.CreateText("bb"));
var brStyles3=Cascade.Compute(brDoc3,CssStylesheet.CreateUserAgent());var brLayout3=DocumentLayout.Layout(BoxGeneration.Generate(brDoc3,brStyles3),brStyles3,800,new FixedMeasurer());
var brAa3=brLayout3.Fragments.First(f=>f.Text=="aa");var brBb3=brLayout3.Fragments.First(f=>f.Text=="bb");
Check(Math.Abs(brBb3.BorderBox.Y-brAa3.BorderBox.Y-38.4)<0.01,"line-height: 0 on a br does not zero the empty line it ends: the block strut still sizes it (dy="+(brBb3.BorderBox.Y-brAa3.BorderBox.Y)+")");
var hintDoc=new BrowserDocument();var hintTable=hintDoc.CreateElement("table");hintDoc.Insert(hintDoc.DocumentNode,hintTable);hintDoc.SetAttribute(hintTable,"style","width: 400px");
var hintTr=hintDoc.CreateElement("tr");hintDoc.Insert(hintTable,hintTr);var hintTd=hintDoc.CreateElement("td");hintDoc.SetAttribute(hintTd,"align","center");hintDoc.Insert(hintTr,hintTd);hintDoc.Insert(hintTd,hintDoc.CreateText("aa"));
var hintStyles=Cascade.Compute(hintDoc,CssStylesheet.CreateUserAgent());var hintLayout=DocumentLayout.Layout(BoxGeneration.Generate(hintDoc,hintStyles),hintStyles,800,new FixedMeasurer());
Check(Math.Abs(hintLayout.Fragments.First(f=>f.Text=="aa").BorderBox.X-192)<0.01,"td align attribute hints text-align (x="+hintLayout.Fragments.First(f=>f.Text=="aa").BorderBox.X+")");
var hintDoc2=new BrowserDocument();var hintTable2=hintDoc2.CreateElement("table");hintDoc2.Insert(hintDoc2.DocumentNode,hintTable2);hintDoc2.SetAttribute(hintTable2,"style","width: 400px");
var hintTr2=hintDoc2.CreateElement("tr");hintDoc2.Insert(hintTable2,hintTr2);var hintTd1=hintDoc2.CreateElement("td");hintDoc2.SetAttribute(hintTd1,"width","25%");hintDoc2.Insert(hintTr2,hintTd1);hintDoc2.Insert(hintTd1,hintDoc2.CreateText("aaaa"));var hintTd2=hintDoc2.CreateElement("td");hintDoc2.Insert(hintTr2,hintTd2);hintDoc2.Insert(hintTd2,hintDoc2.CreateText("bb"));
var hintStyles2=Cascade.Compute(hintDoc2,CssStylesheet.CreateUserAgent());var hintLayout2=DocumentLayout.Layout(BoxGeneration.Generate(hintDoc2,hintStyles2),hintStyles2,800,new FixedMeasurer());
var hintF1=hintLayout2.Fragments.First(f=>f.SourceNodeId==hintTd1.Id);var hintF2=hintLayout2.Fragments.First(f=>f.SourceNodeId==hintTd2.Id);
Check(Math.Abs(hintF1.BorderBox.Width-99)<0.01&&Math.Abs(hintF1.BorderBox.X-2)<0.01&&Math.Abs(hintF2.BorderBox.X-hintF1.BorderBox.X-hintF1.BorderBox.Width-2)<0.01&&Math.Abs(hintF1.BorderBox.Width+hintF2.BorderBox.Width+6-400)<0.01,"td width attribute hints the column's desired width: the 25% column holds 25% of the columns area (99 of 396) and the other column takes the rest; UA border-spacing sits at the edges and between the cells (w="+hintF1.BorderBox.Width+"/"+hintF2.BorderBox.Width+")");
var cmDoc=new BrowserDocument();var cmTable=cmDoc.CreateElement("table");cmDoc.Insert(cmDoc.DocumentNode,cmTable);cmDoc.SetAttribute(cmTable,"style","width: 400px");
var cmTr=cmDoc.CreateElement("tr");cmDoc.Insert(cmTable,cmTr);var cmTd=cmDoc.CreateElement("td");cmDoc.Insert(cmTr,cmTd);var cmDiv=cmDoc.CreateElement("div");cmDoc.SetAttribute(cmDiv,"style","margin: 4px 0; height: 10px");cmDoc.Insert(cmTd,cmDiv);
var cmStyles=Cascade.Compute(cmDoc,CssStylesheet.CreateUserAgent());var cmLayout=DocumentLayout.Layout(BoxGeneration.Generate(cmDoc,cmStyles),cmStyles,800,new FixedMeasurer());
var cmTdF=cmLayout.Fragments.First(f=>f.SourceNodeId==cmTd.Id);var cmDivF=cmLayout.Fragments.First(f=>f.SourceNodeId==cmDiv.Id);
Check(Math.Abs(cmDivF.BorderBox.Y-cmTdF.BorderBox.Y-5)<0.01&&Math.Abs(cmTdF.BorderBox.Height-20)<0.01,"cell child margins stay inside the cell, inside the cell's UA 1px padding (td h="+cmTdF.BorderBox.Height+", div dy="+(cmDivF.BorderBox.Y-cmTdF.BorderBox.Y)+")");
var ibmDoc=new BrowserDocument();var ibmRoot=ibmDoc.CreateElement("div");ibmDoc.Insert(ibmDoc.DocumentNode,ibmRoot);var ibmSpan=ibmDoc.CreateElement("span");ibmDoc.SetAttribute(ibmSpan,"style","display: inline-block; margin: 4px 6px; width: 50px; height: 10px");ibmDoc.Insert(ibmRoot,ibmSpan);
var ibmStyles=Cascade.Compute(ibmDoc,CssStylesheet.CreateUserAgent());var ibmLayout=DocumentLayout.Layout(BoxGeneration.Generate(ibmDoc,ibmStyles),ibmStyles,800,new FixedMeasurer());
var ibmF=ibmLayout.Fragments.First(f=>f.SourceNodeId==ibmSpan.Id);
Check(Math.Abs(ibmLayout.Fragments[0].BorderBox.Height-20)<0.01&&ibmF.BorderBox==new Rect(6,6,50,10),"inline-block margins count in the line box; the element box stays the border box (root h="+ibmLayout.Fragments[0].BorderBox.Height+", span="+ibmF.BorderBox+")");
var bdDoc=new BrowserDocument();var bdRoot=bdDoc.CreateElement("div");bdDoc.Insert(bdDoc.DocumentNode,bdRoot);bdDoc.SetAttribute(bdRoot,"style","border: solid 1px; width: 100px; height: 10px");
var bdStyles=Cascade.Compute(bdDoc,CssStylesheet.CreateUserAgent());var bdLayout=DocumentLayout.Layout(BoxGeneration.Generate(bdDoc,bdStyles),bdStyles,800,new FixedMeasurer());
Check(bdLayout.Fragments[0].BorderBox==new Rect(0,0,102,12),"border shorthand sets the border width (box="+bdLayout.Fragments[0].BorderBox+")");
var blDoc=new BrowserDocument();var blRoot=blDoc.CreateElement("div");blDoc.Insert(blDoc.DocumentNode,blRoot);var blSpan=blDoc.CreateElement("span");blDoc.Insert(blRoot,blSpan);var blDiv=blDoc.CreateElement("div");blDoc.Insert(blSpan,blDiv);blDoc.Insert(blDiv,blDoc.CreateText("aaaa"));var blP=blDoc.CreateElement("p");blDoc.Insert(blSpan,blP);blDoc.Insert(blP,blDoc.CreateText("bb"));
var blStyles=Cascade.Compute(blDoc,CssStylesheet.CreateUserAgent());var blLayout=DocumentLayout.Layout(BoxGeneration.Generate(blDoc,blStyles),blStyles,800,new FixedMeasurer());
var blDivF=blLayout.Fragments.FirstOrDefault(f=>f.SourceNodeId==blDiv.Id);var blPF=blLayout.Fragments.FirstOrDefault(f=>f.SourceNodeId==blP.Id);var blSpanFrags=blLayout.Fragments.Where(f=>f.SourceNodeId==blSpan.Id||(f.SplitUnionFor is not null&&f.SplitUnionFor.Contains(blSpan.Id))).ToList();double blSL=double.MaxValue,blST=double.MaxValue,blSR=double.MinValue,blSB=double.MinValue;foreach(var f in blSpanFrags){blSL=Math.Min(blSL,f.BorderBox.X);blST=Math.Min(blST,f.BorderBox.Y);blSR=Math.Max(blSR,f.BorderBox.X+f.BorderBox.Width);blSB=Math.Max(blSB,f.BorderBox.Y+f.BorderBox.Height);}var blSpanRect=blSpanFrags.Count>0?new Rect(blSL,blST,blSR-blSL,blSB-blST):new Rect(0,0,0,0);
Check(blSpanFrags.Count>0&&blDivF is not null&&blPF is not null,"block children of an inline element get their own boxes");
Check(blDivF!.BorderBox==new Rect(0,0,800,19.2)&&Math.Abs(blSpanRect.Height-(19.2+16+19.2))<0.01,"an inline element with block children lays them out as blocks: the blocks keep their own boxes and the split inline reports their union (span h="+blSpanRect.Height+")");
var mcDoc=new BrowserDocument();var mcRoot=mcDoc.CreateElement("div");mcDoc.Insert(mcDoc.DocumentNode,mcRoot);var mcOuter=mcDoc.CreateElement("div");mcDoc.Insert(mcRoot,mcOuter);var mcInner=mcDoc.CreateElement("div");mcDoc.SetAttribute(mcInner,"style","margin:20px 0");mcDoc.Insert(mcOuter,mcInner);mcDoc.Insert(mcInner,mcDoc.CreateText("aa"));var mcAfter=mcDoc.CreateElement("div");mcDoc.Insert(mcRoot,mcAfter);mcDoc.Insert(mcAfter,mcDoc.CreateText("bb"));
var mcStyles=Cascade.Compute(mcDoc,CssStylesheet.CreateUserAgent());var mcLayout=DocumentLayout.Layout(BoxGeneration.Generate(mcDoc,mcStyles),mcStyles,800,new FixedMeasurer());
var mcInnerF=mcLayout.Fragments.First(f=>f.SourceNodeId==mcInner.Id);var mcOuterF=mcLayout.Fragments.First(f=>f.SourceNodeId==mcOuter.Id);var mcAfterF=mcLayout.Fragments.First(f=>f.SourceNodeId==mcAfter.Id);
Check(Math.Abs(mcInnerF.BorderBox.Y-20)<0.01&&Math.Abs(mcOuterF.BorderBox.Height-19.2)<0.01&&Math.Abs(mcAfterF.BorderBox.Y-(20+19.2+20))<0.01,"margins collapse through borderless/paddingless block ancestors (inner y="+mcInnerF.BorderBox.Y+" outer h="+mcOuterF.BorderBox.Height+" after y="+mcAfterF.BorderBox.Y+")");
var taDoc=new BrowserDocument();var taTable=taDoc.CreateElement("table");taDoc.Insert(taDoc.DocumentNode,taTable);var taTr=taDoc.CreateElement("tr");taDoc.Insert(taTable,taTr);
var taTd0=taDoc.CreateElement("td");taDoc.SetAttribute(taTd0,"width","25%");taDoc.Insert(taTr,taTd0);taDoc.Insert(taTd0,taDoc.CreateText("x"));
var taTd1=taDoc.CreateElement("td");taDoc.Insert(taTr,taTd1);taDoc.Insert(taTd1,taDoc.CreateText("aaaaaaaaaaaaaaaaaaaa"));
var taTd2=taDoc.CreateElement("td");taDoc.SetAttribute(taTd2,"width","25%");taDoc.SetAttribute(taTd2,"class","sblc");taDoc.Insert(taTr,taTd2);var taA=taDoc.CreateElement("a");taDoc.Insert(taTd2,taA);taDoc.Insert(taA,taDoc.CreateText("Advanced search"));
var taSheet=CssStylesheetParser.Parse(".sblc a { display: block; margin-left: 13px }");var taStyles=Cascade.Compute(taDoc,[CssStylesheet.CreateUserAgent(),taSheet]);var taLayout=DocumentLayout.Layout(BoxGeneration.Generate(taDoc,taStyles),taStyles,800,new FixedMeasurer());
var taAF=taLayout.Fragments.First(f=>f.SourceNodeId==taA.Id);var taTd2F=taLayout.Fragments.First(f=>f.SourceNodeId==taTd2.Id);
Check(Math.Abs(taAF.BorderBox.Width-(taTd2F.ContentBox.Width-13))<0.01,"a block link fills its percentage-sized cell (a w="+taAF.BorderBox.Width+", cell content w="+taTd2F.ContentBox.Width+")");
var fxDoc=new BrowserDocument();var fxRoot=fxDoc.CreateElement("div");fxDoc.SetAttribute(fxRoot,"style","display:flex; height:48px; align-items:center");fxDoc.Insert(fxDoc.DocumentNode,fxRoot);var fxItem=fxDoc.CreateElement("div");fxDoc.SetAttribute(fxItem,"style","width:50px; height:64px");fxDoc.Insert(fxRoot,fxItem);
var fxStyles=Cascade.Compute(fxDoc,CssStylesheet.CreateUserAgent());var fxLayout=DocumentLayout.Layout(BoxGeneration.Generate(fxDoc,fxStyles),fxStyles,800,new FixedMeasurer());
var fxItemF=fxLayout.Fragments.First(f=>f.SourceNodeId==fxItem.Id);
Check(Math.Abs(fxItemF.BorderBox.Y-(-8))<0.01&&fxItemF.BorderBox.Height==64,"a single-line flex line takes the container's definite height (item y="+fxItemF.BorderBox.Y+")");
var lkDoc=new BrowserDocument();var lkDiv=lkDoc.CreateElement("div");lkDoc.SetAttribute(lkDiv,"style","text-align:center");lkDoc.Insert(lkDoc.DocumentNode,lkDiv);
foreach(var t in new[]{"Advertising","Business Solutions","About Google"}){var a=lkDoc.CreateElement("a");lkDoc.Insert(lkDiv,a);lkDoc.Insert(a,lkDoc.CreateText(t));}
var lkStyles=Cascade.Compute(lkDoc,CssStylesheet.CreateUserAgent());var lkLayout=DocumentLayout.Layout(BoxGeneration.Generate(lkDoc,lkStyles),lkStyles,800,new FixedMeasurer());
Check(lkLayout.Fragments.Where(f=>f.Text is not null).All(f=>Math.Abs(f.BorderBox.Y)<0.01),"adjacent links with no whitespace stay on one line");
var f2Doc=new BrowserDocument();var f2Center=f2Doc.CreateElement("center");f2Doc.Insert(f2Doc.DocumentNode,f2Center);var f2Span=f2Doc.CreateElement("span");f2Doc.Insert(f2Center,f2Span);var f2Div=f2Doc.CreateElement("div");f2Doc.SetAttribute(f2Div,"style","font-size:10pt");f2Doc.Insert(f2Span,f2Div);var f2Inner=f2Doc.CreateElement("div");f2Doc.SetAttribute(f2Inner,"style","margin:19px auto;text-align:center");f2Doc.Insert(f2Div,f2Inner);
var lkColors=new[]{"color:#100000","color:#200000","color:#300000"};int lkCi=0;
foreach(var t in new[]{"Advertising","Business Solutions","About Google"}){var a=f2Doc.CreateElement("a");f2Doc.SetAttribute(a,"style",lkColors[lkCi++]);f2Doc.Insert(f2Inner,a);f2Doc.Insert(a,f2Doc.CreateText(t));}
var f2Sheet=CssStylesheetParser.Parse("#WqQANb a { display: inline-block; margin: 0 12px }");f2Doc.SetAttribute(f2Inner,"id","WqQANb");
var f2Styles=Cascade.Compute(f2Doc,[CssStylesheet.CreateUserAgent(),f2Sheet]);var f2Layout=DocumentLayout.Layout(BoxGeneration.Generate(f2Doc,f2Styles),f2Styles,1084,new FixedMeasurer());
var f2Texts=f2Layout.Fragments.Where(f=>f.Text is not null).ToList();
Check(f2Texts.Count>0&&f2Texts.All(f=>Math.Abs(f.BorderBox.Y-f2Texts[0].BorderBox.Y)<0.01),"footer-shaped link row stays on one line");
Console.WriteLine("Google homepage repro checks passed");

// Boundary spaces: a collapsed space at a text-node edge is carried
// as hang on the preceding item when more inline content follows, so
// words after an inline element sit one space further right; the
// space belongs to an element's reported box only when the space
// character lives inside that element.
var spDoc=new BrowserDocument();var spRoot=spDoc.CreateElement("div");var spSpan=spDoc.CreateElement("span");
spDoc.Insert(spDoc.DocumentNode,spRoot);spDoc.SetAttribute(spRoot,"style","width: 400px");
spDoc.Insert(spRoot,spDoc.CreateText("aa "));spDoc.Insert(spRoot,spSpan);spDoc.Insert(spSpan,spDoc.CreateText("bb"));spDoc.Insert(spRoot,spDoc.CreateText(" cc"));
var spStyles=Cascade.Compute(spDoc,CssStylesheet.CreateUserAgent());var spLayout=DocumentLayout.Layout(BoxGeneration.Generate(spDoc,spStyles),spStyles,800,new FixedMeasurer());
var spBb=spLayout.Fragments.First(f=>f.Text=="bb");var spCc=spLayout.Fragments.First(f=>f.Text=="cc");var spSpanFrag=spLayout.Fragments.First(f=>f.SourceNodeId==spSpan.Id);
Check(Math.Abs(spBb.BorderBox.X-24)<0.01,"space before an inline survives the node boundary (x="+spBb.BorderBox.X+")");
Check(Math.Abs(spCc.BorderBox.X-48)<0.01,"space after an inline survives the node boundary (x="+spCc.BorderBox.X+")");
Check(Math.Abs(spSpanFrag.BorderBox.X-24)<0.01&&Math.Abs(spSpanFrag.BorderBox.Width-16)<0.01,"boundary spaces stay out of the neighbouring element's box");
var sp2Doc=new BrowserDocument();var sp2Root=sp2Doc.CreateElement("div");var sp2Span=sp2Doc.CreateElement("span");
sp2Doc.Insert(sp2Doc.DocumentNode,sp2Root);sp2Doc.SetAttribute(sp2Root,"style","width: 400px");
sp2Doc.Insert(sp2Root,sp2Span);sp2Doc.Insert(sp2Span,sp2Doc.CreateText("aa "));sp2Doc.Insert(sp2Root,sp2Doc.CreateText("bb"));
var sp2Styles=Cascade.Compute(sp2Doc,CssStylesheet.CreateUserAgent());var sp2Layout=DocumentLayout.Layout(BoxGeneration.Generate(sp2Doc,sp2Styles),sp2Styles,800,new FixedMeasurer());
var sp2SpanFrag=sp2Layout.Fragments.First(f=>f.SourceNodeId==sp2Span.Id);var sp2Bb=sp2Layout.Fragments.First(f=>f.Text=="bb");
Check(Math.Abs(sp2SpanFrag.BorderBox.Width-24)<0.01,"a trailing space inside an element counts into its box (w="+sp2SpanFrag.BorderBox.Width+")");
Check(Math.Abs(sp2Bb.BorderBox.X-24)<0.01,"content after an element-internal trailing space is placed past it");
var sp3Doc=new BrowserDocument();var sp3Root=sp3Doc.CreateElement("div");var sp3A=sp3Doc.CreateElement("span");var sp3B=sp3Doc.CreateElement("span");
sp3Doc.Insert(sp3Doc.DocumentNode,sp3Root);sp3Doc.SetAttribute(sp3Root,"style","width: 400px");
sp3Doc.Insert(sp3Root,sp3A);sp3Doc.Insert(sp3A,sp3Doc.CreateText("aa"));sp3Doc.Insert(sp3Root,sp3B);sp3Doc.Insert(sp3B,sp3Doc.CreateText(" bb"));
var sp3Styles=Cascade.Compute(sp3Doc,CssStylesheet.CreateUserAgent());var sp3Layout=DocumentLayout.Layout(BoxGeneration.Generate(sp3Doc,sp3Styles),sp3Styles,800,new FixedMeasurer());
var sp3BFrag=sp3Layout.Fragments.First(f=>f.SourceNodeId==sp3B.Id);
Check(Math.Abs(sp3BFrag.BorderBox.X-16)<0.01&&Math.Abs(sp3BFrag.BorderBox.Width-24)<0.01,"a leading space inside an element counts into its box (x="+sp3BFrag.BorderBox.X+", w="+sp3BFrag.BorderBox.Width+")");
var sp4Doc=new BrowserDocument();var sp4Root=sp4Doc.CreateElement("div");var sp4Span=sp4Doc.CreateElement("span");
sp4Doc.Insert(sp4Doc.DocumentNode,sp4Root);sp4Doc.SetAttribute(sp4Root,"style","width: max-content");
sp4Doc.Insert(sp4Root,sp4Doc.CreateText("aa "));sp4Doc.Insert(sp4Root,sp4Span);sp4Doc.Insert(sp4Span,sp4Doc.CreateText("bb"));sp4Doc.Insert(sp4Root,sp4Doc.CreateText(" cc"));
var sp4Styles=Cascade.Compute(sp4Doc,CssStylesheet.CreateUserAgent());var sp4Layout=DocumentLayout.Layout(BoxGeneration.Generate(sp4Doc,sp4Styles),sp4Styles,800,new FixedMeasurer());
Check(Math.Abs(sp4Layout.Fragments[0].BorderBox.Width-64)<0.01,"max-content includes boundary spaces (w="+sp4Layout.Fragments[0].BorderBox.Width+")");


// Margin collapse boundaries: a top border on the parent stops
// parent/child collapse (the child's margin applies inside, below
// the border), and an empty block collapses through itself, joining
// the neighbours' chain as one margin.
var mgDoc=new BrowserDocument();var mgRoot=mgDoc.CreateElement("div");var mgParent=mgDoc.CreateElement("div");var mgChild=mgDoc.CreateElement("div");
mgDoc.Insert(mgDoc.DocumentNode,mgRoot);mgDoc.SetAttribute(mgRoot,"style","width: 400px");
mgDoc.Insert(mgRoot,mgParent);mgDoc.SetAttribute(mgParent,"style","margin-top: 25px; border-top: 2px solid black");
mgDoc.Insert(mgParent,mgChild);mgDoc.SetAttribute(mgChild,"style","margin-top: 15px; height: 20px");
var mgStyles=Cascade.Compute(mgDoc,CssStylesheet.CreateUserAgent());var mgLayout=DocumentLayout.Layout(BoxGeneration.Generate(mgDoc,mgStyles),mgStyles,800,new FixedMeasurer());
var mgPF=mgLayout.Fragments.First(f=>f.SourceNodeId==mgParent.Id);var mgCF=mgLayout.Fragments.First(f=>f.SourceNodeId==mgChild.Id);
Check(Math.Abs(mgPF.BorderBox.Y-25)<0.01&&Math.Abs(mgCF.BorderBox.Y-42)<0.01&&Math.Abs(mgPF.BorderBox.Height-37)<0.01,"border-top stops parent/child margin collapse (parent y="+mgPF.BorderBox.Y+", child y="+mgCF.BorderBox.Y+", h="+mgPF.BorderBox.Height+")");
var ecDoc=new BrowserDocument();var ecRoot=ecDoc.CreateElement("div");var ecA=ecDoc.CreateElement("div");var ecEmpty=ecDoc.CreateElement("div");var ecB=ecDoc.CreateElement("div");
ecDoc.Insert(ecDoc.DocumentNode,ecRoot);ecDoc.SetAttribute(ecRoot,"style","width: 400px");
ecDoc.Insert(ecRoot,ecA);ecDoc.SetAttribute(ecA,"style","height: 20px; margin-bottom: 20px");
ecDoc.Insert(ecRoot,ecEmpty);ecDoc.SetAttribute(ecEmpty,"style","margin-top: 10px; margin-bottom: 30px");
ecDoc.Insert(ecRoot,ecB);ecDoc.SetAttribute(ecB,"style","height: 20px; margin-top: 25px");
var ecStyles=Cascade.Compute(ecDoc,CssStylesheet.CreateUserAgent());var ecLayout=DocumentLayout.Layout(BoxGeneration.Generate(ecDoc,ecStyles),ecStyles,800,new FixedMeasurer());
var ecEF=ecLayout.Fragments.First(f=>f.SourceNodeId==ecEmpty.Id);var ecBF=ecLayout.Fragments.First(f=>f.SourceNodeId==ecB.Id);
Check(Math.Abs(ecEF.BorderBox.Y-40)<0.01,"empty block positioned as if it had a bottom border (y="+ecEF.BorderBox.Y+")");
Check(Math.Abs(ecBF.BorderBox.Y-50)<0.01&&Math.Abs(ecLayout.Fragments[0].BorderBox.Height-70)<0.01,"empty block chain collapses to one margin (B y="+ecBF.BorderBox.Y+", root h="+ecLayout.Fragments[0].BorderBox.Height+")");


// Fixed table layout: column widths come from the table width, the
// col elements and the first row alone — never from content — and
// border-spacing sits at the table's edges as well as between cells.
var tfxDoc=new BrowserDocument();var tfxRoot=tfxDoc.CreateElement("table");var tfxTr=tfxDoc.CreateElement("tr");var tfxTd1=tfxDoc.CreateElement("td");var tfxTd2=tfxDoc.CreateElement("td");
tfxDoc.Insert(tfxDoc.DocumentNode,tfxRoot);tfxDoc.SetAttribute(tfxRoot,"style","table-layout: fixed; width: 300px; border-spacing: 0px");
tfxDoc.Insert(tfxRoot,tfxTr);tfxDoc.Insert(tfxTr,tfxTd1);tfxDoc.Insert(tfxTd1,tfxDoc.CreateText("aaaa"));tfxDoc.Insert(tfxTr,tfxTd2);tfxDoc.Insert(tfxTd2,tfxDoc.CreateText("bb"));
var tfxStyles=Cascade.Compute(tfxDoc,CssStylesheet.CreateUserAgent());var tfxLayout=DocumentLayout.Layout(BoxGeneration.Generate(tfxDoc,tfxStyles),tfxStyles,800,new FixedMeasurer());
Check(tfxLayout.Fragments.First(f=>f.SourceNodeId==tfxTd1.Id).BorderBox==new Rect(0,0,150,21.2)&&tfxLayout.Fragments.First(f=>f.SourceNodeId==tfxTd2.Id).BorderBox==new Rect(150,0,150,21.2),"fixed layout splits the table width equally regardless of content");
var tfcDoc=new BrowserDocument();var tfcRoot=tfcDoc.CreateElement("table");var tfcGroup=tfcDoc.CreateElement("colgroup");var tfcCol1=tfcDoc.CreateElement("col");var tfcCol2=tfcDoc.CreateElement("col");var tfcTr=tfcDoc.CreateElement("tr");var tfcTd1=tfcDoc.CreateElement("td");var tfcTd2=tfcDoc.CreateElement("td");
tfcDoc.Insert(tfcDoc.DocumentNode,tfcRoot);tfcDoc.SetAttribute(tfcRoot,"style","table-layout: fixed; width: 300px; border-spacing: 0px");
tfcDoc.Insert(tfcRoot,tfcGroup);tfcDoc.Insert(tfcGroup,tfcCol1);tfcDoc.SetAttribute(tfcCol1,"style","width: 100px");tfcDoc.Insert(tfcGroup,tfcCol2);tfcDoc.SetAttribute(tfcCol2,"style","width: 200px");
tfcDoc.Insert(tfcRoot,tfcTr);tfcDoc.Insert(tfcTr,tfcTd1);tfcDoc.Insert(tfcTd1,tfcDoc.CreateText("aaaa"));tfcDoc.Insert(tfcTr,tfcTd2);tfcDoc.Insert(tfcTd2,tfcDoc.CreateText("bb"));
var tfcStyles=Cascade.Compute(tfcDoc,CssStylesheet.CreateUserAgent());var tfcLayout=DocumentLayout.Layout(BoxGeneration.Generate(tfcDoc,tfcStyles),tfcStyles,800,new FixedMeasurer());
Check(tfcLayout.Fragments.First(f=>f.SourceNodeId==tfcTd1.Id).BorderBox==new Rect(0,0,100,21.2)&&tfcLayout.Fragments.First(f=>f.SourceNodeId==tfcTd2.Id).BorderBox==new Rect(100,0,200,21.2),"fixed layout takes column widths from col elements");
var tbsDoc=new BrowserDocument();var tbsRoot=tbsDoc.CreateElement("table");var tbsTr=tbsDoc.CreateElement("tr");var tbsTd1=tbsDoc.CreateElement("td");var tbsTd2=tbsDoc.CreateElement("td");
tbsDoc.Insert(tbsDoc.DocumentNode,tbsRoot);tbsDoc.SetAttribute(tbsRoot,"style","border-spacing: 10px 6px");
tbsDoc.Insert(tbsRoot,tbsTr);tbsDoc.Insert(tbsTr,tbsTd1);tbsDoc.Insert(tbsTd1,tbsDoc.CreateText("aaaa"));tbsDoc.Insert(tbsTr,tbsTd2);tbsDoc.Insert(tbsTd2,tbsDoc.CreateText("bb"));
var tbsStyles=Cascade.Compute(tbsDoc,CssStylesheet.CreateUserAgent());var tbsLayout=DocumentLayout.Layout(BoxGeneration.Generate(tbsDoc,tbsStyles),tbsStyles,800,new FixedMeasurer());
Check(tbsLayout.Fragments.First(f=>f.SourceNodeId==tbsTd1.Id).BorderBox==new Rect(10,6,34,21.2)&&tbsLayout.Fragments.First(f=>f.SourceNodeId==tbsTd2.Id).BorderBox==new Rect(54,6,18,21.2)&&Math.Abs(tbsLayout.Fragments[0].BorderBox.Width-82)<0.01&&Math.Abs(tbsLayout.Fragments[0].BorderBox.Height-33.2)<0.01,"border-spacing applies at the table edges");


// Flex baseline alignment: items share their FIRST line's baseline;
// an item with no baseline uses its bottom margin edge.
var fbDoc=new BrowserDocument();var fbRoot=fbDoc.CreateElement("div");fbDoc.Insert(fbDoc.DocumentNode,fbRoot);fbDoc.SetAttribute(fbRoot,"style","display: flex; align-items: baseline; width: 400px");
var fbA=fbDoc.CreateElement("div");fbDoc.Insert(fbRoot,fbA);fbDoc.SetAttribute(fbA,"style","font-size: 32px");fbDoc.Insert(fbA,fbDoc.CreateText("aa"));
var fbB=fbDoc.CreateElement("div");fbDoc.Insert(fbRoot,fbB);fbDoc.SetAttribute(fbB,"style","font-size: 8px");fbDoc.Insert(fbB,fbDoc.CreateText("aa"));
var fbStyles=Cascade.Compute(fbDoc,CssStylesheet.CreateUserAgent());var fbLayout=DocumentLayout.Layout(BoxGeneration.Generate(fbDoc,fbStyles),fbStyles,800,new FixedMeasurer());
var fbAF=fbLayout.Fragments.First(f=>f.SourceNodeId==fbA.Id);var fbBF=fbLayout.Fragments.First(f=>f.SourceNodeId==fbB.Id);
Check(Math.Abs(fbAF.BorderBox.Y)<0.01&&Math.Abs(fbBF.BorderBox.Y-24)<0.01&&Math.Abs(fbLayout.Fragments[0].BorderBox.Height-38.4)<0.01,"flex baseline: the small item drops so its baseline meets the big item's (b y="+fbBF.BorderBox.Y+", h="+fbLayout.Fragments[0].BorderBox.Height+")");
var fbDoc2=new BrowserDocument();var fbRoot2=fbDoc2.CreateElement("div");fbDoc2.Insert(fbDoc2.DocumentNode,fbRoot2);fbDoc2.SetAttribute(fbRoot2,"style","display: flex; align-items: baseline; width: 400px");
var fbC=fbDoc2.CreateElement("div");fbDoc2.Insert(fbRoot2,fbC);fbDoc2.SetAttribute(fbC,"style","width: 40px");fbDoc2.Insert(fbC,fbDoc2.CreateText("aa aa aa"));
var fbD=fbDoc2.CreateElement("div");fbDoc2.Insert(fbRoot2,fbD);fbDoc2.SetAttribute(fbD,"style","font-size: 32px");fbDoc2.Insert(fbD,fbDoc2.CreateText("aa"));
var fbStyles2=Cascade.Compute(fbDoc2,CssStylesheet.CreateUserAgent());var fbLayout2=DocumentLayout.Layout(BoxGeneration.Generate(fbDoc2,fbStyles2),fbStyles2,800,new FixedMeasurer());
var fbCF=fbLayout2.Fragments.First(f=>f.SourceNodeId==fbC.Id);var fbDF=fbLayout2.Fragments.First(f=>f.SourceNodeId==fbD.Id);
Check(Math.Abs(fbCF.BorderBox.Y-16)<0.01&&Math.Abs(fbDF.BorderBox.Y)<0.01&&Math.Abs(fbLayout2.Fragments[0].BorderBox.Height-54.4)<0.01,"flex baseline uses the FIRST line's baseline, not the last (c y="+fbCF.BorderBox.Y+", h="+fbLayout2.Fragments[0].BorderBox.Height+")");
var fbDoc3=new BrowserDocument();var fbRoot3=fbDoc3.CreateElement("div");fbDoc3.Insert(fbDoc3.DocumentNode,fbRoot3);fbDoc3.SetAttribute(fbRoot3,"style","display: flex; align-items: baseline; width: 400px");
var fbE=fbDoc3.CreateElement("div");fbDoc3.Insert(fbRoot3,fbE);fbDoc3.SetAttribute(fbE,"style","width: 50px; height: 30px");
var fbF=fbDoc3.CreateElement("div");fbDoc3.Insert(fbRoot3,fbF);fbDoc3.Insert(fbF,fbDoc3.CreateText("aa"));
var fbStyles3=Cascade.Compute(fbDoc3,CssStylesheet.CreateUserAgent());var fbLayout3=DocumentLayout.Layout(BoxGeneration.Generate(fbDoc3,fbStyles3),fbStyles3,800,new FixedMeasurer());
var fbEF=fbLayout3.Fragments.First(f=>f.SourceNodeId==fbE.Id);var fbFF=fbLayout3.Fragments.First(f=>f.SourceNodeId==fbF.Id);
Check(Math.Abs(fbEF.BorderBox.Y)<0.01&&Math.Abs(fbFF.BorderBox.Y-14)<0.01&&Math.Abs(fbLayout3.Fragments[0].BorderBox.Height-33.2)<0.01,"flex baseline: an item with no baseline aligns its bottom margin edge (f y="+fbFF.BorderBox.Y+", h="+fbLayout3.Fragments[0].BorderBox.Height+")");


// Table structure geometry (GEOMETRY-CONTRACT class 1): rows, row
// groups, columns and column groups are emitted in track space,
// paint below the cells, and are never hit-test targets.
var tsDoc=new BrowserDocument();var tsTable=tsDoc.CreateElement("table");tsDoc.Insert(tsDoc.DocumentNode,tsTable);tsDoc.SetAttribute(tsTable,"style","border-spacing: 10px 6px");
var tsColG=tsDoc.CreateElement("colgroup");tsDoc.Insert(tsTable,tsColG);var tsCol1=tsDoc.CreateElement("col");tsDoc.Insert(tsColG,tsCol1);var tsCol2=tsDoc.CreateElement("col");tsDoc.Insert(tsColG,tsCol2);
var tsBody=tsDoc.CreateElement("tbody");tsDoc.Insert(tsTable,tsBody);
var tsTr1=tsDoc.CreateElement("tr");tsDoc.Insert(tsBody,tsTr1);var tsTd1=tsDoc.CreateElement("td");tsDoc.Insert(tsTr1,tsTd1);var tsText1=tsDoc.CreateText("aaaa");tsDoc.Insert(tsTd1,tsText1);var tsTd2=tsDoc.CreateElement("td");tsDoc.Insert(tsTr1,tsTd2);tsDoc.Insert(tsTd2,tsDoc.CreateText("bb"));
var tsTr2=tsDoc.CreateElement("tr");tsDoc.Insert(tsBody,tsTr2);var tsTd3=tsDoc.CreateElement("td");tsDoc.Insert(tsTr2,tsTd3);tsDoc.Insert(tsTd3,tsDoc.CreateText("cc"));var tsTd4=tsDoc.CreateElement("td");tsDoc.Insert(tsTr2,tsTd4);tsDoc.Insert(tsTd4,tsDoc.CreateText("dd"));
var tsStyles=Cascade.Compute(tsDoc,CssStylesheet.CreateUserAgent());var tsLayout=DocumentLayout.Layout(BoxGeneration.Generate(tsDoc,tsStyles),tsStyles,800,new FixedMeasurer());
Fragment TsF(BrowserDocument.Node n)=>tsLayout.Fragments.First(f=>f.SourceNodeId==n.Id);
Check(TsF(tsTr1).BorderBox==new Rect(10,6,62,21.2)&&TsF(tsTr2).BorderBox==new Rect(10,33.2,62,21.2),"table rows are emitted at their track-space rects (tr1="+TsF(tsTr1).BorderBox+", tr2="+TsF(tsTr2).BorderBox+")");
bool Near(Rect a,Rect b)=>Math.Abs(a.X-b.X)<0.01&&Math.Abs(a.Y-b.Y)<0.01&&Math.Abs(a.Width-b.Width)<0.01&&Math.Abs(a.Height-b.Height)<0.01;
Check(Near(TsF(tsBody).BorderBox,new Rect(10,6,62,48.4)),"a row group is the union of its rows plus the spacing between them (tbody="+TsF(tsBody).BorderBox+")");
Check(Near(TsF(tsCol1).BorderBox,new Rect(10,6,34,48.4))&&Near(TsF(tsCol2).BorderBox,new Rect(54,6,18,48.4))&&Near(TsF(tsColG).BorderBox,new Rect(10,6,62,48.4)),"columns and their group are emitted over the tracks' height (col1="+TsF(tsCol1).BorderBox+", colg="+TsF(tsColG).BorderBox+")");
int TsIdx(BrowserDocument.Node n){for(int i=0;i<tsLayout.Fragments.Count;i++)if(tsLayout.Fragments[i].SourceNodeId==n.Id)return i;return -1;}
Check(TsIdx(tsTd1)>TsIdx(tsTr1)&&TsIdx(tsTr1)>TsIdx(tsBody),"structure fragments paint below the cells");
Check(tsLayout.HitTest(12,8)?.SourceNodeId==tsText1.Id,"a hit inside a cell returns its content (the cell's text), not a structure box");
Check(tsLayout.HitTest(49,10)?.SourceNodeId==tsTable.Id,"a hit in the row's spacing falls back to the table, never the row");


// RTL anchoring reaches inline-element unions: a span splitting an
// Arabic word reports its box on the line's right side.
var rbDoc=new BrowserDocument();var rbDiv=rbDoc.CreateElement("div");rbDoc.Insert(rbDoc.DocumentNode,rbDiv);rbDoc.SetAttribute(rbDiv,"dir","rtl");rbDoc.SetAttribute(rbDiv,"style","width: 400px");rbDoc.Insert(rbDiv,rbDoc.CreateText("مر"));var rbSpan=rbDoc.CreateElement("span");rbDoc.Insert(rbDiv,rbSpan);rbDoc.Insert(rbSpan,rbDoc.CreateText("حبا"));var rbStyles=Cascade.Compute(rbDoc,CssStylesheet.CreateUserAgent());var rbLayout=DocumentLayout.Layout(BoxGeneration.Generate(rbDoc,rbStyles),rbStyles,800,768,new FixedMeasurer(),new FakeBidi());var rbFrag=rbLayout.Fragments.First(f=>f.SourceNodeId==rbSpan.Id);
Check(Math.Abs(rbFrag.BorderBox.X-360)<0.01&&Math.Abs(rbFrag.BorderBox.Width-24)<0.01,"bidi: an RTL span's reported box sits at the right-anchored position (span="+rbFrag.BorderBox+")");


// Legacy table hints: cellspacing maps to border-spacing on the
// table, cellpadding to padding on its cells — both override the UA
// defaults (border-spacing 2px, cell padding 1px) and lose to
// author rules.
var cpDoc=new BrowserDocument();var cpTable=cpDoc.CreateElement("table");cpDoc.Insert(cpDoc.DocumentNode,cpTable);cpDoc.SetAttribute(cpTable,"cellspacing","0");cpDoc.SetAttribute(cpTable,"cellpadding","0");var cpRow=cpDoc.CreateElement("tr");cpDoc.Insert(cpTable,cpRow);var cpTd1=cpDoc.CreateElement("td");cpDoc.Insert(cpRow,cpTd1);cpDoc.Insert(cpTd1,cpDoc.CreateText("aaaa"));var cpTd2=cpDoc.CreateElement("td");cpDoc.Insert(cpRow,cpTd2);cpDoc.Insert(cpTd2,cpDoc.CreateText("bb"));
var cpStyles=Cascade.Compute(cpDoc,CssStylesheet.CreateUserAgent());var cpLayout=DocumentLayout.Layout(BoxGeneration.Generate(cpDoc,cpStyles),cpStyles,800,new FixedMeasurer());
var cpF1=cpLayout.Fragments.First(f=>f.SourceNodeId==cpTd1.Id);var cpF2=cpLayout.Fragments.First(f=>f.SourceNodeId==cpTd2.Id);
Check(cpF1.BorderBox==new Rect(0,0,32,19.2)&&cpF2.BorderBox==new Rect(32,0,16,19.2),"cellspacing=0 and cellpadding=0 remove the UA spacing and padding (td1="+cpF1.BorderBox+", td2="+cpF2.BorderBox+")");
var cpSheet=CssStylesheetParser.Parse("td { padding: 5px }");var cpStyles2=Cascade.Compute(cpDoc,[CssStylesheet.CreateUserAgent(),cpSheet]);var cpLayout2=DocumentLayout.Layout(BoxGeneration.Generate(cpDoc,cpStyles2),cpStyles2,800,new FixedMeasurer());
var cpF3=cpLayout2.Fragments.First(f=>f.SourceNodeId==cpTd1.Id);
Check(cpF3.BorderBox==new Rect(0,0,42,29.2),"author padding beats the cellpadding hint (td="+cpF3.BorderBox+")");


// Surface 2 (named colours + legacy colour parsing): the full CSS
// Color 4 section 6.1 table -- one assertion per keyword against its spec
// hex -- plus the alias pairs, ASCII case-insensitivity, the
// transparent/currentcolor boundary, the HTML legacy colour rules
// with their edge cases, and the bgcolor presentational hint.
(string, string)[] namedPairs = [("aliceblue", "#f0f8ff"), ("antiquewhite", "#faebd7"), ("aqua", "#00ffff"), ("aquamarine", "#7fffd4"),
("azure", "#f0ffff"), ("beige", "#f5f5dc"), ("bisque", "#ffe4c4"), ("black", "#000000"),
("blanchedalmond", "#ffebcd"), ("blue", "#0000ff"), ("blueviolet", "#8a2be2"), ("brown", "#a52a2a"),
("burlywood", "#deb887"), ("cadetblue", "#5f9ea0"), ("chartreuse", "#7fff00"), ("chocolate", "#d2691e"),
("coral", "#ff7f50"), ("cornflowerblue", "#6495ed"), ("cornsilk", "#fff8dc"), ("crimson", "#dc143c"),
("cyan", "#00ffff"), ("darkblue", "#00008b"), ("darkcyan", "#008b8b"), ("darkgoldenrod", "#b8860b"),
("darkgray", "#a9a9a9"), ("darkgreen", "#006400"), ("darkgrey", "#a9a9a9"), ("darkkhaki", "#bdb76b"),
("darkmagenta", "#8b008b"), ("darkolivegreen", "#556b2f"), ("darkorange", "#ff8c00"), ("darkorchid", "#9932cc"),
("darkred", "#8b0000"), ("darksalmon", "#e9967a"), ("darkseagreen", "#8fbc8f"), ("darkslateblue", "#483d8b"),
("darkslategray", "#2f4f4f"), ("darkslategrey", "#2f4f4f"), ("darkturquoise", "#00ced1"), ("darkviolet", "#9400d3"),
("deeppink", "#ff1493"), ("deepskyblue", "#00bfff"), ("dimgray", "#696969"), ("dimgrey", "#696969"),
("dodgerblue", "#1e90ff"), ("firebrick", "#b22222"), ("floralwhite", "#fffaf0"), ("forestgreen", "#228b22"),
("fuchsia", "#ff00ff"), ("gainsboro", "#dcdcdc"), ("ghostwhite", "#f8f8ff"), ("gold", "#ffd700"),
("goldenrod", "#daa520"), ("gray", "#808080"), ("green", "#008000"), ("greenyellow", "#adff2f"),
("grey", "#808080"), ("honeydew", "#f0fff0"), ("hotpink", "#ff69b4"), ("indianred", "#cd5c5c"),
("indigo", "#4b0082"), ("ivory", "#fffff0"), ("khaki", "#f0e68c"), ("lavender", "#e6e6fa"),
("lavenderblush", "#fff0f5"), ("lawngreen", "#7cfc00"), ("lemonchiffon", "#fffacd"), ("lightblue", "#add8e6"),
("lightcoral", "#f08080"), ("lightcyan", "#e0ffff"), ("lightgoldenrodyellow", "#fafad2"), ("lightgray", "#d3d3d3"),
("lightgreen", "#90ee90"), ("lightgrey", "#d3d3d3"), ("lightpink", "#ffb6c1"), ("lightsalmon", "#ffa07a"),
("lightseagreen", "#20b2aa"), ("lightskyblue", "#87cefa"), ("lightslategray", "#778899"), ("lightslategrey", "#778899"),
("lightsteelblue", "#b0c4de"), ("lightyellow", "#ffffe0"), ("lime", "#00ff00"), ("limegreen", "#32cd32"),
("linen", "#faf0e6"), ("magenta", "#ff00ff"), ("maroon", "#800000"), ("mediumaquamarine", "#66cdaa"),
("mediumblue", "#0000cd"), ("mediumorchid", "#ba55d3"), ("mediumpurple", "#9370db"), ("mediumseagreen", "#3cb371"),
("mediumslateblue", "#7b68ee"), ("mediumspringgreen", "#00fa9a"), ("mediumturquoise", "#48d1cc"), ("mediumvioletred", "#c71585"),
("midnightblue", "#191970"), ("mintcream", "#f5fffa"), ("mistyrose", "#ffe4e1"), ("moccasin", "#ffe4b5"),
("navajowhite", "#ffdead"), ("navy", "#000080"), ("oldlace", "#fdf5e6"), ("olive", "#808000"),
("olivedrab", "#6b8e23"), ("orange", "#ffa500"), ("orangered", "#ff4500"), ("orchid", "#da70d6"),
("palegoldenrod", "#eee8aa"), ("palegreen", "#98fb98"), ("paleturquoise", "#afeeee"), ("palevioletred", "#db7093"),
("papayawhip", "#ffefd5"), ("peachpuff", "#ffdab9"), ("peru", "#cd853f"), ("pink", "#ffc0cb"),
("plum", "#dda0dd"), ("powderblue", "#b0e0e6"), ("purple", "#800080"), ("rebeccapurple", "#663399"),
("red", "#ff0000"), ("rosybrown", "#bc8f8f"), ("royalblue", "#4169e1"), ("saddlebrown", "#8b4513"),
("salmon", "#fa8072"), ("sandybrown", "#f4a460"), ("seagreen", "#2e8b57"), ("seashell", "#fff5ee"),
("sienna", "#a0522d"), ("silver", "#c0c0c0"), ("skyblue", "#87ceeb"), ("slateblue", "#6a5acd"),
("slategray", "#708090"), ("slategrey", "#708090"), ("snow", "#fffafa"), ("springgreen", "#00ff7f"),
("steelblue", "#4682b4"), ("tan", "#d2b48c"), ("teal", "#008080"), ("thistle", "#d8bfd8"),
("tomato", "#ff6347"), ("turquoise", "#40e0d0"), ("violet", "#ee82ee"), ("wheat", "#f5deb3"),
("white", "#ffffff"), ("whitesmoke", "#f5f5f5"), ("yellow", "#ffff00"), ("yellowgreen", "#9acd32")];
Check(namedPairs.Length==148,"named table carries all 148 CSS Color 4 keywords (n="+namedPairs.Length+")");
foreach (var (name, hex) in namedPairs) Check(CssColor.Parse(name)==CssColor.Parse(hex),"named color "+name+" resolves to "+hex);
Check(CssColor.Parse("aqua")==CssColor.Parse("cyan")&&CssColor.Parse("fuchsia")==CssColor.Parse("magenta"),"named alias pairs share one value (aqua/cyan, fuchsia/magenta)");
Check(CssColor.Parse("gray")==CssColor.Parse("grey")&&CssColor.Parse("darkgray")==CssColor.Parse("darkgrey")&&CssColor.Parse("dimgray")==CssColor.Parse("dimgrey")&&CssColor.Parse("darkslategray")==CssColor.Parse("darkslategrey")&&CssColor.Parse("lightgray")==CssColor.Parse("lightgrey")&&CssColor.Parse("lightslategray")==CssColor.Parse("lightslategrey")&&CssColor.Parse("slategray")==CssColor.Parse("slategrey"),"named gray/grey spelling pairs share one value");
Check(CssColor.Parse("LIME")==CssColor.Parse("#00ff00")&&CssColor.Parse("Cyan")==CssColor.Parse("aqua")&&CssColor.Parse("DarkSlateGrey")==CssColor.Parse("#2f4f4f")&&CssColor.Parse("REBECCAPURPLE")==CssColor.Parse("#663399"),"named keywords match ASCII case-insensitively");
Check(CssColor.Parse("transparent")==new CssColor(0,0,0,0)&&!CssColor.TryParse("currentcolor",out _),"transparent keeps its alpha-zero handling and currentcolor stays outside the named table (still rejected by TryParse, as before)");
Check(!CssColor.TryParse("notacolor",out _)&&!CssColor.TryParse("",out _),"unknown names and the empty string still fail to parse");
Check(CssColor.ParseLegacyColor("chucknorris")==CssColor.Parse("#c00000"),"legacy: chucknorris coerces to #c00000");
Check(CssColor.ParseLegacyColor("  red  ")==CssColor.Parse("red"),"legacy: surrounding ASCII whitespace strips, then the named color resolves");
Check(CssColor.ParseLegacyColor("#f00")==CssColor.Parse("#ff0000")&&CssColor.ParseLegacyColor("ff0000")==CssColor.Parse("#ff0000")&&CssColor.ParseLegacyColor("#0000")==CssColor.Parse("#000000"),"legacy: the #rgb short form, the bare hex, and #0000 resolve");
Check(CssColor.ParseLegacyColor("hello")==CssColor.Parse("#0e0000"),"legacy: non-hex characters become 0 (hello -> #0e0000)");
Check(CssColor.ParseLegacyColor("a")==CssColor.Parse("#0a0000"),"legacy: short input pads with zeros (a -> #0a0000)");
Check(CssColor.ParseLegacyColor("   ")==CssColor.Parse("#000000"),"legacy: whitespace-only input coerces to black, it is not empty");
Check(CssColor.ParseLegacyColor("ffffffffffff")==CssColor.Parse("#ffffff"),"legacy: overlong digit runs truncate to the first two chars per component");
Check(!CssColor.TryParseLegacyColor("",out _)&&!CssColor.TryParseLegacyColor("transparent",out _)&&!CssColor.TryParseLegacyColor("TRANSPARENT",out _),"legacy: the empty string and transparent fail");
Check(CssColor.ParseLegacyColor("Lime")==CssColor.Parse("#00ff00"),"legacy: named resolution is ASCII case-insensitive");
Check(CssColor.ParseLegacyColor(new string('f',200))==CssColor.Parse("#ffffff")&&CssColor.ParseLegacyColor(new string('0',200))==CssColor.Parse("#000000"),"legacy: inputs over 128 code points truncate first (all-f -> white, all-0 -> black)");
Check(CssColor.ParseLegacyColor("\U0001F600")==CssColor.Parse("#000000"),"legacy: a non-BMP code point becomes 00 (astral char -> black)");
var bgcDoc=new BrowserDocument();var bgcBody=bgcDoc.CreateElement("body");bgcDoc.Insert(bgcDoc.DocumentNode,bgcBody);bgcDoc.SetAttribute(bgcBody,"bgcolor","chucknorris");
var bgcStyles=Cascade.Compute(bgcDoc,CssStylesheet.CreateUserAgent());
Check(bgcStyles[bgcBody.Id].Get("background-color")=="#c00000","bgcolor presentational hint parses with the legacy rules (chucknorris -> #c00000, got "+bgcStyles[bgcBody.Id].Get("background-color")+")");
bgcDoc.SetAttribute(bgcBody,"bgcolor","red");
var bgcStyles2=Cascade.Compute(bgcDoc,CssStylesheet.CreateUserAgent());
Check(bgcStyles2[bgcBody.Id].Get("background-color")=="#ff0000","bgcolor with a named color normalizes to its hex (red -> #ff0000)");
bgcDoc.SetAttribute(bgcBody,"bgcolor","");
var bgcStyles3=Cascade.Compute(bgcDoc,CssStylesheet.CreateUserAgent());
Check(bgcStyles3[bgcBody.Id].Get("background-color") is null,"bgcolor with the empty string maps to no hint (legacy failure leaves the property unset)");
bgcDoc.SetAttribute(bgcBody,"bgcolor","transparent");
var bgcStyles4=Cascade.Compute(bgcDoc,CssStylesheet.CreateUserAgent());
Check(bgcStyles4[bgcBody.Id].Get("background-color") is null,"bgcolor transparent maps to no hint (legacy failure leaves the property unset)");
var bgcSheet=CssStylesheetParser.Parse("body { background-color: blue }");
var bgcStyles5=Cascade.Compute(bgcDoc,[CssStylesheet.CreateUserAgent(),bgcSheet]);
Check(bgcStyles5[bgcBody.Id].Get("background-color")=="blue","an author background-color still beats the bgcolor hint");
// Section 284 (CSS property long tail): every tail table row parses via
// stylesheet, stores its spec computed form, reports its initial when unset,
// inherits per its spec flag, and drops invalid values to the initial.
// The loop is exhaustive over CssPropertyTail.Rows; the shorthand,
// wide-keyword, logical-map and var() pins below cover the expansion idiom.
string TailProbe284(string property, string initial, string keywords, char typed)
{
    if (typed == 'L') return "10px";
    if (typed == 'I') return "3";
    if (typed == 'N') return "0.5";
    if (typed == 'C') return "red";
    if (keywords.Length > 0) { foreach (var kw in keywords.Split('|')) if (kw != initial) return kw; return keywords.Split('|')[0]; }
    return "tail-probe";
}
string TailBad284(string keywords, char typed)
{
    if (keywords.Length > 0) return "not-a-tail-keyword";
    return typed switch { 'L' => "red", 'I' => "2.5", 'N' => "red", 'C' => "not-a-color", _ => "" };
}
int tailCount = 0;
foreach (var (tProperty, tInitial, tInherited, tKeywords, tTyped) in CssPropertyTail.Rows)
{
    var tSpecified = TailProbe284(tProperty, tInitial, tKeywords, tTyped);
    var tDoc = new BrowserDocument();
    var tRoot = tDoc.CreateElement("div"); tDoc.Insert(tDoc.DocumentNode, tRoot); tDoc.SetAttribute(tRoot, "id", "tp");
    var tKid = tDoc.CreateElement("span"); tDoc.Insert(tRoot, tKid);
    var tPlain = tDoc.CreateElement("div"); tDoc.Insert(tDoc.DocumentNode, tPlain); tDoc.SetAttribute(tPlain, "id", "tu");
    var tBadEl = tDoc.CreateElement("div"); tDoc.Insert(tDoc.DocumentNode, tBadEl); tDoc.SetAttribute(tBadEl, "id", "tb");
    var tBad = TailBad284(tKeywords, tTyped);
    var tSheet = CssStylesheetParser.Parse($"#tp {{ {tProperty}: {tSpecified} }} #tb {{ {tProperty}: {tBad} }}");
    var tStyles = Cascade.Compute(tDoc, [tSheet]);
    Check(tStyles[tRoot.Id].Get(tProperty) == tSpecified, $"284: {tProperty} stores its specified value ({tSpecified}, got {tStyles[tRoot.Id].Get(tProperty)})");
    string? tExpectUnset = tInitial.Length > 0 ? tInitial : null;
    Check(tStyles[tPlain.Id].Get(tProperty) == tExpectUnset, $"284: {tProperty} reports its initial when unset ({tExpectUnset ?? "absent"})");
    string? tExpectKid = tInherited ? tSpecified : tExpectUnset;
    Check(tStyles[tKid.Id].Get(tProperty) == tExpectKid, $"284: {tProperty} {(tInherited ? "inherits" : "does not inherit")} (kid got {tStyles[tKid.Id].Get(tProperty) ?? "absent"})");
    if (tBad.Length > 0) Check(tStyles[tBadEl.Id].Get(tProperty) == tExpectUnset, $"284: {tProperty} drops an invalid value to the initial ({tBad} -> {tStyles[tBadEl.Id].Get(tProperty) ?? "absent"})");
    tailCount++;
}
Check(tailCount == CssPropertyTail.Rows.Length && tailCount > 590, $"284: the tail loop covers every table row (n={tailCount})");
Console.WriteLine("CSS property-tail row checks passed");
// Section 284 hand pins: tail shorthand expansion, wide keywords, logical mapping, var() pending.
ComputedStyle TailStyle284(string css)
{
    var d = new BrowserDocument();
    var r = d.CreateElement("div"); d.Insert(d.DocumentNode, r); d.SetAttribute(r, "id", "t");
    return Cascade.Compute(d, [CssStylesheetParser.Parse(css)])[r.Id];
}
var tInset = TailStyle284("#t { inset: 1px 2px }");
Check(tInset.Get("top") == "1px" && tInset.Get("right") == "2px" && tInset.Get("bottom") == "1px" && tInset.Get("left") == "2px" && tInset.Get("inset") == "1px 2px", "284: inset fans out to the four physical offsets");
var tInset1 = TailStyle284("#t { inset: 5px }");
Check(tInset1.Get("top") == "5px" && tInset1.Get("right") == "5px" && tInset1.Get("bottom") == "5px" && tInset1.Get("left") == "5px", "284: inset with one value sets all four sides");
var tOver = TailStyle284("#t { overflow: hidden visible }");
Check(tOver.Get("overflow-x") == "hidden" && tOver.Get("overflow-y") == "visible", "284: overflow splits into x and y");
var tOver1 = TailStyle284("#t { overflow: clip }");
Check(tOver1.Get("overflow-x") == "clip" && tOver1.Get("overflow-y") == "clip", "284: a single overflow value sets both axes");
var tOverBad = TailStyle284("#t { overflow: banana }");
Check(tOverBad.Get("overflow") is null && tOverBad.Get("overflow-x") is null, "284: an invalid overflow keyword drops the whole declaration");
var tOver2 = TailStyle284("#t { overflow: hidden; overflow-x: scroll }");
Check(tOver2.Get("overflow-x") == "scroll" && tOver2.Get("overflow-y") == "hidden", "284: a later longhand beats the shorthand's reset");
var tOverScr = TailStyle284("#t { overflow-x: scroll }");
Check(tOverScr.Get("overflow-x") == "scroll" && tOverScr.Get("overflow") is null, "284: a bare longhand does not conjure the shorthand");
var tOs = TailStyle284("#t { overscroll-behavior: contain }");
Check(tOs.Get("overscroll-behavior-x") == "contain" && tOs.Get("overscroll-behavior-y") == "contain", "284: overscroll-behavior splits into x and y");
var tGap = TailStyle284("#t { gap: 10px 20px }");
Check(tGap.Get("row-gap") == "10px" && tGap.Get("column-gap") == "20px", "284: gap splits into row-gap and column-gap");
var tGap1 = TailStyle284("#t { gap: normal }");
Check(tGap1.Get("row-gap") == "normal" && tGap1.Get("column-gap") == "normal", "284: gap normal resets both gaps");
var tGridGap = TailStyle284("#t { grid-gap: 3px }");
Check(tGridGap.Get("row-gap") == "3px" && tGridGap.Get("column-gap") == "3px", "284: grid-gap aliases gap");
var tGridRowGap = TailStyle284("#t { grid-row-gap: 4px } #t { grid-column-gap: 5px }");
Check(tGridRowGap.Get("row-gap") == "4px" && tGridRowGap.Get("column-gap") == "5px", "284: grid-row-gap and grid-column-gap map singly");
var tSm = TailStyle284("#t { scroll-margin: 1px 2px 3px 4px }");
Check(tSm.Get("scroll-margin-top") == "1px" && tSm.Get("scroll-margin-right") == "2px" && tSm.Get("scroll-margin-bottom") == "3px" && tSm.Get("scroll-margin-left") == "4px", "284: scroll-margin fans out to physical sides");
var tSp = TailStyle284("#t { scroll-padding: 1px 2px }");
Check(tSp.Get("scroll-padding-top") == "1px" && tSp.Get("scroll-padding-right") == "2px" && tSp.Get("scroll-padding-bottom") == "1px" && tSp.Get("scroll-padding-left") == "2px", "284: scroll-padding fans out to physical sides");
var tSmB = TailStyle284("#t { scroll-margin-block: 5px }");
Check(tSmB.Get("scroll-margin-block-start") == "5px" && tSmB.Get("scroll-margin-block-end") == "5px", "284: scroll-margin-block splits start and end");
var tOcm = TailStyle284("#t { overflow-clip-margin: 5px }");
Check(tOcm.Get("overflow-clip-margin-top") == "5px" && tOcm.Get("overflow-clip-margin-right") == "5px" && tOcm.Get("overflow-clip-margin-bottom") == "5px" && tOcm.Get("overflow-clip-margin-left") == "5px", "284: overflow-clip-margin fans out");
var tPc = TailStyle284("#t { place-content: space-between center }");
Check(tPc.Get("align-content") == "space-between" && tPc.Get("justify-content") == "center", "284: place-content classifies block then inline axis");
var tPi = TailStyle284("#t { place-items: center }");
Check(tPi.Get("align-items") == "center" && tPi.Get("justify-items") == "center", "284: a single place-items value sets both axes");
var tPs = TailStyle284("#t { place-self: start end }");
Check(tPs.Get("align-self") == "start" && tPs.Get("justify-self") == "end", "284: place-self classifies block then inline axis");
var tTw = TailStyle284("#t { text-wrap: balance }");
Check(tTw.Get("text-wrap-mode") == "wrap" && tTw.Get("text-wrap-style") == "balance", "284: text-wrap splits mode and style with the mode default");
var tFs = TailStyle284("#t { font-synthesis: weight style }");
Check(tFs.Get("font-synthesis-weight") == "auto" && tFs.Get("font-synthesis-style") == "auto" && tFs.Get("font-synthesis-small-caps") == "none" && tFs.Get("font-synthesis-position") == "none", "284: font-synthesis turns named longhands on and the rest off");
var tTe = TailStyle284("#t { text-emphasis: filled red }");
Check(tTe.Get("text-emphasis-style") == "filled" && tTe.Get("text-emphasis-color") == "red", "284: text-emphasis splits style and color");
var tCont = TailStyle284("#t { container: myapp size }");
Check(tCont.Get("container-name") == "myapp" && tCont.Get("container-type") == "size", "284: container splits name and type");
var tCaret = TailStyle284("#t { caret: red bar }");
Check(tCaret.Get("caret-color") == "red" && tCaret.Get("caret-shape") == "bar", "284: caret splits color and shape");
var tAd = TailStyle284("#t { animation-delay: 1s 2s }");
Check(tAd.Get("animation-delay-start") == "1s" && tAd.Get("animation-delay-end") == "2s", "284: animation-delay splits start and end");
var tAr = TailStyle284("#t { animation-range: entry 50% }");
Check(tAr.Get("animation-range-start") == "entry" && tAr.Get("animation-range-end") == "50%", "284: animation-range splits start and end");
var tCis = TailStyle284("#t { contain-intrinsic-size: auto 100px }");
Check(tCis.Get("contain-intrinsic-width") == "auto" && tCis.Get("contain-intrinsic-height") == "100px", "284: contain-intrinsic-size splits width and height");
var tId = TailStyle284("#t { interest-delay: 0.3s }");
Check(tId.Get("interest-delay-start") == "0.3s" && tId.Get("interest-delay-end") == "0.3s", "284: interest-delay sets both ends");
var tLog1 = TailStyle284("#t { overflow-block: hidden }");
Check(tLog1.Get("overflow-y") == "hidden", "284: overflow-block maps to overflow-y under horizontal-tb");
var tLog2 = TailStyle284("#t { scroll-margin-block-start: 7px }");
Check(tLog2.Get("scroll-margin-top") == "7px", "284: scroll-margin-block-start maps to scroll-margin-top");
var tLog3 = TailStyle284("#t { background-position-inline: 20% }");
Check(tLog3.Get("background-position-x") == "20%", "284: background-position-inline maps to background-position-x");
var tLogRtlDoc = new BrowserDocument();
var tLogRtlRoot = tLogRtlDoc.CreateElement("div"); tLogRtlDoc.Insert(tLogRtlDoc.DocumentNode, tLogRtlRoot); tLogRtlDoc.SetAttribute(tLogRtlRoot, "id", "t");
var tLogRtlStyles = Cascade.Compute(tLogRtlDoc, [CssStylesheetParser.Parse("#t { direction: rtl; scroll-margin-inline-start: 9px }")]);
Check(tLogRtlStyles[tLogRtlRoot.Id].Get("scroll-margin-right") == "9px", "284: scroll-margin-inline-start maps to the right in rtl");
var tVarDoc = new BrowserDocument();
var tVarRoot = tVarDoc.CreateElement("div"); tVarDoc.Insert(tVarDoc.DocumentNode, tVarRoot); tVarDoc.SetAttribute(tVarRoot, "id", "t");
var tVarStyles = Cascade.Compute(tVarDoc, [CssStylesheetParser.Parse("#t { --o: hidden visible; overflow: var(--o) }")]);
Check(tVarStyles[tVarRoot.Id].Get("overflow-x") == "hidden" && tVarStyles[tVarRoot.Id].Get("overflow-y") == "visible", "284: a var()-valued overflow expands after substitution");
var tVarTDoc = new BrowserDocument();
var tVarTRoot = tVarTDoc.CreateElement("div"); tVarTDoc.Insert(tVarTDoc.DocumentNode, tVarTRoot); tVarTDoc.SetAttribute(tVarTRoot, "id", "t");
var tVarTStyles = Cascade.Compute(tVarTDoc, [CssStylesheetParser.Parse("#t { --x: 8px; scroll-margin-top: var(--x); z-index: var(--z, 4) }")]);
Check(tVarTStyles[tVarTRoot.Id].Get("scroll-margin-top") == "8px" && tVarTStyles[tVarTRoot.Id].Get("z-index") == "4", "284: var() on typed tail longhands substitutes instead of dropping");
var tInhDoc = new BrowserDocument();
var tInhRoot = tInhDoc.CreateElement("div"); tInhDoc.Insert(tInhDoc.DocumentNode, tInhRoot); tInhDoc.SetAttribute(tInhRoot, "id", "t");
var tInhKid = tInhDoc.CreateElement("span"); tInhDoc.Insert(tInhRoot, tInhKid);
var tInhStyles = Cascade.Compute(tInhDoc, [CssStylesheetParser.Parse("#t { inset: inherit; ruby-align: space-between; z-index: 5 }")]);
Check(tInhStyles[tInhRoot.Id].Get("top") is null, "284: inset inherit with no parent value removes the longhand");
Check(tInhStyles[tInhKid.Id].Get("ruby-align") == "space-between" && tInhStyles[tInhKid.Id].Get("z-index") == "auto", "284: an inherited tail property copies the parent; z-index does not");
var tInitDoc = new BrowserDocument();
var tInitRoot = tInitDoc.CreateElement("div"); tInitDoc.Insert(tInitDoc.DocumentNode, tInitRoot); tInitDoc.SetAttribute(tInitRoot, "id", "t");
var tInitStyles = Cascade.Compute(tInitDoc, [CssStylesheetParser.Parse("#t { z-index: initial; scroll-snap-stop: unset; ruby-align: initial }")]);
Check(tInitStyles[tInitRoot.Id].Get("z-index") == "auto" && tInitStyles[tInitRoot.Id].Get("scroll-snap-stop") == "normal" && tInitStyles[tInitRoot.Id].Get("ruby-align") == "space-around", "284: initial and unset resolve through the tail initial table");
// Section 284 FIX BATCH 2 hand pins: every expectation below is a literal
// from outside the table (a spec propdef or a Chrome 158 reading), one pin
// set per corrected row. TailKid284 sets a property on a parent and reads
// the child: a genuine inheritance probe, not a read of the table flag.
string? TailKid284(string property, string value)
{
    var d = new BrowserDocument();
    var r = d.CreateElement("div"); d.Insert(d.DocumentNode, r); d.SetAttribute(r, "id", "t");
    var k = d.CreateElement("span"); d.Insert(r, k);
    return Cascade.Compute(d, [CssStylesheetParser.Parse($"#t {{ {property}: {value} }}")])[k.Id].Get(property);
}
Check(TailStyle284("#t { color: red }").Get("contain-intrinsic-width") == "none", "284: unset contain-intrinsic-width reads none (css-sizing-4 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("contain-intrinsic-height") == "none", "284: unset contain-intrinsic-height reads none (css-sizing-4 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("contain-intrinsic-block-size") == "none", "284: unset contain-intrinsic-block-size reads none (css-sizing-4 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("contain-intrinsic-inline-size") == "none", "284: unset contain-intrinsic-inline-size reads none (css-sizing-4 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { contain-intrinsic-width: none }").Get("contain-intrinsic-width") == "none", "284: contain-intrinsic-width accepts its own initial none (css-sizing-4 Value auto? [ none | length ]; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("min-intrinsic-sizing") == "legacy", "284: unset min-intrinsic-sizing reads legacy (css-sizing-4 propdef Initial; Chrome 158 does not expose it)");
Check(TailStyle284("#t { min-intrinsic-sizing: zero-if-scroll }").Get("min-intrinsic-sizing") == "zero-if-scroll", "284: min-intrinsic-sizing takes zero-if-scroll (css-sizing-4 Value)");
Check(TailStyle284("#t { color: red }").Get("ruby-align") == "space-around", "284: unset ruby-align reads space-around (css-ruby-1 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("field-sizing") == "fixed", "284: unset field-sizing reads fixed (css-forms-1 propdef Initial; Chrome 158)");
Check(TailStyle284("#t { field-sizing: content }").Get("field-sizing") == "content", "284: field-sizing takes content (css-forms-1 Value fixed | content; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("mask-border-width") == "auto", "284: unset mask-border-width reads auto (webref css-masking-1 propdef Initial; Tier-A text is a moved stub; Chrome 158 does not expose it)");
Check(TailStyle284("#t { mask-border-width: 2px }").Get("mask-border-width") == "2px", "284: mask-border-width carries a length (webref css-masking-1 Value border-image-width)");
Check(TailStyle284("#t { color: red }").Get("position-visibility") == "anchor-visible", "284: unset position-visibility reads anchor-visible (css-anchor-position-1 propdef via webref; Chrome 158)");
Check(TailStyle284("#t { position-visibility: anchor-valid }").Get("position-visibility") == "anchor-valid", "284: position-visibility takes the current anchor-valid form (css-anchor-position-1 Value; Chrome 158 accepts it)");
Check(TailStyle284("#t { color: red }").Get("scroll-initial-target") == "none", "284: unset scroll-initial-target reads none (css-scroll-snap-2 propdef via webref; Chrome 158)");
Check(TailStyle284("#t { scroll-initial-target: nearest }").Get("scroll-initial-target") == "nearest", "284: scroll-initial-target takes nearest (css-scroll-snap-2 Value none | nearest; Chrome 158)");
Check(TailStyle284("#t { color: red }").Get("position-anchor") == "normal", "284: unset position-anchor reads normal (css-anchor-position-1 propdef via webref; Chrome 158)");
Check(TailStyle284("#t { position-anchor: match-parent }").Get("position-anchor") == "match-parent", "284: position-anchor takes match-parent (css-anchor-position-1 Value)");
Check(TailStyle284("#t { color: red }").Get("slider-orientation") == "auto", "284: unset slider-orientation reads auto (css-forms-1 propdef via webref; Chrome 158 does not expose it)");
Check(TailStyle284("#t { slider-orientation: top-to-bottom }").Get("slider-orientation") == "top-to-bottom", "284: slider-orientation takes top-to-bottom (css-forms-1 Value)");
Check(TailKid284("orphans", "5") == "5", "284: orphans inherits to the child (css-break-4 propdef Inherited: yes; Chrome 158 parent->child 5)");
Check(TailKid284("widows", "6") == "6", "284: widows inherits to the child (css-break-4 propdef Inherited: yes; Chrome 158 parent->child 6)");
Check(TailKid284("tab-size", "4") == "4", "284: tab-size inherits to the child (css-text-3 propdef Inherited: yes; Chrome 158 parent->child 4)");
Check(TailKid284("interpolate-size", "allow-keywords") == "allow-keywords", "284: interpolate-size inherits to the child (css-sizing-4 propdef Inherited: yes; Chrome 158)");
Check(TailKid284("text-shadow", "1px 1px red") == "1px 1px red", "284: text-shadow inherits to the child (css-text-decor-4 propdef Inherited: yes; Chrome 158 inherits)");
Check(TailKid284("text-decoration-skip-ink", "none") == "none", "284: text-decoration-skip-ink inherits to the child (css-text-decor-4 propdef Inherited: yes; Chrome 158)");
Check(TailKid284("accent-color", "red") == "red", "284: accent-color inherits to the child (css-ui-4 propdef Inherited: yes; Chrome 158)");
Check(TailKid284("caret-color", "red") == "red", "284: caret-color inherits to the child (css-ui-4 propdef Inherited: yes; Chrome 158)");
Check(TailKid284("caret-shape", "bar") == "bar", "284: caret-shape inherits to the child (css-ui-4 propdef Inherited: yes; Chrome 158 KID=bar)");
Check(TailKid284("scrollbar-color", "red blue") == "red blue", "284: scrollbar-color inherits to the child (css-scrollbars-1 propdef Inherited: yes; Chrome 158)");
Check(TailKid284("image-orientation", "flip") == "flip", "284: image-orientation inherits to the child (css-images-3 propdef Inherited: yes; Chrome 158 does not expose values)");
Check(TailKid284("dynamic-range-limit", "standard") == "standard", "284: dynamic-range-limit inherits to the child (css-color-hdr-1 propdef Inherited: yes; Chrome 158 KID=standard)");
Check(TailKid284("line-height-step", "5px") == "5px", "284: line-height-step inherits to the child (webref css-rhythm-1 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("image-animation", "none") == "none", "284: image-animation inherits to the child (webref css-image-animation-1 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("initial-letter-align", "hanging") == "hanging", "284: initial-letter-align inherits to the child (webref css-inline-3 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("initial-letter-wrap", "all") == "all", "284: initial-letter-wrap inherits to the child (webref css-inline-3 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("inline-sizing", "stretch") == "stretch", "284: inline-sizing inherits to the child (webref css-inline-3 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("line-fit-edge", "leading") == "leading", "284: line-fit-edge inherits to the child (webref css-inline-3 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("text-box-edge", "cap") == "cap", "284: text-box-edge inherits to the child (webref css-inline-3 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("box-snap", "center") == "center", "284: box-snap inherits to the child (webref css-line-grid-1 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("line-snap", "baseline") == "baseline", "284: line-snap inherits to the child (webref css-line-grid-1 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("block-ellipsis", "ellipsis") == "ellipsis", "284: block-ellipsis inherits to the child (Tier-A css-overflow-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("border-boundary", "display") == "display", "284: border-boundary inherits to the child (webref css-round-display-1 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("text-decoration-skip", "none") == "none", "284: text-decoration-skip inherits to the child (webref css-text-decor-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("line-padding", "3px") == "3px", "284: line-padding inherits to the child (webref css-text-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("word-space-transform", "none") == "none", "284: word-space-transform inherits to the child (webref css-text-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("font-synthesis", "none") == "none", "284: font-synthesis inherits to the child (Tier-A css-fonts-4 propdef Inherited: yes; Chrome 158 KID=none)");
Check(TailKid284("caret", "red") == "red", "284: caret inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 does not expose the shorthand)");
Check(TailKid284("caret-animation", "manual") == "manual", "284: caret-animation inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 KID=manual)");
Check(TailKid284("interactivity", "inert") == "inert", "284: interactivity inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 KID=inert)");
Check(TailKid284("interest-delay-end", "0.5s") == "0.5s", "284: interest-delay-end inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("interest-delay-start", "0.5s") == "0.5s", "284: interest-delay-start inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("window-drag", "drag") == "drag", "284: window-drag inherits to the child (webref css-ui-4 propdef Inherited: yes; Chrome 158 does not expose it)");
Check(TailKid284("text-group-align", "center") != "center", "284: text-group-align does not inherit to the child (webref css-text-4 propdef Inherited: no; Chrome 158 does not expose it)");
Console.WriteLine("CSS property-tail expansion checks passed");

// ---- Render-fixes tranche 2026-12-13 (engine arms; the paint-level
// arms live in browser Checks section 310). Fixtures are the Phase 0
// decisive shapes reduced to the engine: FixedMeasurer advances are
// 0.5em per character at the default 16px (8px/char). ----

// RF-D (Wikipedia user menu): an inline box's own horizontal padding
// belongs to its intrinsic width. The anchor's text measures 48px;
// with padding 0 4px the flex item must measure 56, not 48.
var rfDocD = new BrowserDocument();
var rfUl = rfDocD.CreateElement("ul"); rfDocD.Insert(rfDocD.DocumentNode, rfUl);
rfDocD.SetAttribute(rfUl, "style", "display: flex; margin: 0; padding: 0");
var rfLi = rfDocD.CreateElement("li"); rfDocD.Insert(rfUl, rfLi);
var rfA = rfDocD.CreateElement("a"); rfDocD.Insert(rfLi, rfA);
rfDocD.SetAttribute(rfA, "style", "padding: 0 4px");
rfDocD.Insert(rfA, rfDocD.CreateText("Donate"));
var rfStylesD = Cascade.Compute(rfDocD, CssStylesheet.CreateUserAgent());
var rfLayoutD = DocumentLayout.Layout(BoxGeneration.Generate(rfDocD, rfStylesD), rfStylesD, 800, new FixedMeasurer());
Check(Math.Abs(rfLayoutD.Fragments.First(f => f.SourceNodeId == rfA.Id).BorderBox.Width - 56) < 0.01, "RF-D: padded inline anchor's union fragment includes its own padding (want 56)");
Check(Math.Abs(rfLayoutD.Fragments.First(f => f.SourceNodeId == rfLi.Id && f.Text is null).BorderBox.Width - 56) < 0.01, "RF-D: flex item base size includes the inline child's padding (want 56)");

// RF-F2 (Debian 'The Community'): text-transform applies where text
// boxes materialise, so layout fragments carry the transformed text.
string RfTextOf(string style, string text)
{
    var d = new BrowserDocument();
    var div = d.CreateElement("div"); d.Insert(d.DocumentNode, div);
    d.SetAttribute(div, "style", style);
    d.Insert(div, d.CreateText(text));
    var s = Cascade.Compute(d, CssStylesheet.CreateUserAgent());
    var l = DocumentLayout.Layout(BoxGeneration.Generate(d, s), s, 800, new FixedMeasurer());
    return string.Join(" ", l.Fragments.Where(f => f.Text is not null).Select(f => f.Text));
}
Check(RfTextOf("text-transform: uppercase", "The Community") == "THE COMMUNITY", "RF-F2: uppercase transforms the laid-out text");
Check(RfTextOf("text-transform: lowercase", "The Community") == "the community", "RF-F2: lowercase transforms the laid-out text");
Check(RfTextOf("text-transform: capitalize", "the community hall") == "The Community Hall", "RF-F2: capitalize titlecases each word's first letter only");
Check(RfTextOf("", "The Community") == "The Community", "RF-F2: no transform leaves the text verbatim");
var rfDocP = new BrowserDocument();
var rfDivP = rfDocP.CreateElement("div"); rfDocP.Insert(rfDocP.DocumentNode, rfDivP);
rfDocP.SetAttribute(rfDivP, "class", "x");
var rfSheetP = CssStylesheetParser.Parse(".x::after { content: \"abc\"; text-transform: uppercase }");
var (rfElP, rfPseudoP) = Cascade.ComputeWithPseudos(rfDocP, [rfSheetP], new CssMediaContext(800, 600));
var rfBoxesP = BoxGeneration.Generate(rfDocP, rfElP, null, null, rfPseudoP);
Check(rfBoxesP.All.Any(b => b.Value.Text == "ABC"), "RF-F2: pseudo-element content text is transformed by the pseudo's text-transform");

// RF-F1 (Debian carousel, live :checked): with a live checkedness
// snapshot the selector answers from it; without one, from the
// checked attribute, as before.
var rfSheetF1 = CssStylesheetParser.Parse("#g2:checked ~ .ctrl #l1 { display: block } .ctrl label { display: none }");
BrowserDocument RfDocF1(bool withAttribute)
{
    var d = new BrowserDocument();
    var wrap = d.CreateElement("div"); d.Insert(d.DocumentNode, wrap);
    var g2 = d.CreateElement("input"); d.Insert(wrap, g2);
    d.SetAttribute(g2, "id", "g2"); d.SetAttribute(g2, "type", "radio"); d.SetAttribute(g2, "name", "g");
    if (withAttribute) d.SetAttribute(g2, "checked", "");
    var ctrl = d.CreateElement("div"); d.Insert(wrap, ctrl);
    d.SetAttribute(ctrl, "class", "ctrl");
    var l1 = d.CreateElement("label"); d.Insert(ctrl, l1); d.SetAttribute(l1, "id", "l1");
    var l2 = d.CreateElement("label"); d.Insert(ctrl, l2); d.SetAttribute(l2, "id", "l2");
    return d;
}
var rfDocF1a = RfDocF1(false);
var rfG2a = rfDocF1a.GetElementById("g2")!;
var rfL1a = rfDocF1a.GetElementById("l1")!;
Check(Cascade.Compute(rfDocF1a, [rfSheetF1])[rfL1a.Id].Get("display") == "none", "RF-F1: no snapshot and no attribute: the checked-gated label stays display:none");
var rfLiveF1 = Cascade.Compute(rfDocF1a, [rfSheetF1], null, new InteractionState(CheckedNodeIds: new HashSet<string> { rfG2a.Id }));
Check(rfLiveF1[rfL1a.Id].Get("display") == "block", "RF-F1: live snapshot checkedness flips the gated label to display:block");
Check(rfLiveF1[rfDocF1a.GetElementById("l2")!.Id].Get("display") == "none", "RF-F1: the ungated label stays display:none under the snapshot");
var rfDocF1b = RfDocF1(true);
Check(Cascade.Compute(rfDocF1b, [rfSheetF1])[rfDocF1b.GetElementById("l1")!.Id].Get("display") == "block", "RF-F1: the authored checked attribute still matches with no snapshot");

// RF-B (archives.gov stacking): the finished fragment list is in
// stacking order -- an in-flow relative z-index:2 box paints after
// (above) an abspos z-index:auto sibling; a negative z-index box
// paints before in-flow content; positive z-index beats z-auto
// regardless of tree order.
int RfFragIndex(LayoutResult layout, BrowserDocument.Node node) => layout.Fragments.ToList().FindIndex(f => f.SourceNodeId == node.Id && f.Text is null);
var rfDocB = new BrowserDocument();
var rfWrapB = rfDocB.CreateElement("div"); rfDocB.Insert(rfDocB.DocumentNode, rfWrapB);
rfDocB.SetAttribute(rfWrapB, "style", "position: relative; width: 200px; height: 40px");
var rfLabelB = rfDocB.CreateElement("label"); rfDocB.Insert(rfWrapB, rfLabelB);
rfDocB.SetAttribute(rfLabelB, "style", "position: absolute");
rfDocB.Insert(rfLabelB, rfDocB.CreateText("Search"));
var rfInputB = rfDocB.CreateElement("div"); rfDocB.Insert(rfWrapB, rfInputB);
rfDocB.SetAttribute(rfInputB, "style", "position: relative; z-index: 2; height: 20px");
var rfStylesB = Cascade.Compute(rfDocB, CssStylesheet.CreateUserAgent());
var rfLayoutB = DocumentLayout.Layout(BoxGeneration.Generate(rfDocB, rfStylesB), rfStylesB, 800, new FixedMeasurer());
Check(RfFragIndex(rfLayoutB, rfInputB) > RfFragIndex(rfLayoutB, rfLabelB), "RF-B: z-index:2 in-flow positioned box orders after the z-auto abspos label");
var rfDocB2 = new BrowserDocument();
var rfWrapB2 = rfDocB2.CreateElement("div"); rfDocB2.Insert(rfDocB2.DocumentNode, rfWrapB2);
rfDocB2.SetAttribute(rfWrapB2, "style", "position: relative; width: 200px");
var rfNegB2 = rfDocB2.CreateElement("div"); rfDocB2.Insert(rfWrapB2, rfNegB2);
rfDocB2.SetAttribute(rfNegB2, "style", "position: absolute; z-index: -1; width: 50px; height: 10px");
var rfFlowB2 = rfDocB2.CreateElement("div"); rfDocB2.Insert(rfWrapB2, rfFlowB2);
rfDocB2.SetAttribute(rfFlowB2, "style", "height: 10px");
var rfStylesB2 = Cascade.Compute(rfDocB2, CssStylesheet.CreateUserAgent());
var rfLayoutB2 = DocumentLayout.Layout(BoxGeneration.Generate(rfDocB2, rfStylesB2), rfStylesB2, 800, new FixedMeasurer());
Check(RfFragIndex(rfLayoutB2, rfNegB2) < RfFragIndex(rfLayoutB2, rfFlowB2), "RF-B: negative z-index orders before in-flow content");
var rfDocB3 = new BrowserDocument();
var rfWrapB3 = rfDocB3.CreateElement("div"); rfDocB3.Insert(rfDocB3.DocumentNode, rfWrapB3);
rfDocB3.SetAttribute(rfWrapB3, "style", "position: relative; width: 200px; height: 40px");
var rfHiB3 = rfDocB3.CreateElement("div"); rfDocB3.Insert(rfWrapB3, rfHiB3);
rfDocB3.SetAttribute(rfHiB3, "style", "position: absolute; z-index: 5; width: 50px; height: 10px");
var rfAutoB3 = rfDocB3.CreateElement("div"); rfDocB3.Insert(rfWrapB3, rfAutoB3);
rfDocB3.SetAttribute(rfAutoB3, "style", "position: absolute; width: 50px; height: 10px");
var rfStylesB3 = Cascade.Compute(rfDocB3, CssStylesheet.CreateUserAgent());
var rfLayoutB3 = DocumentLayout.Layout(BoxGeneration.Generate(rfDocB3, rfStylesB3), rfStylesB3, 800, new FixedMeasurer());
Check(RfFragIndex(rfLayoutB3, rfHiB3) > RfFragIndex(rfLayoutB3, rfAutoB3), "RF-B: positive z-index orders after a later z-auto sibling");

// RF-B2 (section 236 v8 regression): word fragments carry synthetic
// BoxIds ("<box>#<run>") that are not box-tree ids. Their stacking
// key must resolve through the named box -- an unresolved (empty)
// key sorted every word run before the root element, whose
// background then painted over the text whenever any positioned
// element activated the pass.
var rfDocB2w = new BrowserDocument();
var rfBodyB2w = rfDocB2w.CreateElement("body"); rfDocB2w.Insert(rfDocB2w.DocumentNode, rfBodyB2w);
var rfRelB2w = rfDocB2w.CreateElement("div"); rfDocB2w.Insert(rfBodyB2w, rfRelB2w);
rfDocB2w.SetAttribute(rfRelB2w, "style", "position: relative; height: 10px");
var rfCtlB2w = rfDocB2w.CreateElement("div"); rfDocB2w.Insert(rfBodyB2w, rfCtlB2w);
rfDocB2w.Insert(rfCtlB2w, rfDocB2w.CreateText("HH"));
var rfStylesB2w = Cascade.Compute(rfDocB2w, CssStylesheet.CreateUserAgent());
var rfLayoutB2w = DocumentLayout.Layout(BoxGeneration.Generate(rfDocB2w, rfStylesB2w), rfStylesB2w, 800, new FixedMeasurer());
var rfWordIdx = rfLayoutB2w.Fragments.ToList().FindIndex(f => f.Text == "HH");
Check(rfWordIdx > RfFragIndex(rfLayoutB2w, rfBodyB2w), "RF-B2: a word fragment never sorts before the root element's box");
Check(rfWordIdx > RfFragIndex(rfLayoutB2w, rfCtlB2w), "RF-B2: a word fragment sorts after its own element's box");
// Text inside the stacked control follows the same order: in the
// archives shape, the z-index:2 control's word run paints after
// (above) the abspos label's word run.
var rfDocB3w = new BrowserDocument();
var rfWrapB3w = rfDocB3w.CreateElement("div"); rfDocB3w.Insert(rfDocB3w.DocumentNode, rfWrapB3w);
rfDocB3w.SetAttribute(rfWrapB3w, "style", "position: relative; width: 200px; height: 40px");
var rfLabelB3w = rfDocB3w.CreateElement("label"); rfDocB3w.Insert(rfWrapB3w, rfLabelB3w);
rfDocB3w.SetAttribute(rfLabelB3w, "style", "position: absolute");
rfDocB3w.Insert(rfLabelB3w, rfDocB3w.CreateText("Search"));
var rfInputB3w = rfDocB3w.CreateElement("div"); rfDocB3w.Insert(rfWrapB3w, rfInputB3w);
rfDocB3w.SetAttribute(rfInputB3w, "style", "position: relative; z-index: 2; height: 20px");
rfDocB3w.Insert(rfInputB3w, rfDocB3w.CreateText("query"));
var rfStylesB3w = Cascade.Compute(rfDocB3w, CssStylesheet.CreateUserAgent());
var rfLayoutB3w = DocumentLayout.Layout(BoxGeneration.Generate(rfDocB3w, rfStylesB3w), rfStylesB3w, 800, new FixedMeasurer());
var rfFragListB3w = rfLayoutB3w.Fragments.ToList();
Check(rfFragListB3w.FindIndex(f => f.Text == "query") > rfFragListB3w.FindIndex(f => f.Text == "Search"), "RF-B2: the stacked control's text paints after the abspos label's text");

// RF-A (kernel.org weights, regression): the UA weight rules survive
// author rules that touch only font-family, and answer for td>strong
// and th without any author sheet.
var rfDocA = new BrowserDocument();
var rfH1A = rfDocA.CreateElement("h1"); rfDocA.Insert(rfDocA.DocumentNode, rfH1A);
var rfSheetA = CssStylesheetParser.Parse("h1 { font-family: Oswald, Arial, sans-serif }");
Check(Cascade.Compute(rfDocA, [CssStylesheet.CreateUserAgent(), rfSheetA])[rfH1A.Id].Get("font-weight") == "bold", "RF-A: UA h1 bold survives an author font-family-only rule");
var rfDocA2 = new BrowserDocument();
var rfTableA = rfDocA2.CreateElement("table"); rfDocA2.Insert(rfDocA2.DocumentNode, rfTableA);
var rfTrA = rfDocA2.CreateElement("tr"); rfDocA2.Insert(rfTableA, rfTrA);
var rfTdA = rfDocA2.CreateElement("td"); rfDocA2.Insert(rfTrA, rfTdA);
var rfStrongA = rfDocA2.CreateElement("strong"); rfDocA2.Insert(rfTdA, rfStrongA);
var rfThA = rfDocA2.CreateElement("th"); rfDocA2.Insert(rfTrA, rfThA);
var rfStylesA2 = Cascade.Compute(rfDocA2, CssStylesheet.CreateUserAgent());
Check(rfStylesA2[rfStrongA.Id].Get("font-weight") == "bold", "RF-A: UA b,strong bold answers for td>strong");
Check(rfStylesA2[rfThA.Id].Get("font-weight") == "bold", "RF-A: UA th bold answers");

// RF-G (python.org hero fallback, regression): the no-js chain --
// root class + descendant + child combinator + :first-child --
// beats the hiding rule for the first slide only.
var rfSheetG = CssStylesheetParser.Parse(".flex-slideshow .slides > li { display: none } .no-js .flex-slideshow .slides > li:first-child { display: block }");
(bool, List<string>) RfHeroG(bool noJs)
{
    var d = new BrowserDocument();
    var html = d.CreateElement("html"); d.Insert(d.DocumentNode, html);
    if (noJs) d.SetAttribute(html, "class", "no-js");
    var section = d.CreateElement("section"); d.Insert(html, section);
    var hero = d.CreateElement("div"); d.Insert(section, hero); d.SetAttribute(hero, "class", "flex-slideshow");
    var ul = d.CreateElement("ul"); d.Insert(hero, ul); d.SetAttribute(ul, "class", "slides");
    var ids = new List<string>();
    for (int i = 0; i < 3; i++) { var li = d.CreateElement("li"); d.Insert(ul, li); ids.Add(li.Id); }
    var s = Cascade.Compute(d, [CssStylesheet.CreateUserAgent(), rfSheetG]);
    return (noJs, ids.Select(id => s[id].Get("display") ?? "").ToList());
}
var (rfNoJsG, rfDispG) = RfHeroG(true);
Check(rfDispG[0] == "block" && rfDispG[1] == "none" && rfDispG[2] == "none", "RF-G: no-js fallback shows exactly the first slide");
var (_, rfDispG2) = RfHeroG(false);
Check(rfDispG2.All(x => x == "none"), "RF-G: without the root class every slide stays hidden");

// RF-E (Wikipedia pulsating dot, regression): var() with a fallback
// resolves inside a pseudo-element's computed style.
var rfDocE = new BrowserDocument();
var rfLiE = rfDocE.CreateElement("li"); rfDocE.Insert(rfDocE.DocumentNode, rfLiE);
rfDocE.SetAttribute(rfLiE, "class", "dot");
var rfSheetE = CssStylesheetParser.Parse(".dot::after { content: \"\"; background-color: var(--background-color-progressive, #36c) }");
var (_, rfPseudoE) = Cascade.ComputeWithPseudos(rfDocE, [rfSheetE], new CssMediaContext(1280, 800));
Check(rfPseudoE[rfLiE.Id + "::after"].Get("background-color") == "#36c", "RF-E: var() fallback resolves inside ::after");

// ---- Render-fixes batch 2, 2026-12-13 (engine arms; the paint-level
// arms live in browser Checks section 311). ----

// RF2-H1 (GOV.UK button): the text-run color seed must survive the
// anonymous/inline path under an inline-block element -- the button's
// own color reaches its text fragments even with a ::before sibling.
var rf2DocH1 = new BrowserDocument();
var rf2BodyH1 = rf2DocH1.CreateElement("body"); rf2DocH1.Insert(rf2DocH1.DocumentNode, rf2BodyH1);
var rf2BtnH1 = rf2DocH1.CreateElement("button"); rf2DocH1.Insert(rf2BodyH1, rf2BtnH1);
rf2DocH1.SetAttribute(rf2BtnH1, "class", "govuk-button");
rf2DocH1.Insert(rf2BtnH1, rf2DocH1.CreateText("Continue"));
var rf2SheetH1 = CssStylesheetParser.Parse(".govuk-button{display:inline-block;position:relative;color:#fff} .govuk-button::before{content:\"\";display:block;position:absolute;left:0;top:0;width:10px;height:10px}");
var (rf2ElH1, rf2PseudoH1) = Cascade.ComputeWithPseudos(rf2DocH1, [CssStylesheet.CreateUserAgent(), rf2SheetH1], CssMediaContext.Default);
var rf2MergedH1 = new Dictionary<string, ComputedStyle>(rf2ElH1);
foreach (var (k, v) in rf2PseudoH1) rf2MergedH1[k] = v;
var rf2LayoutH1 = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocH1, rf2ElH1, null, null, rf2PseudoH1), rf2MergedH1, 800, new FixedMeasurer());
Check(rf2LayoutH1.Fragments.FirstOrDefault(f => f.Text == "Continue")?.Color == "#fff", "RF2-H1: inline-block button's text fragment carries the button's color through the anonymous path");

// RF2-I1 (MDN light-dark()): resolved per element against its
// computed color-scheme; the scheme inherits to descendants.
var rf2DocI1 = new BrowserDocument();
var rf2HeroI1 = rf2DocI1.CreateElement("div"); rf2DocI1.Insert(rf2DocI1.DocumentNode, rf2HeroI1);
rf2DocI1.SetAttribute(rf2HeroI1, "style", "color-scheme: dark; background-color: light-dark(#eeeeee, #111111); color: light-dark(#222222, #ffffff)");
var rf2KidI1 = rf2DocI1.CreateElement("div"); rf2DocI1.Insert(rf2HeroI1, rf2KidI1);
rf2DocI1.SetAttribute(rf2KidI1, "style", "background-color: light-dark(#eeeeee, #333333)");
var rf2PlainI1 = rf2DocI1.CreateElement("div"); rf2DocI1.Insert(rf2DocI1.DocumentNode, rf2PlainI1);
rf2DocI1.SetAttribute(rf2PlainI1, "style", "background-color: light-dark(#eeeeee, #111111)");
var rf2StylesI1 = Cascade.Compute(rf2DocI1, [CssStylesheet.CreateUserAgent()]);
Check(rf2StylesI1[rf2HeroI1.Id].Get("background-color") == "#111111", "RF2-I1: color-scheme:dark picks the dark arm of light-dark()");
Check(rf2StylesI1[rf2HeroI1.Id].Get("color") == "#ffffff", "RF2-I1: light-dark() resolves in the color property too");
Check(rf2StylesI1[rf2KidI1.Id].Get("background-color") == "#333333", "RF2-I1: a child inherits the subtree's color-scheme for its own light-dark()");
Check(rf2StylesI1[rf2PlainI1.Id].Get("background-color") == "light-dark(#eeeeee, #111111)", "RF2-I1: no scheme keeps the raw light-dark() computed form (the light arm is the parse-time default)");

// RF2-GRID (MDN named lines + J4): named template lines resolve as
// placement values on both axes, negative line numbers count from
// the explicit grid's end, and justify-self positions the item in
// its area.
var rf2DocG = new BrowserDocument();
var rf2GridG = rf2DocG.CreateElement("div"); rf2DocG.Insert(rf2DocG.DocumentNode, rf2GridG);
rf2DocG.SetAttribute(rf2GridG, "style", "display:grid;width:500px;grid-template-columns:[full-start] 100px [content-start] 300px [content-end] 100px [full-end];grid-template-rows:[button-row] 50px [other-row] 50px;margin:0");
var rf2ItemG = rf2DocG.CreateElement("div"); rf2DocG.Insert(rf2GridG, rf2ItemG);
rf2DocG.SetAttribute(rf2ItemG, "style", "grid-column: content-start / content-end; grid-row: button-row; height:20px");
var rf2Item2G = rf2DocG.CreateElement("div"); rf2DocG.Insert(rf2GridG, rf2Item2G);
rf2DocG.SetAttribute(rf2Item2G, "style", "grid-column: 1 / -1; grid-row: other-row; width:100px; height:20px; justify-self:end");
var rf2StylesG = Cascade.Compute(rf2DocG, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutG = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocG, rf2StylesG), rf2StylesG, 800, new FixedMeasurer());
var rf2FragG = rf2LayoutG.Fragments.First(f => f.SourceNodeId == rf2ItemG.Id && f.Text is null);
Check(Math.Abs(rf2FragG.BorderBox.X - 100) < 0.01 && Math.Abs(rf2FragG.BorderBox.Width - 300) < 0.01 && Math.Abs(rf2FragG.BorderBox.Y) < 0.01, "RF2-GRID: content-start / content-end placement lands on the named lines (want x=100 w=300 y=0)");
var rf2Frag2G = rf2LayoutG.Fragments.First(f => f.SourceNodeId == rf2Item2G.Id && f.Text is null);
Check(Math.Abs(rf2Frag2G.BorderBox.X - 400) < 0.01 && Math.Abs(rf2Frag2G.BorderBox.Y - 50) < 0.01, "RF2-GRID: 1 / -1 spans the explicit grid and justify-self:end right-aligns in the area (want x=400 y=50)");

// RF2-GRID2 (MDN's real first track): math functions are valid
// track sizes -- max(1rem, calc(50vw - 720px + 1rem)) must resolve
// instead of throwing the whole template into the fallback, and
// clamp()/calc() work as minmax() ends.
var rf2DocG2 = new BrowserDocument();
var rf2GridG2 = rf2DocG2.CreateElement("div"); rf2DocG2.Insert(rf2DocG2.DocumentNode, rf2GridG2);
rf2DocG2.SetAttribute(rf2GridG2, "style", "display:grid;margin:0;grid-template-columns:[full-start] max(1rem, calc(50vw - 720px + 1rem)) [content-start] 300px [content-end] 100px [full-end]");
var rf2ItemG2 = rf2DocG2.CreateElement("div"); rf2DocG2.Insert(rf2GridG2, rf2ItemG2);
rf2DocG2.SetAttribute(rf2ItemG2, "style", "grid-column: content-start / content-end; height:20px");
var rf2StylesG2 = Cascade.Compute(rf2DocG2, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutG2 = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocG2, rf2StylesG2), rf2StylesG2, 1280, new FixedMeasurer());
var rf2FragG2 = rf2LayoutG2.Fragments.First(f => f.SourceNodeId == rf2ItemG2.Id && f.Text is null);
Check(Math.Abs(rf2FragG2.BorderBox.X - 16) < 0.01 && Math.Abs(rf2FragG2.BorderBox.Width - 300) < 0.01, "RF2-GRID2: max(1rem, calc(50vw - 720px + 1rem)) resolves to 16 at a 1280 viewport and the named-line item lands after it");
var rf2DocG3 = new BrowserDocument();
var rf2GridG3 = rf2DocG3.CreateElement("div"); rf2DocG3.Insert(rf2DocG3.DocumentNode, rf2GridG3);
rf2DocG3.SetAttribute(rf2GridG3, "style", "display:grid;margin:0;width:800px;grid-template-columns:clamp(100px, 20vw, 180px) minmax(calc(10px + 5px), 1fr)");
var rf2AG3 = rf2DocG3.CreateElement("div"); rf2DocG3.Insert(rf2GridG3, rf2AG3);
rf2DocG3.SetAttribute(rf2AG3, "style", "grid-column:1;height:10px");
var rf2BG3 = rf2DocG3.CreateElement("div"); rf2DocG3.Insert(rf2GridG3, rf2BG3);
rf2DocG3.SetAttribute(rf2BG3, "style", "grid-column:2;height:10px");
var rf2StylesG3 = Cascade.Compute(rf2DocG3, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutG3 = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocG3, rf2StylesG3), rf2StylesG3, 1280, new FixedMeasurer());
Check(Math.Abs(rf2LayoutG3.Fragments.First(f => f.SourceNodeId == rf2AG3.Id && f.Text is null).BorderBox.Width - 180) < 0.01, "RF2-GRID2: clamp(100px, 20vw, 180px) caps at 180 at a 1280 viewport");
Check(Math.Abs(rf2LayoutG3.Fragments.First(f => f.SourceNodeId == rf2BG3.Id && f.Text is null).BorderBox.Width - 620) < 0.01, "RF2-GRID2: minmax(calc(10px + 5px), 1fr) takes the remaining 620");

// RF2-K2 (NASA hero overlay): z-index applies to a static flex item;
// its subtree orders above a positioned z-auto background image in
// the fragment list.
var rf2DocK2 = new BrowserDocument();
var rf2BodyK2 = rf2DocK2.CreateElement("body"); rf2DocK2.Insert(rf2DocK2.DocumentNode, rf2BodyK2);
var rf2SlideK2 = rf2DocK2.CreateElement("div"); rf2DocK2.Insert(rf2BodyK2, rf2SlideK2);
rf2DocK2.SetAttribute(rf2SlideK2, "style", "position:relative;z-index:999;width:600px;height:300px");
var rf2FgK2 = rf2DocK2.CreateElement("div"); rf2DocK2.Insert(rf2SlideK2, rf2FgK2);
rf2DocK2.SetAttribute(rf2FgK2, "style", "position:absolute;left:0;top:0;width:300px;height:200px;display:flex;flex-direction:column");
var rf2InnerK2 = rf2DocK2.CreateElement("div"); rf2DocK2.Insert(rf2FgK2, rf2InnerK2);
rf2DocK2.SetAttribute(rf2InnerK2, "style", "display:flex;z-index:400");
rf2DocK2.Insert(rf2InnerK2, rf2DocK2.CreateText("Working"));
var rf2FigK2 = rf2DocK2.CreateElement("figure"); rf2DocK2.Insert(rf2SlideK2, rf2FigK2);
rf2DocK2.SetAttribute(rf2FigK2, "style", "position:absolute;left:0;top:0;width:600px;height:300px;margin:0");
var rf2ImgK2 = rf2DocK2.CreateElement("img"); rf2DocK2.Insert(rf2FigK2, rf2ImgK2);
rf2DocK2.SetAttribute(rf2ImgK2, "style", "position:absolute;left:0;top:0;width:600px;height:300px");
var rf2StylesK2 = Cascade.Compute(rf2DocK2, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutK2 = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocK2, rf2StylesK2), rf2StylesK2, 800, new FixedMeasurer());
var rf2ListK2 = rf2LayoutK2.Fragments.ToList();
int rf2ImgIdxK2 = rf2ListK2.FindIndex(f => f.SourceNodeId == rf2ImgK2.Id && f.Text is null);
int rf2TextIdxK2 = rf2ListK2.FindIndex(f => f.Text == "Working");
Check(rf2ImgIdxK2 >= 0 && rf2TextIdxK2 > rf2ImgIdxK2, "RF2-K2: the z-index:400 flex item's text orders after (above) the absolute background img");

// RF2-K2B (NASA scrim residual): the slide's z-200 scrim is a direct
// child of the z-999 slide; the z-400 flex item reaches the slide's
// stacking context through a transparent absolute z-auto wrapper, so
// the headline must order above the scrim (and the scrim above the
// background img). Pre-fix the chain model buried the 400 under the
// wrapper's (2,0) step and the scrim painted over the text.
var rf2DocK2B = new BrowserDocument();
var rf2BodyK2B = rf2DocK2B.CreateElement("body"); rf2DocK2B.Insert(rf2DocK2B.DocumentNode, rf2BodyK2B);
var rf2SlideK2B = rf2DocK2B.CreateElement("div"); rf2DocK2B.Insert(rf2BodyK2B, rf2SlideK2B);
rf2DocK2B.SetAttribute(rf2SlideK2B, "style", "position:relative;z-index:999;width:600px;height:300px");
var rf2FgK2B = rf2DocK2B.CreateElement("div"); rf2DocK2B.Insert(rf2SlideK2B, rf2FgK2B);
rf2DocK2B.SetAttribute(rf2FgK2B, "style", "position:absolute;left:0;top:0;width:300px;height:200px;display:flex;flex-direction:column");
var rf2InnerK2B = rf2DocK2B.CreateElement("div"); rf2DocK2B.Insert(rf2FgK2B, rf2InnerK2B);
rf2DocK2B.SetAttribute(rf2InnerK2B, "style", "display:flex;z-index:400");
rf2DocK2B.Insert(rf2InnerK2B, rf2DocK2B.CreateText("Working"));
var rf2ScrimK2B = rf2DocK2B.CreateElement("div"); rf2DocK2B.Insert(rf2SlideK2B, rf2ScrimK2B);
rf2DocK2B.SetAttribute(rf2ScrimK2B, "style", "position:absolute;left:0;top:0;width:600px;height:300px;z-index:200;background:#000");
var rf2FigK2B = rf2DocK2B.CreateElement("figure"); rf2DocK2B.Insert(rf2SlideK2B, rf2FigK2B);
rf2DocK2B.SetAttribute(rf2FigK2B, "style", "position:absolute;left:0;top:0;width:600px;height:300px;margin:0");
var rf2ImgK2B = rf2DocK2B.CreateElement("img"); rf2DocK2B.Insert(rf2FigK2B, rf2ImgK2B);
rf2DocK2B.SetAttribute(rf2ImgK2B, "style", "position:absolute;left:0;top:0;width:600px;height:300px");
var rf2StylesK2B = Cascade.Compute(rf2DocK2B, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutK2B = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocK2B, rf2StylesK2B), rf2StylesK2B, 800, new FixedMeasurer());
var rf2ListK2B = rf2LayoutK2B.Fragments.ToList();
int rf2ImgIdxK2B = rf2ListK2B.FindIndex(f => f.SourceNodeId == rf2ImgK2B.Id && f.Text is null);
int rf2ScrimIdxK2B = rf2ListK2B.FindIndex(f => f.SourceNodeId == rf2ScrimK2B.Id && f.Text is null);
int rf2TextIdxK2B = rf2ListK2B.FindIndex(f => f.Text == "Working");
Check(rf2ImgIdxK2B >= 0 && rf2ScrimIdxK2B > rf2ImgIdxK2B, "RF2-K2B: the z-200 scrim orders after (above) the absolute background img");
Check(rf2TextIdxK2B > rf2ScrimIdxK2B, "RF2-K2B: the z-400 flex item's text orders after (above) the z-200 scrim, hoisted through the z-auto wrapper");

// RF2-K2C (control): in-flow text directly inside the same z-auto
// wrapper, with no participating descendant, still paints WITH the
// wrapper -- below the z-200 scrim.
var rf2DocK2C = new BrowserDocument();
var rf2BodyK2C = rf2DocK2C.CreateElement("body"); rf2DocK2C.Insert(rf2DocK2C.DocumentNode, rf2BodyK2C);
var rf2SlideK2C = rf2DocK2C.CreateElement("div"); rf2DocK2C.Insert(rf2BodyK2C, rf2SlideK2C);
rf2DocK2C.SetAttribute(rf2SlideK2C, "style", "position:relative;z-index:999;width:600px;height:300px");
var rf2FgK2C = rf2DocK2C.CreateElement("div"); rf2DocK2C.Insert(rf2SlideK2C, rf2FgK2C);
rf2DocK2C.SetAttribute(rf2FgK2C, "style", "position:absolute;left:0;top:0;width:300px;height:200px");
rf2DocK2C.Insert(rf2FgK2C, rf2DocK2C.CreateText("Plain"));
var rf2ScrimK2C = rf2DocK2C.CreateElement("div"); rf2DocK2C.Insert(rf2SlideK2C, rf2ScrimK2C);
rf2DocK2C.SetAttribute(rf2ScrimK2C, "style", "position:absolute;left:0;top:0;width:600px;height:300px;z-index:200;background:#000");
var rf2StylesK2C = Cascade.Compute(rf2DocK2C, [CssStylesheet.CreateUserAgent()]);
var rf2LayoutK2C = DocumentLayout.Layout(BoxGeneration.Generate(rf2DocK2C, rf2StylesK2C), rf2StylesK2C, 800, new FixedMeasurer());
var rf2ListK2C = rf2LayoutK2C.Fragments.ToList();
int rf2ScrimIdxK2C = rf2ListK2C.FindIndex(f => f.SourceNodeId == rf2ScrimK2C.Id && f.Text is null);
int rf2TextIdxK2C = rf2ListK2C.FindIndex(f => f.Text == "Plain");
Check(rf2TextIdxK2C >= 0 && rf2ScrimIdxK2C > rf2TextIdxK2C, "RF2-K2C: in-flow text inside a z-auto wrapper orders before (below) the z-200 scrim");
Console.WriteLine("Render-fixes tranche (RF + RF2) checks passed");

sealed class FaceMeasurer : ITextMeasurer
{
    public List<FontFace> Seen=[];
    public TextMeasure Measure(string text,double fontSize)=>new(new(text.Length*fontSize*0.5,fontSize*1.2),fontSize);
    public TextMeasure Measure(string text,double fontSize,FontFace face){Seen.Add(face);return Measure(text,fontSize);}
}

sealed class FakeControls : IControlInfoProvider
{
    public ControlMetrics? GetControlMetrics(string sourceNodeId, ControlKind kind, double fontSize, FontFace face, double? lineHeightPx) => kind switch
    {
        ControlKind.TextInput => new ControlMetrics(100, 22, 16),
        ControlKind.Checkbox or ControlKind.Radio => new ControlMetrics(13, 13, BorderBox: true),
        ControlKind.TextArea => new ControlMetrics(120, 40, 16),
        ControlKind.Select => new ControlMetrics(90, 24, 17, BorderBox: true),
        ControlKind.Range => new ControlMetrics(120, 20, BorderBox: true),
        ControlKind.Color => new ControlMetrics(58, 23, BorderBox: true),
        ControlKind.File => new ControlMetrics(160, 24, 17),
        ControlKind.ImageButton => new ControlMetrics(24, 24),
        ControlKind.Hidden => new ControlMetrics(0, 0),
        _ => new ControlMetrics(80, 24, 16, BorderBox: true),
    };
}


sealed class FixedMeasurer : ITextMeasurer
{
    public TextMeasure Measure(string text,double fontSize)=>new(new(text.Length*fontSize*0.5,fontSize*1.2),fontSize);
    public System.Collections.Generic.IReadOnlyList<double>? ClusterAdvances(string text,double fontSize,FontFace face){var a=new double[text.Length];for(int i=0;i<a.Length;i++)a[i]=fontSize*0.5;return a;}
}

/// <summary>FixedMeasurer with kerning: every adjacent "aa" pair pulls
/// 3px out of the shaped advance, so a whole word measures less than
/// the sum of its characters measured separately.</summary>
sealed class KernMeasurer : ITextMeasurer
{
    public TextMeasure Measure(string text,double fontSize)
    {
        int pairs=0;for(int i=0;i+1<text.Length;i++)if(text[i]=='a'&&text[i+1]=='a')pairs++;
        return new(new(text.Length*fontSize*0.5-pairs*3,fontSize*1.2),fontSize);
    }
}

/// <summary>A stand-in bidi resolver for engine checks: Arabic-script
/// characters are strong RTL (level 1), everything else is level 0 in an
/// LTR paragraph and level 2 (embedded LTR) in an RTL one; Auto resolves
/// by the first letter. Neutrals (spaces) between two strong characters
/// of the same direction take that direction's level (UAX #9 N1,
/// simplified — digits count as L). The real resolver is ICU, tested in
/// the host.</summary>
sealed class FakeBidi : IBidiResolver
{
    public BidiResult Resolve(string text,BidiParagraphDirection direction)
    {
        static bool IsR(char c)=>c is >= '\u0600' and <= '\u06FF';
        static bool IsStrong(char c)=>char.IsLetter(c)||char.IsDigit(c);
        var firstLetter=text.FirstOrDefault(char.IsLetter);
        bool rtl=direction==BidiParagraphDirection.RightToLeft||(direction==BidiParagraphDirection.Auto&&IsR(firstLetter));
        byte Base()=>rtl?(byte)1:(byte)0;
        byte StrongLevel(char c)=>IsR(c)?(byte)1:rtl?(byte)2:(byte)0;
        var levels=new byte[text.Length];
        for(int i=0;i<text.Length;i++) levels[i]=IsStrong(text[i])?StrongLevel(text[i]):Base();
        for(int i=0;i<text.Length;i++)
        {
            if(IsStrong(text[i]))continue;
            int p=i-1;while(p>=0&&!IsStrong(text[p]))p--;
            int n=i+1;while(n<text.Length&&!IsStrong(text[n]))n++;
            if(p>=0&&n<text.Length&&IsR(text[p])==IsR(text[n])) levels[i]=StrongLevel(text[p]);
        }
        return new(rtl,levels);
    }
}

sealed class TestHtmlParser(bool fail=false) : IHtmlByteParser
{
    public ParsedHtml Parse(ReadOnlyMemory<byte> bytes,string? encodingOverride)
    {
        if(fail)throw new InvalidOperationException("parse failed");
        if(bytes.Length!=2||encodingOverride!="windows-1252")throw new Exception("parser inputs");
        return new([new(ImportedHtmlKind.Doctype),new(ImportedHtmlKind.Element,"div",Attributes:[new("ID","x")],Children:[new(ImportedHtmlKind.Text,Text:"hello")]),new(ImportedHtmlKind.Template,"template",Children:[new(ImportedHtmlKind.Text,Text:"inert")])],[]);
    }
}


sealed class TestImages : IImageInfoProvider
{
    public (double Width, double Height)? GetIntrinsicSize(string sourceNodeId) => (200, 100);
}

sealed class TestSurface : IViewportSurface<string>
{
    public bool Scrollable;public Rect Extent;public Point Offset;public Dictionary<string,Rect> Applied=new();
    public void SetViewport(Rect viewport,bool scrollable){Scrollable=scrollable;}
    public void SetContentExtent(Rect extent){Extent=extent;}
    public void SetElement(string element,Rect layout,AffineTransform transform,Point contentOrigin){Applied[element]=layout;}
    public Point GetScrollOffset()=>Offset;
    public void SetScrollOffset(Point offset){Offset=offset;}
}

sealed class CountingSurface : IViewportSurface<string>
{
    public int ElementSets;public Rect Extent;public Point Offset;
    public void SetViewport(Rect viewport,bool scrollable){}
    public void SetContentExtent(Rect extent){Extent=extent;}
    public void SetElement(string element,Rect layout,AffineTransform transform,Point contentOrigin){ElementSets++;}
    public Point GetScrollOffset()=>Offset;
    public void SetScrollOffset(Point offset){Offset=offset;}
}

sealed class StubSvgGeometry : ISvgGeometryProvider
{
    public Rect? GetLocalBounds(BrowserDocument document, BrowserDocument.Node node, IReadOnlyDictionary<string, ComputedStyle> styles) =>
        node.Name == "path" ? new Rect(10, 10, 20, 20) : null;
}
