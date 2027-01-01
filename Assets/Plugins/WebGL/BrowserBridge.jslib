// AI Takeover: what the game needs from the browser page.
// - The phone's own keyboard for the game's text fields (MobileKeyboard.cs): a hidden page text box takes the
//   typing and hands it to the game. iPhones open the keyboard only from inside a tap, so the box is focused when
//   the finger is lifted from the field.
// - The save code: copying it, and a picture of it to download (OnlineSave.cs).
// - The pixel look (PixelLook.cs): the game draws fewer, bigger pixels and the page scales them up sharp.
mergeInto(LibraryManager.library, {

  MobileKeyboard_Open: function (objectPtr, textPtr, maxLength, keys) {
    var target = UTF8ToString(objectPtr);
    var text = UTF8ToString(textPtr);
    var mk = window.__aiKeyboard || (window.__aiKeyboard = {});
    var send = function (method, value) {
      if (typeof SendMessage === "function") SendMessage(target, method, value);
      else if (Module.SendMessage) Module.SendMessage(target, method, value);
    };
    var stop = function (e) { e.stopPropagation(); };
    if (!mk.input) {
      var box = document.createElement("input");
      box.type = "text";
      box.setAttribute("autocomplete", "off");
      box.setAttribute("autocorrect", "off");
      box.setAttribute("autocapitalize", "off");
      box.setAttribute("spellcheck", "false");
      // Out of sight but on the page (16px so iPhones don't zoom in).
      box.style.cssText = "position:fixed;left:0;bottom:0;width:1px;height:1px;opacity:0;border:0;padding:0;" +
                          "margin:0;font-size:16px;background:transparent;color:transparent;pointer-events:none;";
      document.body.appendChild(box);
      mk.input = box;
      box.addEventListener("input", function (e) {
        e.stopPropagation();
        if (mk.send) mk.send("OnMobileText", box.value);
      });
      box.addEventListener("keydown", function (e) {
        e.stopPropagation();
        if (e.key === "Enter" || e.keyCode === 13) {
          e.preventDefault();
          var s = mk.send;
          mk.send = null;
          if (s) s("OnMobileSubmit", box.value);
          box.blur();
        }
      });
      box.addEventListener("keyup", stop);
      box.addEventListener("keypress", stop);
      box.addEventListener("blur", function () {
        var s = mk.send;
        mk.send = null;
        if (s) s("OnMobileDone", box.value);
      });
    }
    var input = mk.input;
    if (mk.unhook) mk.unhook();
    input.value = text;
    input.maxLength = maxLength > 0 ? maxLength : 524288;
    input.setAttribute("inputmode", ["text", "decimal", "email"][keys] || "text");
    var events = ["touchend", "pointerup", "mouseup", "click"];
    var focus = function () {
      if (mk.unhook) mk.unhook();
      mk.send = send;
      input.focus();
      try { input.setSelectionRange(input.value.length, input.value.length); } catch (err) {}
    };
    mk.unhook = function () {
      for (var i = 0; i < events.length; i++) document.removeEventListener(events[i], focus, true);
      mk.unhook = null;
    };
    for (var i = 0; i < events.length; i++) document.addEventListener(events[i], focus, true);
  },

  MobileKeyboard_Close: function () {
    var mk = window.__aiKeyboard;
    if (!mk) return;
    if (mk.unhook) mk.unhook();
    if (mk.input && document.activeElement === mk.input) mk.input.blur();
    mk.send = null;
  },

  MobileKeyboard_IsTouchDevice: function () {
    var touches = navigator.maxTouchPoints || 0;
    var phone = /iPhone|iPad|iPod|Android/i.test(navigator.userAgent);
    var iPad = touches > 1 && /Macintosh/.test(navigator.userAgent);
    return (phone || iPad) ? 1 : 0;
  },

  // The save code (OnlineSave.cs). ArmCopy is called when the button goes down and copies when it's let go: browsers
  // only allow it while the page handles the tap. Copy does it straight away. Both answer OnCodeCopied "1" or "0".
  SaveCode_ArmCopy__deps: ["$SaveCodePage"],
  SaveCode_ArmCopy: function (objectPtr, textPtr) {
    var target = UTF8ToString(objectPtr), text = UTF8ToString(textPtr);
    var events = ["touchend", "pointerup", "mouseup", "click"];
    var now = function () {
      for (var i = 0; i < events.length; i++) document.removeEventListener(events[i], now, true);
      SaveCodePage.copy(target, text);
    };
    for (var i = 0; i < events.length; i++) document.addEventListener(events[i], now, true);
  },

  SaveCode_Copy__deps: ["$SaveCodePage"],
  SaveCode_Copy: function (objectPtr, textPtr) {
    SaveCodePage.copy(UTF8ToString(objectPtr), UTF8ToString(textPtr));
  },

  $SaveCodePage: {
    copy: function (target, text) {
      var answer = function (worked) {
        if (typeof SendMessage === "function") SendMessage(target, "OnCodeCopied", worked ? "1" : "0");
        else if (Module.SendMessage) Module.SendMessage(target, "OnCodeCopied", worked ? "1" : "0");
      };
      var box = document.createElement("textarea");
      box.value = text;
      box.readOnly = true;
      box.style.cssText = "position:fixed;left:0;top:0;opacity:0;font-size:16px;pointer-events:none;";
      document.body.appendChild(box);
      box.select();
      box.setSelectionRange(0, text.length);
      var worked = false;
      try { worked = document.execCommand("copy"); } catch (err) {}
      document.body.removeChild(box);
      if (Module.canvas) Module.canvas.focus();
      if (worked || !navigator.clipboard) { answer(worked); return; }
      navigator.clipboard.writeText(text).then(function () { answer(true); }, function () { answer(false); });
    }
  },

  // Saves a picture with the code. Returns 1 when the browser was given the file.
  SaveCode_Download: function (codePtr, hintPtr) {
    try {
      var code = UTF8ToString(codePtr), hint = UTF8ToString(hintPtr);
      var c = document.createElement("canvas");
      c.width = 1200; c.height = 630;
      var g = c.getContext("2d");
      g.fillStyle = "#0f0f17"; g.fillRect(0, 0, 1200, 630);
      g.strokeStyle = "#38ff00"; g.lineWidth = 8; g.strokeRect(24, 24, 1152, 582);
      g.textAlign = "center"; g.textBaseline = "middle";
      var write = function (text, size, y, color, bold) {
        do { g.font = (bold ? "bold " : "") + size + "px monospace"; size -= 2; } while (g.measureText(text).width > 1080 && size > 10);
        g.fillStyle = color; g.fillText(text, 600, y);
      };
      write("AI TAKEOVER", 64, 130, "#38ff00", true);
      write("My save code", 40, 215, "#ffffff", false);
      write(code, 96, 330, "#ffffff", true);
      write(hint, 30, 455, "#c8c8d2", false);
      write("Saved on " + new Date().toLocaleDateString(), 28, 525, "#8c8c9b", false);
      var bytes = atob(c.toDataURL("image/png").split(",")[1]), data = new Uint8Array(bytes.length);
      for (var i = 0; i < bytes.length; i++) data[i] = bytes.charCodeAt(i);
      var url = URL.createObjectURL(new Blob([data], { type: "image/png" }));
      var a = document.createElement("a");
      a.href = url; a.download = "ai-takeover-save-code.png";
      document.body.appendChild(a); a.click(); document.body.removeChild(a);
      setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
      return 1;
    } catch (err) { return 0; }
  },

  // on: 0 or 1. pixelSize: layout units per game pixel. refWidth/refHeight, mode (0 match width or height, 1 expand,
  // 2 shrink) and match: the main canvas's Canvas Scaler, to work out how big a layout unit is on this screen.
  PixelLook_Set: function (on, pixelSize, refWidth, refHeight, mode, match) {
    var p = window.__aiPixels || (window.__aiPixels = {});
    p.on = !!on; p.size = pixelSize; p.rw = refWidth; p.rh = refHeight; p.mode = mode; p.match = match;
    var canvas = Module.canvas;
    if (!canvas) return;
    if (!p.apply) {
      p.apply = function () {
        if (!p.on || p.size <= 1) {
          if (p.manual) { Module.matchWebGLToCanvasSize = true; p.manual = false; }
          delete Module.devicePixelRatio;
          canvas.style.imageRendering = "";
          return;
        }
        var cw = canvas.clientWidth, ch = canvas.clientHeight;
        if (!cw || !ch || !p.rw || !p.rh) return;
        var x = cw / p.rw, y = ch / p.rh, unit;
        if (p.mode === 1) unit = Math.min(x, y);
        else if (p.mode === 2) unit = Math.max(x, y);
        else unit = Math.pow(2, (1 - p.match) * Math.log2(x) + p.match * Math.log2(y));
        var ratio = Math.min(1 / (p.size * unit), window.devicePixelRatio || 1);
        Module.devicePixelRatio = ratio;
        canvas.style.imageRendering = "pixelated";
        if (canvas.style.imageRendering !== "pixelated") canvas.style.imageRendering = "crisp-edges";
        // If this Unity doesn't take the ratio, size the drawing area by hand.
        var w = Math.max(1, Math.round(cw * ratio)), h = Math.max(1, Math.round(ch * ratio));
        if (p.manual || (p.checked && Math.abs(canvas.width - w) > 2)) {
          p.manual = true;
          Module.matchWebGLToCanvasSize = false;
          if (canvas.width !== w) canvas.width = w;
          if (canvas.height !== h) canvas.height = h;
        }
        p.checked = true;
      };
      window.addEventListener("resize", function () { setTimeout(p.apply, 0); });
      setInterval(p.apply, 500);
    }
    p.checked = false;
    p.apply();
  },
});
