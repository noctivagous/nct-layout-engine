/* Optional platform-neutral helpers for expressing layout authoring intent.
 * The returned attachments are ordinary NCT.LayoutContainer inputs. */
var NCTAuthoring = (function () {
  function pointToGuidelines(source, target, options) {
    options = options || {};
    if (!source || !Number.isFinite(source.x) || !Number.isFinite(source.y))
      throw new Error('Source point fractions must be finite numbers');
    if (!target || typeof target.x !== 'string' || !target.x || typeof target.y !== 'string' || !target.y)
      throw new Error('Point target requires vertical and horizontal guideline names');
    var offset = options.offset || {x:0,y:0};
    if (!Number.isFinite(offset.x) || !Number.isFinite(offset.y)) throw new Error('Point offsets must be finite numbers');
    return [
      {edge:'left',source_fraction:source.x,guideline:target.x,offset:offset.x,hard:!!options.hard,priority:options.priority ?? 0},
      {edge:'top',source_fraction:source.y,guideline:target.y,offset:offset.y,hard:!!options.hard,priority:options.priority ?? 0}
    ];
  }
  return {pointToGuidelines:pointToGuidelines};
}());
