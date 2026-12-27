// The station is kept in the browser's own small store, which has it the moment it's written: closing the tab straight after a change
// loses nothing. A file would go through IndexedDB, which can still be busy when the page goes.
mergeInto(LibraryManager.library, {
  CyberStationRead: function () {
    var s = "";
    try { s = localStorage.getItem("cyber-station.save") || ""; } catch (e) {}
    var n = lengthBytesUTF8(s) + 1, p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },
  CyberStationWrite: function (text) {
    var s = UTF8ToString(text);
    try { if (s) localStorage.setItem("cyber-station.save", s); else localStorage.removeItem("cyber-station.save"); } catch (e) {}
  },
  // Going back, reloading or closing the page saves first. A hidden tab is told to the game by the page (Web.Held).
  CyberStationWatch: function () {
    window.addEventListener("pagehide", function () { try { Module.SendMessage("SaveManager", "SaveNow"); } catch (e) {} });
  },
  // Full screen belongs to the page around the game: the tick box in Settings shows its state and presses its button.
  CyberStationIsFull: function () { return document.body.classList.contains("filled") ? 1 : 0; },
  CyberStationSetFull: function (full) {
    var button = document.getElementById("full");
    if (button && !button.hidden && document.body.classList.contains("filled") != !!full) button.click();
  },
});
