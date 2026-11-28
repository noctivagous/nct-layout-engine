/* Platform-neutral connector definitions and validation. */
var NCTConnectors = (function () {
  var kinds = ['property', 'event', 'action', 'slot'];
  function validateDefinition(definition) {
    if (!definition || typeof definition.id !== 'string' || !definition.id || kinds.indexOf(definition.kind) < 0)
      return 'Invalid connector identity or kind';
    if (typeof definition.type !== 'string' || !definition.type) return 'Connector requires a value type';
    if (definition.kind === 'property' && !definition.readable && !definition.writable) return 'Property must be readable or writable';
    return '';
  }
  function validateConnection(source, target, direction) {
    var error = validateDefinition(source) || validateDefinition(target);
    if (error) return error;
    if (source.type !== target.type) return 'Connector types do not match';
    if (direction === 'event') return source.kind === 'event' && target.kind === 'action' ? '' : 'Event connections require an event and an action';
    if (direction !== 'one-way' && direction !== 'two-way') return 'Unknown connection direction';
    if (source.kind !== 'property' || target.kind !== 'property' || !source.readable || !target.writable) return 'Binding requires a readable source and writable destination';
    if (direction === 'two-way' && (!source.writable || !target.readable)) return 'Two-way binding requires both ends to be readable and writable';
    return '';
  }
  return {validateDefinition:validateDefinition,validateConnection:validateConnection};
})();
