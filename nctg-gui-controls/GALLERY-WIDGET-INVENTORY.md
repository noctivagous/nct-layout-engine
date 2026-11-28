# Gallery widget inventory

Comparison of the root `src/lib/gallery.ts` palette with the builder catalog.
“Approximate” means the builder has a related control or scaffold, but behavior,
configuration, presentation, or composition is not a complete port. “New”
means a builder implementation added during this inventory, not a claim of exact
React-component parity. The artifacts under `web-artifact-refs/` are source
references, not automatically imported dependencies.

| Gallery widget | Builder status | Builder kind / remaining difference |
| --- | --- | --- |
| paramRow | Approximate | `slider-field`; configurable units and orientation, reference layout differs |
| glossySlider | New | `glossySlider` |
| numericField | New | `numericField` |
| dualRange | New | `dualRange` |
| circularKnob | Approximate | `knob`; reference angle and labels differ |
| verticalFader | Approximate | `fader` |
| angleWedge | New | `angleWedge`; two draggable angular handles |
| ledToggle | New | `ledButton`; form-specific labels differ |
| modeSegmented | Approximate | `segs` |
| fieldSet | New | `layoutFieldset`; editable stack template |
| textBlock | Approximate | `bodytext` / `headline` |
| imageWell | Approximate | `imagewell` |
| vstack | Approximate | `stackbox`; gallery sample contents differ |
| hstack | New | `hstackbox`; layout-only scaffold |
| flowTags | Approximate | `flowbox`; no tag editor |
| marginalia | Approximate | `marginalia`; editable text, baseline linkage remains open |
| zstack | New | `zstackbox`; overlay scaffold |
| gridContainer | Approximate | `matrixbox` or `columnsbox` |
| baselineBox | New | `baselinebox`; stack aligned to configurable baseline grid |
| toolbarStrip | New | `layoutToolbar`; editable horizontal stack template |
| tallFader | Approximate | `fader` |
| trimSlider | Approximate | `trim` |
| rotaryEndless | New | `rotaryEndless`; unbounded turns with wrapped indication |
| rotaryDetented | Approximate | `knobDet` |
| rotaryBipolar | New | `rotaryBipolar`; drag vertically through −100 to +100 |
| faderBank | New | `faderBank`; values can be dragged independently |
| loopRange | New | `loopRange`; dual-handle range |
| xyPad | New | `xyPad` |
| joystick | New | `joystick`; springs to center on release |
| matrix2d | New | `matrix2d`; 8×8 toggles |
| checkboxOld | New | `checkboxOld` |
| ledButton | New | `ledButton` |
| drumPad | Approximate | `pad` |
| rockerSwitch | New | `rockerSwitch` |
| soloMuteRec | Approximate | `smr` |
| radioGroup | New | `radioGroup` |
| segmentedSingle | Approximate | `segs` |
| segmentedMulti | Approximate | `segm` |
| listBox | New | `listBox` |
| dropdown | New | `dropdown`; options open within its box |
| matrixButtons | New | `matrixButtons` |
| tabStrip | Approximate | `tabsbox`; layout container rather than standalone tab strip |
| trSequencer | Approximate | `tr`; pattern and dimensions persist, no audio playback |
| pianoRoll | New | `pianoRoll`; toggle grid notes; no variable-length notes |
| clipLauncher | New | `clipLauncher`; visual selection only, no playback |
| adsr | Approximate | `adsr`; envelope points persist, full reference controls differ |
| eqCurve | Approximate | `eq`; filter nodes persist, full reference controls differ |
| automation | New | `automation`; draggable points and Bézier handles |
| lfo | New | `lfo`; sine, square, saw, and freehand |
| verticalVU | Approximate | `vu` |
| levelBar | New | `levelBar`; static initial level, not audio-driven |
| waveScrubber | Approximate | `wave` |
| miniPiano | New | `miniPiano`; selection visual only, no audio output |
| modMatrix | New | `modMatrix`; visual assignment grid, no audio routing |
| valueScrub | Approximate | `scrub` |
| jogWheel | Approximate | `jog` |

## Additional reference-only compositions

- Pro Audio's **knob-on-top slider** has a new builder counterpart (`knobOnTopSlider`); exact styling and behavior differ.
- Form Lab's preview-bound controls need their own behavior and composition work.
- Marginalia is editable text but is not yet linked to another container's baseline.

The builder's Shaded and Flat themes apply to the new canvas-rendered controls.
New controls use a saved `galleryState`; their inspector exposes configurable
ranges or options where relevant. They are not yet exported as native Godot or
web components, and visual variants in the original apps may differ.
