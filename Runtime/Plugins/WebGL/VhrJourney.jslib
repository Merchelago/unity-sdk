mergeInto(LibraryManager.library, {
  VhrJourneySignal__deps: ['$vhrQualitySend'],
  VhrJourneySignal: function(kind, key, value) {
    vhrQualitySend({type:'vhr:sdk:journey', kind:UTF8ToString(kind), key:UTF8ToString(key), value:value});
  }
});
