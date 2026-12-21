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
(function () {
  var SEG_MAP={"0":"abcdef","1":"bc","2":"abged","3":"abgcd","4":"fgbc","5":"afgcd","6":"afgedc","7":"abc","8":"abcdefg","9":"abcdfg","-":"g"," ":""};
  function esc(s){return String(s==null?"":s).replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;");}
  function num(v, fb){ var n=Number(String(v==null?"":v).replace(",",".")); return isFinite(n)?n:fb; }
  function clamp(v,a,b){ return Math.max(a,Math.min(b,v)); }
  function segLit(ch){return SEG_MAP[String(ch)]!=null?SEG_MAP[String(ch)]:(SEG_MAP[String(ch).toUpperCase()]||"");}
  function segCell(ch){
    if(ch===".")return '<div class="pseg-digit pseg-dotcell lit"></div>';
    var lit=segLit(ch),bars="";
    ["a","b","c","d","e","f","g"].forEach(function(sm){bars+='<i class="pseg-bar pseg-'+sm+(lit.indexOf(sm)>=0?" on":"")+'"></i>';});
    return '<div class="pseg-digit">'+bars+'</div>';
  }
  function makeLed(){
    var el=document.createElement("div");el.className="ledw";
    el.innerHTML=
      '<div class="led-head"><span class="led-title"></span><span class="led-st ok">НОРМА</span></div>'+
      '<div class="led-disp"><span class="pseg"></span><span class="led-unit"></span></div>'+
      '<div class="led-barg"></div>'+
      '<div class="led-foot"><span class="lf-lo"></span><span class="lf-mm">MIN — · MAX —</span><span class="lf-hi"></span></div>';
    var titleEl=el.querySelector(".led-title"), st=el.querySelector(".led-st"), segWrap=el.querySelector(".pseg"), unitEl=el.querySelector(".led-unit");
    var barg=el.querySelector(".led-barg"), mm=el.querySelector(".lf-mm"), loEl=el.querySelector(".lf-lo"), hiEl=el.querySelector(".lf-hi");
    var NS=24;
    for(var i=0;i<NS;i++){barg.appendChild(document.createElement("i"));}
    var segs=barg.children;
    var mnv=Infinity,mxv=-Infinity;
    function update(cfg){
      var vmin=num(cfg.min,0), vmax=num(cfg.max,10); if(vmax<=vmin) vmax=vmin+1;
      var warn=num(cfg.warn, vmin+(vmax-vmin)*0.8), alarm=num(cfg.alarm, vmin+(vmax-vmin)*0.9), lo=num(cfg.lo, vmin+(vmax-vmin)*0.2);
      var dec=num(cfg.decimals,1); dec=Math.max(0,Math.min(3,Math.round(dec)));
      var v=num(cfg.value, vmin);
      var vc=clamp(v,vmin,vmax);
      if(vc<mnv)mnv=vc; if(vc>mxv)mxv=vc;
      var s=vc.toFixed(dec);
      if(s.indexOf(".")!==-1){ while(s.length<4) s=" "+s; } else { while(s.length<3) s=" "+s; }
      segWrap.innerHTML=s.split("").map(segCell).join("");
      var f=(vc-vmin)/((vmax-vmin)||1), on=Math.round(f*NS);
      for(var j=0;j<NS;j++){var q=j/(NS-1); var c=(q>=0.8)?"r":(q>=0.6)?"y":"g"; segs[j].className=(j<on?("on "+c):c);} 
      var stt=(v>=alarm)?["alm","АВАРИЯ"]:((v>=warn||v<lo)?["wrn","ВНИМАНИЕ"]:["ok","НОРМА"]);
      st.textContent=stt[1]; st.className="led-st "+stt[0];
      el.classList.toggle("alarm", v>=alarm);
      titleEl.textContent = cfg.title!=null?cfg.title:"Давление";
      unitEl.textContent = cfg.unit!=null?cfg.unit:"";
      loEl.textContent = "▼ "+lo.toFixed(dec);
      hiEl.textContent = "▲ "+warn.toFixed(dec)+" / "+alarm.toFixed(dec);
      var dmn = mnv===Infinity?vc:mnv, dmx = mxv===-Infinity?vc:mxv;
      mm.textContent = "MIN "+dmn.toFixed(dec)+" · MAX "+dmx.toFixed(dec);
    }
    return { el: el, update: update };
  }

  function run() {
    var demo = { title: "Давление", value: 5.0, unit: "бар", min: 0, max: 10, lo: 2, warn: 8, alarm: 9, decimals: 1 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      ["title","value","unit","min","max","lo","warn","alarm","decimals"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery();
    var root = document.getElementById("wb");
    var g = makeLed();
    root.appendChild(g.el);
    function apply(){ g.update(demo); }
    apply();
    window.addEventListener("message", function (event) {
      var msg = event.data;
      if (!msg || msg.source !== "sia-scene" || msg.type !== "values") return;
      var v = msg.values || {};
      Object.keys(v).forEach(function (k) { demo[k] = v[k]; liveHas[k] = true; });
      apply();
    });
    siaWidgetJsonFetch().then(function (r) { return r.json(); }).then(function (w) {
      var p = (w && (w.params || w.demo)) || {};
      Object.keys(p).forEach(function (k) { if (!queryHas[k] && !liveHas[k]) demo[k] = p[k]; });
      apply();
    }).catch(function () { apply(); });
  }
  if (document.readyState !== "loading") run(); else document.addEventListener("DOMContentLoaded", run);
})();
