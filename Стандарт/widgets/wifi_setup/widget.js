/* SiaGlobe: параметры виджета. В srcdoc-встраивании (панель/HMI) widget.json
   запрашивать нельзя — относительный URL уходит в корень и даёт 404;
   параметры приходят сообщением из панели. */
function siaWidgetJsonFetch() {
  if (window.__siaEmbedded) {
    // Встроенный виджет: не ходим в сеть, отдаём пустой ответ — у всех
    // потребителей .then(...).catch(...) остаётся без unhandled rejection.
    return Promise.resolve({
      ok: false,
      json: function () { return Promise.resolve({}); }
    });
  }
  return fetch("widget.json", { cache: "no-store" });
}
/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/* Настройка домашней сети: SSID и пароль уходят в NVS платы, в прошивке их нет. */
(function () {
  var demo = { title: "ДОМАШНЯЯ СЕТЬ", buttonSave: "Сохранить", buttonForget: "Забыть сеть" };
  var els = {};
  var bindKey = "";
  var apName = "";
  var configuredState = false;
  var savedSsid = "";
  var revealed = false;

  function post(action, payload) {
    try {
      window.parent.postMessage({ source: "sia-widget", type: "action", action: action, payload: payload || {} }, "*");
    } catch (e) {}
  }

  function setMessage(text, isError) {
    if (!els.message) return;
    els.message.textContent = text || "";
    els.message.className = "message" + (isError ? " error" : "");
  }

  function setRevealed(on) {
    revealed = !!on;
    if (els.secretArea) els.secretArea.classList.toggle("blurred", !revealed);
    if (els.reveal) els.reveal.textContent = revealed ? "Скрыть" : "Показать";
    if (els.reveal) els.reveal.setAttribute("aria-pressed", revealed ? "true" : "false");
    renderState();
  }

  function renderState() {
    if (!els.state) return;
    els.state.textContent = configuredState
      ? (revealed && savedSsid ? "сохранена: " + savedSsid : "сохранена")
      : "не настроена";
  }

  function applyValues(values) {
    if (!values) return;
    // Название и подписи кнопок — параметры панели, а не зашитый текст:
    // разные проекты называют сетевой блок по-своему.
    if (values.title && els.title) els.title.textContent = String(values.title);
    if (values.buttonSave && els.save) els.save.textContent = String(values.buttonSave);
    if (values.buttonForget && els.forget) els.forget.textContent = String(values.buttonForget);
    if (values.bind) bindKey = String(values.bind);
    if (values.apName) {
      apName = String(values.apName);
      if (els.hint) {
        els.hint.textContent = "Резервная точка доступа: " + apName +
          ". Подключитесь к ней и сохраните домашнюю сеть — пароль уйдёт в память платы.";
      }
    }
    configuredState = values.wifiConfigured === true || values.wifiConfigured === "true";
    if (values.wifiSsid) savedSsid = String(values.wifiSsid);
    renderState();
    if (els.ssid && !els.ssid.value && values.wifiSsid) {
      els.ssid.value = values.wifiSsid;
    }
    if (els.hint && values.wifiSetupHint) {
      els.hint.textContent = values.wifiSetupHint;
    }
    if (els.save) els.save.disabled = false;
  }

  function start() {
    els.root = document.getElementById("root");
    els.title = document.getElementById("title");
    els.state = document.getElementById("state");
    els.ssid = document.getElementById("ssid");
    els.pass = document.getElementById("pass");
    els.save = document.getElementById("save");
    els.forget = document.getElementById("forget");
    els.hint = document.getElementById("hint");
    els.message = document.getElementById("message");
    els.secretArea = document.getElementById("secretArea");
    els.secretCover = document.getElementById("secretCover");
    els.reveal = document.getElementById("reveal");
    els.title.textContent = demo.title;
    els.save.textContent = demo.buttonSave;
    els.forget.textContent = demo.buttonForget;
    setRevealed(false);

    if (els.reveal) {
      els.reveal.addEventListener("click", function () { setRevealed(!revealed); });
    }
    if (els.secretCover) {
      els.secretCover.addEventListener("click", function () { setRevealed(true); });
      els.secretCover.addEventListener("keydown", function (event) {
        if (event.key === "Enter" || event.key === " ") {
          event.preventDefault();
          setRevealed(true);
        }
      });
    }

    els.save.addEventListener("click", function () {
      var ssid = (els.ssid.value || "").trim();
      var pass = els.pass.value || "";
      if (!ssid) { setMessage("Укажите имя домашней сети.", true); return; }
      if (pass.length > 0 && pass.length < 8) { setMessage("Пароль короче 8 символов — проверьте.", true); return; }
      setMessage("Сохраняю и перезапускаю Wi-Fi…");
      post("wifi.save", { ssid: ssid, pass: pass, key: bindKey });
      // После сохранения сразу закрываем секреты: запись экрана не должна их поймать.
      setRevealed(false);
    });

    els.forget.addEventListener("click", function () {
      setMessage("Удаляю сохранённую сеть…");
      post("wifi.forget", { key: bindKey });
      setRevealed(false);
    });

    window.addEventListener("message", function (event) {
      var message = event.data;
      if (!message || message.source !== "sia-scene" || message.type !== "values") return;
      applyValues(message.values || {});
    });

    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (key) { demo[key] = p[key]; });
      els.title.textContent = demo.title;
      els.save.textContent = demo.buttonSave;
      els.forget.textContent = demo.buttonForget;
    }).catch(function () {});
  }

  if (document.readyState !== "loading") start(); else document.addEventListener("DOMContentLoaded", start);
})();
