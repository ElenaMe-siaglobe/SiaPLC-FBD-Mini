/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* 64×8 MAX7219 preview. The bound FBD source is the only live text source. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
(function () {
  var WIDTH = 64;
  var HEIGHT = 8;
  var FONT = {
    "0": ["01110", "10001", "10011", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00010", "00100", "01000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    "5": ["11111", "10000", "10000", "11110", "00001", "00001", "11110"],
    "6": ["01110", "10000", "10000", "11110", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    ":": ["00000", "00000", "00100", "00000", "00100", "00000", "00000"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    ".": ["00000", "00000", "00000", "00000", "00000", "00000", "00100"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
    "а": ["00000", "00000", "01110", "00001", "01111", "10001", "01111"],
    "б": ["00110", "01000", "10000", "11110", "10001", "10001", "01110"],
    "в": ["00000", "00000", "11110", "10001", "11110", "10001", "11110"],
    "г": ["00000", "00000", "11111", "10000", "10000", "10000", "10000"],
    "д": ["00000", "01110", "01010", "01010", "01010", "11111", "10001"],
    "е": ["00000", "00000", "01110", "10001", "11111", "10000", "01110"],
    "ё": ["01010", "00000", "01110", "10001", "11111", "10000", "01110"],
    "ж": ["00000", "00000", "10101", "10101", "11111", "10101", "10101"],
    "з": ["00000", "00000", "01110", "10001", "00110", "10001", "01110"],
    "и": ["00000", "00000", "10001", "10011", "10101", "11001", "10001"],
    "й": ["01110", "00000", "10001", "10011", "10101", "11001", "10001"],
    "к": ["00000", "00000", "10001", "10010", "11100", "10010", "10001"],
    "л": ["00000", "00000", "00111", "01001", "01001", "01001", "10001"],
    "м": ["00000", "00000", "10001", "11011", "10101", "10001", "10001"],
    "н": ["00000", "00000", "10001", "10001", "11111", "10001", "10001"],
    "о": ["00000", "00000", "01110", "10001", "10001", "10001", "01110"],
    "п": ["00000", "00000", "11111", "10001", "10001", "10001", "10001"],
    "р": ["00000", "00000", "11110", "10001", "11110", "10000", "10000"],
    "с": ["00000", "00000", "01110", "10001", "10000", "10001", "01110"],
    "т": ["00000", "00000", "11111", "00100", "00100", "00100", "00100"],
    "у": ["00000", "00000", "10001", "10001", "01111", "00001", "01110"],
    "ф": ["00000", "00100", "01110", "10101", "01110", "00100", "00100"],
    "х": ["00000", "00000", "10001", "01010", "00100", "01010", "10001"],
    "ц": ["00000", "10010", "10010", "10010", "10010", "11111", "00001"],
    "ч": ["00000", "00000", "10001", "10001", "01111", "00001", "00001"],
    "ш": ["00000", "00000", "10101", "10101", "10101", "10101", "11111"],
    "щ": ["00000", "10101", "10101", "10101", "10101", "11111", "00001"],
    "ъ": ["00000", "11000", "01000", "01110", "01001", "01001", "01110"],
    "ы": ["00000", "10001", "10001", "10001", "11001", "10101", "11001"],
    "ь": ["00000", "00000", "10000", "10000", "11110", "10001", "11110"],
    "э": ["00000", "00000", "01110", "10001", "01111", "10001", "01110"],
    "ю": ["00000", "00000", "10010", "10101", "10101", "10101", "10010"],
    "я": ["00000", "00000", "01111", "10001", "01111", "00101", "01001"]
  };
  var SMALL = {
    "0": ["111", "101", "101", "101", "111"],
    "1": ["010", "110", "010", "010", "111"],
    "2": ["111", "001", "111", "100", "111"],
    "3": ["111", "001", "111", "001", "111"],
    "4": ["101", "101", "111", "001", "001"],
    "5": ["111", "100", "111", "001", "111"],
    "6": ["111", "100", "111", "101", "111"],
    "7": ["111", "001", "010", "010", "010"],
    "8": ["111", "101", "111", "101", "111"],
    "9": ["111", "101", "111", "001", "111"],
    ":": ["000", "010", "000", "010", "000"],
    "-": ["000", "000", "111", "000", "000"],
    ".": ["000", "000", "000", "000", "010"],
    " ": ["000", "000", "000", "000", "000"]
  };
  var CLOCK_FONT = {
    "0": ["011110", "110011", "110011", "110011", "110011", "110011", "110011", "011110"],
    "1": ["001100", "011100", "001100", "001100", "001100", "001100", "001100", "011110"],
    "2": ["011110", "110011", "000011", "000110", "001100", "011000", "110000", "111111"],
    "3": ["011110", "110011", "000011", "000110", "000011", "000011", "110011", "011110"],
    "4": ["000111", "001011", "010011", "100011", "100011", "111111", "000011", "000011"],
    "5": ["111111", "110000", "110000", "111110", "110011", "000011", "110011", "011110"],
    "6": ["011110", "110011", "110000", "111110", "110011", "110011", "110011", "011110"],
    "7": ["111111", "110011", "000011", "000110", "001100", "001100", "001100", "001100"],
    "8": ["011110", "110011", "110011", "011110", "110011", "110011", "110011", "011110"],
    "9": ["011110", "110011", "110011", "110011", "011111", "000011", "110011", "011110"],
    ":": ["00", "11", "11", "00", "00", "11", "11", "00"],
    "-": ["000000", "000000", "000000", "111111", "111111", "000000", "000000", "000000"],
    ".": ["00", "00", "00", "00", "00", "00", "11", "11"]
  };
  var BLANK_BIG = FONT[" "];
  var BLANK_SMALL = SMALL[" "];

  function advanceFor(ch, small) {
    var clock = !small ? CLOCK_FONT[ch] : null;
    if (clock) {
      return clock[0].length + 1;
    }
    if (small) return 4;
    if (ch === " ") return 5;
    return 6;
  }

  function parseClockText(text) {
    var m = String(text == null ? "" : text).match(/^(\d{1,2})([: ])(\d{2})(?:([: ])(?:\[(\d{2})\]|(\d{2})))?$/);
    if (!m) return null;
    var sec = null;
    var secSmall = false;
    if (m[5] != null) { sec = parseInt(m[5], 10); secSmall = true; }
    else if (m[6] != null) { sec = parseInt(m[6], 10); secSmall = false; }
    return {
      hour: parseInt(m[1], 10),
      minute: parseInt(m[3], 10),
      hourDigits: m[1].length,
      colonOn: m[2] === ":",
      sec: sec,
      secSmall: secSmall
    };
  }

  function makeClockFrame(c) {
    var frame = [];
    for (var y = 0; y < HEIGHT; y++) {
      frame.push(new Array(WIDTH).fill(false));
    }
    function big(digit, x) {
      var glyph = CLOCK_FONT[String(digit)];
      if (!glyph) return;
      for (var row = 0; row < 8; row++) {
        for (var col = 0; col < 6; col++) {
          if (glyph[row][col] === "1" && x + col >= 0 && x + col < WIDTH) frame[row][x + col] = true;
        }
      }
    }
    function small(digit, x) {
      var glyph = SMALL[String(digit)];
      if (!glyph) return;
      for (var row = 0; row < 5; row++) {
        for (var col = 0; col < 3; col++) {
          if (glyph[row][col] === "1" && x + col >= 0 && x + col < WIDTH) frame[row + 2][x + col] = true;
        }
      }
    }
    if (c.colonOn) {
      var colon = CLOCK_FONT[":"];
      for (var cr = 0; cr < 8; cr++) {
        for (var cc = 0; cc < 2; cc++) {
          if (colon[cr][cc] === "1") frame[cr][31 + cc] = true;
        }
      }
    }
    var hourWidth = c.hourDigits * 6 + (c.hourDigits - 1);
    var hourX = 29 - hourWidth + 1;
    if (c.hourDigits >= 2) {
      big(Math.floor(c.hour / 10), hourX);
      big(c.hour % 10, hourX + 7);
    } else {
      big(c.hour % 10, hourX);
    }
    big(Math.floor(c.minute / 10), 34);
    big(c.minute % 10, 41);
    if (c.sec !== null) {
      if (c.secSmall) {
        small(Math.floor(c.sec / 10), 49);
        small(c.sec % 10, 53);
      } else {
        big(Math.floor(c.sec / 10), 49);
        big(c.sec % 10, 56);
      }
    }
    return frame;
  }

  function makeFrame(text) {
    var clock = parseClockText(text);
    if (clock) return makeClockFrame(clock);
    var frame = [];
    for (var y = 0; y < HEIGHT; y++) {
      frame.push(new Array(WIDTH).fill(false));
    }
    var chars = Array.from(String(text == null ? "" : text));
    var small = false;
    var totalWidth = 0;
    chars.forEach(function (ch) {
      if (ch === "[") { small = true; return; }
      if (ch === "]") { small = false; return; }
      totalWidth += advanceFor(ch, small);
    });
    if (totalWidth > 0) totalWidth -= 1;
    var x = totalWidth < WIDTH ? Math.floor((WIDTH - totalWidth) / 2) : 0;
    small = false;
    chars.forEach(function (ch) {
      if (ch === "[") { small = true; return; }
      if (ch === "]") { small = false; return; }
      if (small) {
        var glyphSmall = SMALL[ch] || BLANK_SMALL;
        for (var sr = 0; sr < 5; sr++) {
          for (var sc = 0; sc < 3; sc++) {
            if (glyphSmall[sr][sc] === "1" && x + sc >= 0 && x + sc < WIDTH && sr + 2 < HEIGHT) {
              frame[sr + 2][x + sc] = true;
            }
          }
        }
        x += 4;
      } else {
        var clockGlyph = CLOCK_FONT[ch];
        if (clockGlyph) {
          var cw = clockGlyph[0].length;
          for (var cr = 0; cr < 8; cr++) {
            for (var cc = 0; cc < cw; cc++) {
              if (clockGlyph[cr][cc] === "1" && x + cc >= 0 && x + cc < WIDTH) {
                frame[cr][x + cc] = true;
              }
            }
          }
        } else if (ch !== " ") {
          var glyph = FONT[ch] || BLANK_BIG;
          for (var row = 0; row < 7; row++) {
            for (var col = 0; col < 5; col++) {
              if (glyph[row][col] === "1" && x + col >= 0 && x + col < WIDTH) {
                frame[row][x + col] = true;
              }
            }
          }
        }
        x += advanceFor(ch, false);
      }
    });
    return frame;
  }

  function run() {
    var root = document.getElementById("matrixGrid");
    var frame = document.getElementById("matrixFrame");
    var title = document.getElementById("matrixTitle");
    if (!root || !frame || !title) return;

    var pixels = [];
    for (var i = 0; i < WIDTH * HEIGHT; i++) {
      var cell = document.createElement("span");
      cell.className = "matrix-pixel-cell";
      var column = i % WIDTH;
      if ((column + 1) % 8 === 0 && column < WIDTH - 1) cell.classList.add("module-end");
      var pixel = document.createElement("i");
      pixel.className = "matrix-pixel";
      pixel.setAttribute("aria-hidden", "true");
      cell.appendChild(pixel);
      root.appendChild(cell);
      pixels.push(pixel);
    }

    var embedded = !!window.__siaEmbedded;
    var current = {
      title: "ЧАСЫ NTP",
      bind: "",
      text: embedded ? "--:--:--" : "12:34:56"
    };
    var lastText = null;

    function apply(values) {
      if (!values || typeof values !== "object") values = {};
      if (values.title != null) current.title = String(values.title);
      if (values.bind != null) current.bind = String(values.bind);

      var text = values.text;
      if ((text == null || text === "") && current.bind && Object.prototype.hasOwnProperty.call(values, current.bind)) {
        text = values[current.bind];
      }
      if (text != null && typeof text === "object") {
        text = text.text != null ? text.text : (text.value != null ? text.value : "");
      }
      if (text != null && String(text) !== "") current.text = String(text);
      if (title.textContent !== current.title) title.textContent = current.title;

      if (lastText === current.text) return;
      lastText = current.text;
      var bitmap = makeFrame(current.text);
      for (var y = 0; y < HEIGHT; y++) {
        for (var x = 0; x < WIDTH; x++) {
          pixels[y * WIDTH + x].classList.toggle("on", bitmap[y][x]);
        }
      }
      frame.setAttribute("aria-label", "Матрица 64 на 8: " + current.text.replace(/[\[\]]/g, ""));
    }

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      apply(message.values || {});
    });

    apply(current);
    siaWidgetJsonFetch().then(function (response) { return response.json(); }).then(function (widget) {
      var params = (widget && (widget.params || widget.demo)) || {};
      apply(params);
    }).catch(function () {});
  }

  if (document.readyState !== "loading") run();
  else document.addEventListener("DOMContentLoaded", run);
})();
