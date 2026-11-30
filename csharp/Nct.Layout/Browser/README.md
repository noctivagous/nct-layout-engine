# Browser layout layer

This directory is the browser formatting layer in the `Nct.Layout` assembly; its public namespace is `Nct.Layout.Browser`. It depends on the geometry kernel and reusable scaffolds. It will accept computed style and measured content, build formatting contexts, and emit layout boxes and named guidelines. HTML and CSS parsing, text shaping, painting, and interaction belong to the surrounding browser host.

The initial `BlockFormatting` implementation lays out already-measured sibling blocks vertically and collapses adjoining sibling margins. Leading and trailing margins are included in the returned content height. This is not a complete CSS block formatting algorithm: parent/child and empty-block margin collapse, float placement, intrinsic sizing, and CSS table formatting remain open.

`InlineFormatting` builds measured line boxes and named fragment guidelines using the existing `TextLineScaffold`. Each supplied fragment boundary is a legal break; text shaping, bidi, whitespace processing, and CSS inline formatting are not implemented.

`InlineFormatting.LayoutAroundFloats` builds measured fragment lines using a prepopulated `FloatFormatting` context in the same coordinate space. It reduces line widths alongside floats and moves lines down when their first fragment cannot fit. The host must place floats before this call. Text shaping and full CSS line-breaking remain unsupported.

`InlineFloatFormatting` accepts a source-ordered sequence of measured text fragments and floats, placing each float before laying out subsequent text. A float can share the current line if the preceding fragments fit beside it; otherwise the pending run is finalized first. This is a simplified placement rule and does not implement all CSS float and line interaction rules. Text shaping and inline/block interaction remain the host’s responsibility.

`PositionedFormatting` resolves measured out-of-flow boxes against a caller-selected containing block. It supports physical edge offsets and opposite-edge stretching. The caller selects the containing block, including viewport-relative positioning; CSS auto sizing, static-position calculation, and over-constraint rules are not implemented.

## Measured float and table scaffolds

`FloatFormatting` places caller-measured rectangular float margin boxes, in source order, against the left or right edge. It moves a float below earlier obstructions when necessary, supports left/right/both clearance, provides a free horizontal interval for a line band, and emits named guidelines. The caller supplies the earliest allowed top and must query the interval when building lines. This is a primitive for a formatting context; block layout does not yet place floats automatically. CSS shapes, writing modes, margin resolution, fragmentation, and all float/line ordering rules are not implemented.

`IntrinsicWidths` carries host-measured min-content and max-content widths and computes a bounded fit-content width. Text shaping and determining break opportunities remain the host's responsibility. `TableFormatting` accepts those measurements for explicit grid cells, computes a simple automatic width distribution, accepts row and column spans, and emits cell boxes and guidelines. The implementation supports nonnegative separated track gaps and minimum row heights. It does not implement full CSS table layout: fixed layout, CSS width/percentage constraints, captions, border collapse, anonymous table boxes, baselines, and width-dependent cell remeasurement remain future work. This algorithm is a limited scaffold, not a browser compatibility claim.

The rules are informed by [CSS visual formatting](https://www.w3.org/TR/CSS22/visuren.html#floats) and [CSS table layout](https://www.w3.org/TR/CSS22/tables.html#width-layout).

The [document ownership decision](DOCUMENT-ARCHITECTURE.md) defines the proposed managed live tree and selector boundary.
