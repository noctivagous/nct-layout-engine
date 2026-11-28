/* localStorage snapshot/restore for destructive browser verification.
 * The session pattern: backup before, restore after, remove temp keys.
 *   const bak = NCTStoreSnap.backup("mytest"); ...tests... NCTStoreSnap.restore("mytest");
 *   await NCTStoreSnap.withBackup("mytest", async () => { ...tests... });
 * Only keys starting with the builder prefix are touched. Classic script. */
var NCTStoreSnap = (function () {
  var PREFIX = "nctg-builder";
  function keys() {
    return Object.keys(localStorage).filter(function (k) { return k.indexOf(PREFIX) === 0 && k.indexOf(":bak-") < 0; });
  }
  function backup(tag) {
    var ks = keys(), sizes = [];
    ks.forEach(function (k) {
      localStorage.setItem(k + ":bak-" + tag, localStorage.getItem(k));
      sizes.push([k, (localStorage.getItem(k) || "").length]);
    });
    return { tag: tag, keys: ks, sizes: sizes };
  }
  function restore(tag) {
    var suffix = ":bak-" + tag, restored = [];
    Object.keys(localStorage).filter(function (k) { return k.endsWith(suffix); }).forEach(function (k) {
      localStorage.setItem(k.slice(0, -suffix.length), localStorage.getItem(k));
      localStorage.removeItem(k);
      restored.push(k.slice(0, -suffix.length));
    });
    return restored;
  }
  function discard(tag) {
    var suffix = ":bak-" + tag, n = 0;
    Object.keys(localStorage).filter(function (k) { return k.endsWith(suffix); }).forEach(function (k) { localStorage.removeItem(k); n++; });
    return n;
  }
  function diff(a, b) {
    var out = { same: [], changed: [], onlyA: [], onlyB: [] };
    Object.keys(a).forEach(function (k) {
      if (!(k in b)) out.onlyA.push(k);
      else if (a[k] !== b[k]) out.changed.push(k);
      else out.same.push(k);
    });
    Object.keys(b).forEach(function (k) { if (!(k in a)) out.onlyB.push(k); });
    out.clean = out.changed.length === 0 && out.onlyA.length === 0 && out.onlyB.length === 0;
    return out;
  }
  function snapshot() {
    var snap = {};
    keys().forEach(function (k) { snap[k] = localStorage.getItem(k); });
    return snap;
  }
  async function withBackup(tag, fn) {
    var before = snapshot();
    backup(tag);
    try { await fn(); }
    finally { restore(tag); }
    return diff(before, snapshot());
  }
  return { backup: backup, restore: restore, discard: discard, diff: diff, snapshot: snapshot, withBackup: withBackup };
})();
