/* NCTG preset GUIs — rig functions place controls via the api given by
 * the builder: { place(kind,x,y,w,h,quiet,extra), stage }. Classic script. */
var NCTPresets = (function () {
  function rigStarter(api) {
    api.stage.w = 900; api.stage.h = 640;
    api.place("fader", 24, 24, 90, 270, true);
    api.place("knob", 130, 24, 110, 140, true);
    api.place("vu", 260, 24, 64, 200, true);
    api.place("smr", 340, 24, 150, 44, true);
    api.place("pad", 340, 90, 110, 130, true);
    api.place("tr", 24, 310, 500, 220, true);
    api.place("adsr", 540, 310, 340, 210, true);
    var L = api.place("flowbox", 560, 80, 320, 190, true);
    api.place("trim", 0, 0, 220, 56, true, { parent: L.id });
    api.place("segm", 0, 0, 280, 52, true, { parent: L.id });
  }
  function rigMixer(api) {
    api.stage.w = 940; api.stage.h = 640;
    var ch = api.place("columnsbox", 24, 24, 640, 240, true);
    for (var i = 0; i < 8; i++) api.place("fader", 0, 0, 140, 200, true, { parent: ch.id });
    var gt = api.place("flowbox", 680, 24, 236, 200, true);
    for (var j = 0; j < 8; j++) api.place("smr", 0, 0, 150, 44, true, { parent: gt.id });
    api.place("wave", 24, 496, 340, 110, true);
    api.place("scrub", 380, 496, 200, 64, true);
  }
  function rigMagazine(api) {
    api.stage.w = 940; api.stage.h = 1080;
    api.place("headline", 24, 16, 892, 60, true, { text: "THE GUIDELINE GAZETTE" });
    api.place("imagewell", 24, 92, 640, 360, true, { aspect: "16:9" });
    var cols = api.place("columnsbox", 24, 468, 640, 200, true);
    api.place("bodytext", 0, 0, 300, 190, true, { parent: cols.id,
      text: "Every element on this page is attached to a named guideline. The masthead spans the grid, the hero image keeps its aspect, and the article flows around nothing at all." });
    api.place("bodytext", 0, 0, 300, 190, true, { parent: cols.id,
      text: "When the viewport narrows, the engine swaps the scaffold set instead of squeezing the layout. Columns drop from twelve to four, the sidebar stacks below, and no box ever overflows." });
    api.place("headline", 24, 712, 640, 50, true, { text: "One engine, every layout." });
    var cols2 = api.place("columnsbox", 24, 778, 640, 260, true);
    api.place("imagewell", 0, 0, 300, 225, true, { parent: cols2.id, aspect: "4:3" });
    api.place("bodytext", 0, 0, 300, 130, true, { parent: cols2.id,
      text: "Images are measured like text. An aspect box is computed from the column width, fed in as an ordinary size." });
    api.place("bodytext", 680, 92, 236, 320, true, { text: "SIDENOTE — pinned to the margin. Print rhythm, guideline grid, no floating boxes." });
  }
  return [
    { id: "starter", label: "Starter Builder", rig: rigStarter },
    { id: "mixer", label: "Mixer Console", rig: rigMixer },
    { id: "magazine", label: "Magazine Spread", rig: rigMagazine },
  ];
})();
