// Physical key codes and action bits only. Never inspect event.key or input values.
mergeInto(LibraryManager.library, {
  $vhrInputState: {
    held: 0, taps: 0, mapping: null, pad: null, canvas: null, hooks: null,
    clear: function () { this.held = 0; this.taps = 0; },
    editing: function (target) {
      return !!target && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT|BUTTON)$/.test(target.tagName));
    },
    dispose: function () {
      var hooks = this.hooks || [];
      for (var i = 0; i < hooks.length; i++) hooks[i][0].removeEventListener(hooks[i][1], hooks[i][2], { capture: true });
      this.hooks = null;
      this.mapping = this.pad = this.canvas = null;
      this.clear();
    },
    bind: function (spec) {
      var self = this;
      this.dispose();
      var canvas = Module['canvas'];
      if (!canvas) return;
      this.canvas = canvas;
      if (canvas.tabIndex < 0 && !canvas.hasAttribute('tabindex')) canvas.tabIndex = 0;
      this.mapping = Object.create(null);
      this.pad = [];
      var bindings = spec.split(',');
      for (var i = 0; i < bindings.length && i < 8; i++) {
        var pair = bindings[i].split(':');
        this.mapping[pair[0]] = 1 << i;
        this.pad[i] = +pair[1];
      }
      this.hooks = [];
      function on(target, name, fn) {
        target.addEventListener(name, fn, { capture: true });
        self.hooks.push([target, name, fn]);
      }
      function clear() { self.clear(); }
      on(window, 'blur', clear);
      on(document, 'visibilitychange', clear);
      on(document, 'focusin', function (e) { if (self.editing(e.target)) clear(); });
      on(canvas, 'pointerdown', function () {
        if (document.activeElement !== canvas) {
          try { canvas.focus({ preventScroll: true }); } catch (_) { canvas.focus(); }
        }
      });
      on(window, 'keydown', function (e) {
        if (document.hidden || e.isComposing || e.ctrlKey || e.metaKey || e.altKey ||
            self.editing(e.target) || self.editing(document.activeElement)) return;
        var bit = self.mapping[e.code];
        if (!bit) return;
        if (document.activeElement !== canvas && document.activeElement !== document.body) return;
        if (e.cancelable) e.preventDefault();
        if (!e.repeat) { self.held |= bit; self.taps |= bit; }
      });
      on(window, 'keyup', function (e) { self.held &= ~(self.mapping[e.code] || 0); });
    },
    read: function () {
      if (!this.pad || document.hidden || !document.hasFocus() || this.editing(document.activeElement)) return 0;
      var bits = this.held | this.taps;
      this.taps = 0;
      try {
        var pads = navigator.getGamepads ? navigator.getGamepads() : [];
        for (var j = 0; j < pads.length; j++) {
          var p = pads[j];
          if (!p || !p.connected) continue;
          for (var i = 0; i < this.pad.length; i++) {
            var b = this.pad[i];
            if ((p.buttons[b] && p.buttons[b].pressed) ||
                (b === 14 && p.axes[0] < -0.5) || (b === 15 && p.axes[0] > 0.5) ||
                (b === 12 && p.axes[1] < -0.5) || (b === 13 && p.axes[1] > 0.5)) bits |= 1 << i;
          }
          break;
        }
      } catch (_) { /* iframe Gamepad permission unavailable */ }
      return bits;
    }
  },
  VhrInputBind__deps: ['$vhrInputState'],
  VhrInputBind: function (spec) { vhrInputState.bind(UTF8ToString(spec)); },
  VhrInputClear__deps: ['$vhrInputState'],
  VhrInputClear: function () { vhrInputState.clear(); },
  VhrInputRead__deps: ['$vhrInputState'],
  VhrInputRead: function () { return vhrInputState.read(); },
  VhrInputHasFocus: function () { return !document.hidden && document.hasFocus() ? 1 : 0; },
  VhrInputDispose__deps: ['$vhrInputState'],
  VhrInputDispose: function () { vhrInputState.dispose(); }
});
