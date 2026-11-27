# web/ — TypeScript port + standalone demos

TypeScript mirror of `../godot/*.gd`, plus pages that run it
live on canvas with PASS/FAIL checks per aspect. No build step to view:
each page loads `nct-engine.js` (classic script, no modules) + `demo-kit.js`,
so `file://` URLs work directly.

## Files

* `src/nct-engine.ts` — the port. `Guideline`, `Scaffold`, `ScaffoldSet`,
  `ElementRegistry`, `NBox`, `FlowScaffold`, `MasonryScaffold`,
  `StaggeredScaffold` under the `NCT` namespace.
* `nct-engine.js` — compiled output (checked in). Classic script, global `NCT`.
* `demo-kit.js` — canvas + assertion helpers shared by the demos.
* `index.html` — hub. `demo-scaffolds.html`, `demo-flow.html`,
  `demo-masonry.html`, `demo-staggered.html`, `demo-engine.html` — the proofs.

## Rebuild

From the repo root (`typescript` is already a devDependency):

```sh
node_modules/.bin/tsc godot/nct-layout-engine/web/src/nct-engine.ts \
  --ignoreConfig --outDir godot/nct-layout-engine/web \
  --target es2020 --module es2020 --strict --sourceMap false
```

The source has no top-level imports/exports, so the output is a classic
script (zero `import`/`export` lines) and works over `file://`.
