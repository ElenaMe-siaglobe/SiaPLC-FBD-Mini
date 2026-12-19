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
  var NS="http://www.w3.org/2000/svg";
  function svg(t,a){var e=document.createElementNS(NS,t);for(var k in a)e.setAttribute(k,a[k]);return e;}
  function esc(s){return String(s==null?"":s).replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;");}
  function num(v, fb){ var n=Number(String(v==null?"":v).replace(",",".")); return isFinite(n)?n:fb; }

  function makeArcG(){
    var cx=100,cy=108,R=76;
    function pol(r,a){var t=a*Math.PI/180;return[cx+r*Math.sin(t),cy-r*Math.cos(t)];}
    function arc(r,a0,a1){var p0=pol(r,a0),p1=pol(r,a1),lg=(a1-a0)>180?1:0;return "M"+p0[0].toFixed(2)+" "+p0[1].toFixed(2)+" A"+r+" "+r+" 0 "+lg+" 1 "+p1[0].toFixed(2)+" "+p1[1].toFixed(2);}
    function ang(v,vmin,vmax){return -120+((v-vmin)/((vmax-vmin)||1))*240;}
    var wrap=document.createElement("div");wrap.className="arcc";
    var head=document.createElement("div");head.className="ahead";
    head.innerHTML='<span class="atitle"></span><span class="amod"></span>';
    wrap.appendChild(head);
    var img=document.createElement("div");img.className="aimg";
    var s=svg("svg",{viewBox:"0 0 200 156","class":"adial"});
    s.appendChild(svg("path",{d:arc(R,-120,120),"class":"atrack"}));
    var zonesGroup = svg("g",{});
    s.appendChild(zonesGroup);
    for(var i=0;i<=10;i++){
      var a=ang(i,0,10);
      var major=(i%2===0);
      var r1=(major?66:64),r2=58;
      var o1=pol(r1,a),o2=pol(r2,a);
      s.appendChild(svg("line",{x1:o1[0].toFixed(2),y1:o1[1].toFixed(2),x2:o2[0].toFixed(2),y2:o2[1].toFixed(2),"class":major?"atickM":"atick"}));
      if(major){var tp=pol(45,a);var tx=svg("text",{x:tp[0].toFixed(2),y:tp[1].toFixed(2),"class":"anum","text-anchor":"middle","dominant-baseline":"middle"});tx.textContent=String(i); tx.dataset.idx=i; s.appendChild(tx);} 
    }
    var vp=svg("path",{d:arc(R,-120,120),"class":"aval-arc"});
    var L=2*Math.PI*R*240/360;
    vp.style.strokeDasharray=String(L);vp.style.strokeDashoffset=String(L);
    s.appendChild(vp);
    s.appendChild(svg("circle",{cx:cx,cy:cy,r:7,"class":"acap"}));
    img.appendChild(s);
    var ov=document.createElement("div");ov.className="aval";
    ov.innerHTML='<span class="dv">0.0</span><span class="u"></span>';
    img.appendChild(ov);
    wrap.appendChild(img);
    var lab=document.createElement("div");lab.className="dlab";
    wrap.appendChild(lab);
    var dv=ov.querySelector(".dv"), uv=ov.querySelector(".u");
    var nums = s.querySelectorAll(".anum");

    function zoneColor(v,warn,alarm){return (v>=alarm)?"#ef4444":(v>=warn)?"#eab308":"#22c55e";}
    function update(cfg){
      var vmin=num(cfg.min,0), vmax=num(cfg.max,10); if(vmax<=vmin) vmax=vmin+1;
      var warn=num(cfg.warn, vmin+(vmax-vmin)*0.6), alarm=num(cfg.alarm, vmin+(vmax-vmin)*0.82);
      var v=num(cfg.value,vmin);
      var f=(v-vmin)/((vmax-vmin)||1); f=Math.max(0,Math.min(1,f));
      vp.style.strokeDashoffset=String(L*(1-f));
      var c=zoneColor(v,warn,alarm);
      vp.style.stroke=c; vp.style.color=c;
      var dec=num(cfg.decimals,1); dec=Math.max(0,Math.min(3,Math.round(dec)));
      dv.textContent=(isFinite(v)?v.toFixed(dec):String(v));
      dv.style.color=c;
      uv.textContent = cfg.unit!=null?cfg.unit:"";
      wrap.querySelector(".atitle").textContent = cfg.title!=null?cfg.title:"Давление";
      lab.textContent = cfg.label!=null?cfg.label:(vmin+" … "+vmax+" "+(cfg.unit||""));
      while(zonesGroup.firstChild) zonesGroup.removeChild(zonesGroup.firstChild);
      var zs=[{from:vmin,to:warn,cls:"az-g"},{from:warn,to:alarm,cls:"az-y"},{from:alarm,to:vmax,cls:"az-r"}];
      zs.forEach(function(z){var a0=ang(Math.max(z.from,vmin),vmin,vmax),a1=ang(Math.min(z.to,vmax),vmin,vmax); if(a1>a0) zonesGroup.appendChild(svg("path",{d:arc(R,a0,a1),"class":"az "+z.cls}));});
      for(var i=0;i<nums.length;i++){ var idx=parseInt(nums[i].dataset.idx||"0",10); nums[i].textContent=String(Math.round(vmin+(vmax-vmin)*idx/10)); }
    }
    return { el: wrap, update: update };
  }

  function run() {
    var demo = { title: "Давление", value: 4.2, unit: "бар", min: 0, max: 10, warn: 6, alarm: 8.2, decimals: 1 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      ["title","value","unit","min","max","warn","alarm","decimals","label"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery();
    var root = document.getElementById("wb");
    var g = makeArcG();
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
