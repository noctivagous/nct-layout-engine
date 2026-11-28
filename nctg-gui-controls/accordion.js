/* Stateful inspector accordion with injectable refresh callback. */
var NCTBuilderAccordion = (function () {
  function create(onRefresh) {
  // accordion primitive: vertical/horizontal sections, single/multi open.
  // section: {id, title, summary, build(body)}. Open state lives here
  // (module scope) so refreshInspector rebuilds keep it.
  var accClosed = {}; // multi-open: ids explicitly closed (absent = open)
  var accSingle; // single-open: id open; null = explicitly all closed; undefined = never chosen (default: first)
  // pure: open-set array after clicking id under mode ("single"|"multiple")
  function accResolve(openArr, id, mode) {
    var has = openArr.indexOf(id) >= 0;
    if (mode === "single") return (has && openArr.length === 1) ? [] : [id];
    if (has) return openArr.filter(function (x) { return x !== id; });
    return openArr.concat([id]);
  }
  function accIds(sections) { return sections.map(function (s) { return s.id; }); }
  function accOpen(sections, mode) {
    var ids = accIds(sections);
    if (mode === "single") {
      if (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) >= 0) return [accSingle];
      if (accSingle === null) return [];
      return ids.length ? [ids[0]] : [];
    }
    return ids.filter(function (id) { return !accClosed[id]; });
  }
  function accToggle(sections, id, mode, onToggle) {
    var ids = accIds(sections);
    if (mode === "single") {
      var cur = (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) >= 0) ? [accSingle]
        : (accSingle === null ? [] : (ids.length ? [ids[0]] : []));
      var nx = accResolve(cur, id, mode);
      accSingle = nx.length ? nx[0] : null;
    } else {
      var open = ids.filter(function (x) { return !accClosed[x]; });
      var nx2 = accResolve(open, id, mode);
      var closed = {};
      ids.forEach(function (x) { if (nx2.indexOf(x) < 0) closed[x] = 1; });
      accClosed = closed;
      if (accSingle !== undefined && accSingle !== null && ids.indexOf(accSingle) < 0) accSingle = undefined;
    }
    (onToggle || onRefresh)();
  }
  function renderAccordion(host, sections, opts) {
    opts = opts || {};
    var mode = opts.openMode === "single" ? "single" : "multiple";
    var hz = opts.orientation === "horizontal";
    var open = accOpen(sections, mode);
    var box = document.createElement("div");
    box.className = "acc" + (hz ? " acc-hz" : " acc-vt");
    sections.forEach(function (s) {
      var isOpen = open.indexOf(s.id) >= 0;
      var sec = document.createElement("div"); sec.className = "acc-sec";
      var h = document.createElement("div"); h.className = "acc-h";
      var tw = document.createElement("span"); tw.className = "tw"; tw.textContent = isOpen ? "▾" : "▸";
      h.appendChild(tw);
      if (s.icon) { var ic = document.createElement("img"); ic.className = "ui-ico"; ic.src = s.icon; ic.alt = ""; h.appendChild(ic); }
      var t = document.createElement("span"); t.className = "atitle"; t.textContent = s.title; h.appendChild(t);
      if (s.summary) { var sm = document.createElement("span"); sm.className = "asum"; sm.textContent = s.summary; h.appendChild(sm); }
      h.addEventListener("click", function () { accToggle(sections, s.id, mode, opts.onToggle); });
      sec.appendChild(h);
      if (isOpen) {
        var b = document.createElement("div"); b.className = "acc-b";
        s.build(b);
        sec.appendChild(b);
      }
      box.appendChild(sec);
    });
    host.appendChild(box);
    return box;
  }
    return {render:renderAccordion, resolve:accResolve};
  }
  return {create:create};
})();
