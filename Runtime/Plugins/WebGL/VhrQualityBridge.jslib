mergeInto(LibraryManager.library, {
  $vhrQualitySend: function (payload) {
    try {
      if (!window.parent || window.parent === window) return;
      var hint = window.location.ancestorOrigins && window.location.ancestorOrigins[0];
      var origin = new URL(hint || document.referrer).origin;
      if (!/^https:\/\/([a-z0-9-]+\.)*vhrgames\.ru$/i.test(origin) &&
          !/^https?:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/i.test(origin)) return;
      window.parent.postMessage(payload, origin);
    } catch (ignored) {}
  },
  VhrQuality_Sample__deps: ['$vhrQualitySend'],
  VhrQuality_Sample: function (fps, memory, scene) {
    if (document.visibilityState === 'hidden' || !Number.isInteger(fps) || fps<1 || fps>500) return;
    vhrQualitySend({type:'vhr:sdk:performance',fps:fps,memoryMb:Number.isInteger(memory) && memory>0 && memory<=65536 ? memory:null,
      sceneLoadMs:Number.isInteger(scene) && scene>0 && scene<=600000 ? scene:null});
  },
  VhrQuality_Error__deps: ['$vhrQualitySend'],
  VhrQuality_Error: function (kind, ptr) {
    if (!ptr || !Number.isInteger(kind) || kind<0 || kind>2) return;
    var code=UTF8ToString(ptr);
    if (!/^[0-9a-f]{8}$/.test(code)) return;
    vhrQualitySend({type:'vhr:sdk:error',category:['exception','error','assert'][kind],code:code});
  }
});
