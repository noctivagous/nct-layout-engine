# debug/ — browser verification utilities for the GUI builder

Small classic scripts distilled from real debugging sessions. They are **not**
loaded by the builder page; load what you need on demand from the console:

```js
for (const f of ["doc-check", "drag-sim", "pixel-sample", "store-snapshot"])
  await new Promise((res, rej) => { const s = document.createElement("script");
    s.src = "../debug/" + f + ".js"; s.onload = res; s.onerror = rej;
    document.head.appendChild(s); });
```

(Paths are relative to `nctg-gui-controls/index.html`.)

## Files

- **`doc-check.js`** — `NCTDocCheck.audit(items, doc)` checks every invariant
  the live-document refactor depends on: item geometry vs box rects,
  parent links vs hierarchy, member order vs children order, `columnSlot`
  retention, component attachments, orphans and dangling records. Returns a
  report with per-category id lists and a `clean` flag.
  `auditLive()` runs it against `window.NCTG`.
- **`drag-sim.js`** — `NCTDragSim` fires synthetic `PointerEvent`s at the
  `#stage` canvas in canvas pixels (`layout = canvas − {40, 30}`; read
  `NCTG.stage` live if unsure). `click` selects; `drop(from, via, to)`
  performs a full arrange-mode drag including the hover preview. The pointer
  target must be the topmost item at that point — overlapping cascade
  placements grab the wrong item, so spread fixtures apart first.
- **`pixel-sample.js`** — `NCTPixel` reads the stage bitmap in CSS pixels:
  `at` for one pixel, `sweep` for a line, `hits` for dash rhythm + run
  colors (used to tell level-0 green dividers from level-2 violet grids).
- **`store-snapshot.js`** — `NCTStoreSnap.backup(tag)` / `restore(tag)` /
  `withBackup(tag, fn)` wrap destructive browser tests so user presets come
  back byte-identical. Only `nctg-builder*` keys are touched; `restore`
  removes the temp keys. `diff` compares two snapshots.

## Notes

- `doc-check.audit` is pure logic over `{items, doc}` and can run under
  node; the rest need the live page (canvas, `localStorage`, pointer events).
- Synthetic events carry `pointerId: 42`; the builder treats them like real
  input except `setPointerCapture` (guarded with try/catch in the builder).
