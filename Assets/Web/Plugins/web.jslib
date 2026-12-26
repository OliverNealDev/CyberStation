// The game's side of the page it runs in. The page puts what it wants to hear on window.site; without one the game still runs.
mergeInto(LibraryManager.library, {
  WebSay: function (what, value) {
    var s = window.site, w = UTF8ToString(what);
    if (s && s[w]) s[w](UTF8ToString(value));
  },
  WebTouch: function () { return window.matchMedia && matchMedia("(pointer: coarse)").matches ? 1 : 0; },
  WebCalm: function () { return window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches ? 1 : 0; },
  WebWide: function () { return window.innerWidth; },
  // The parts of the screen a notch, a rounded corner or the page's own buttons cover: left, top, right, bottom, in CSS pixels.
  // Then the width and height of the page's buttons, in the top right corner.
  WebInset: function (side) { var i = window.site && window.site.inset; return i ? i[side] : 0; },
});
