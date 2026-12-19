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
  function num(v, fb){ var n=Number(String(v==null?"":v).replace(",",".")); return isFinite(n)?n:fb; }

  function makeVac(){
    var cx=100,cy=100;
    function pol(r,a){var t=a*Math.PI/180;return[cx+r*Math.sin(t),cy-r*Math.cos(t)];}
    function arc(r,a0,a1){var p0=pol(r,a0),p1=pol(r,a1),lg=(a1-a0)>180?1:0;return "M"+p0[0].toFixed(2)+" "+p0[1].toFixed(2)+" A"+r+" "+r+" 0 "+lg+" 1 "+p1[0].toFixed(2)+" "+p1[1].toFixed(2);}
    function ang(v,vmin,vmax){return -125+((v-vmin)/((vmax-vmin)||1))*250;}
    var wrap=document.createElement("div");wrap.className="pgw";
    var head=document.createElement("div");head.className="mhead";
    head.innerHTML='<span class="vtitle"></span><span class="mmod"></span>';
    wrap.appendChild(head);
    var s=svg("svg",{viewBox:"0 0 200 200","class":"vdial"});
    var defs=svg("defs",{});
    function lg(id,stops,x1,y1,x2,y2){var g=svg("linearGradient",{id:id,x1:x1,y1:y1,x2:x2,y2:y2});stops.forEach(function(st){g.appendChild(svg("stop",{offset:st[0],"stop-color":st[1]}));});defs.appendChild(g);}
    function rg(id,stops,ccx,ccy,rr){var g=svg("radialGradient",{id:id,cx:ccx,cy:ccy,r:rr});stops.forEach(function(st){g.appendChild(svg("stop",{offset:st[0],"stop-color":st[1]}));});defs.appendChild(g);}
    lg("vgBez",[["0%","#4a5568"],["30%","#2b3547"],["55%","#10161f"],["82%","#38445a"],["100%","#161d2a"]],"0%","0%","100%","100%");
    rg("vgFace",[["0%","#18243f"],["70%","#101a30"],["100%","#0a1224"]],"50%","36%","78%");
    rg("vgHub",[["0%","#f8fafc"],["55%","#cdd6e2"],["100%","#475569"]],"35%","32%","75%");
    lg("vgGlare",[["0%","rgba(255,255,255,.45)"],["60%","rgba(255,255,255,.1)"],["100%","rgba(255,255,255,0)"]],"0%","0%","0%","100%");
    s.appendChild(defs);
    s.appendChild(svg("circle",{cx:cx,cy:cy,r:96,"class":"vbezel"}));
    s.appendChild(svg("circle",{cx:cx,cy:cy,r:85,"class":"vface"}));
    var zonesGroup=svg("g",{});
    s.appendChild(zonesGroup);
    var ticksGroup=svg("g",{});
    s.appendChild(ticksGroup);
    var tu=svg("text",{x:cx,y:124,"class":"vlab","text-anchor":"middle"});s.appendChild(tu);
    var tu2=svg("text",{x:cx,y:138,"class":"vlab2","text-anchor":"middle"});s.appendChild(tu2);
    var tb=svg("text",{x:cx,y:152,"class":"vbrand2","text-anchor":"middle"});s.appendChild(tb);
    var g=svg("g",{"class":"vneedle"});
    g.appendChild(svg("polygon",{points:"100,36 97.8,104 102.2,104"}));
    g.appendChild(svg("polygon",{points:"98,102 102,102 100,118"}));
    s.appendChild(g);
    s.appendChild(svg("circle",{cx:cx,cy:cy,r:7,"class":"vhub"}));
    function screw(k){var a=(45+90*k)*Math.PI/180;var px=cx+90*Math.sin(a),py=cy-90*Math.cos(a);s.appendChild(svg("circle",{cx:px.toFixed(2),cy:py.toFixed(2),r:3.2,"class":"vscrew"}));var sa=a+0.65;var dx=1.9*Math.sin(sa),dy=-1.9*Math.cos(sa);s.appendChild(svg("line",{x1:(px-dx).toFixed(2),y1:(py-dy).toFixed(2),x2:(px+dx).toFixed(2),y2:(py+dy).toFixed(2),"class":"vslot"}));}
    [0,1,2,3].forEach(screw);
    s.appendChild(svg("ellipse",{cx:74,cy:70,rx:52,ry:27,"class":"vglare",transform:"rotate(-24 74 70)"}));
    wrap.appendChild(s);
    var val=document.createElement("div");val.className="vval";
    val.innerHTML='<span class="dv">0.0</span><span class="u"></span>';
    wrap.appendChild(val);
    var sub=document.createElement("div");sub.className="vsub";
    wrap.appendChild(sub);
    var chips=document.createElement("div");chips.className="vchips";
    chips.innerHTML='<span class="vchip vac">ВАКУУМ</span><span class="vchip alm">АВАРИЯ</span>';
    wrap.appendChild(chips);
    var lab=document.createElement("div");lab.className="dlab";
    wrap.appendChild(lab);
    var dv=val.querySelector(".dv"), uv=val.querySelector(".u");

    function drawStatic(vmin,vmax,warnHigh){
      while(zonesGroup.firstChild) zonesGroup.removeChild(zonesGroup.firstChild);
      var zones=[{from:vmin,to:0,cls:"vz-b"},{from:warnHigh,to:vmax,cls:"vz-r"}];
      zones.forEach(function(z){var a0=ang(Math.max(z.from,vmin),vmin,vmax),a1=ang(Math.min(z.to,vmax),vmin,vmax);if(a1>a0) zonesGroup.appendChild(svg("path",{d:arc(82,a0,a1),"class":"vzone "+z.cls}));});
      while(ticksGroup.firstChild) ticksGroup.removeChild(ticksGroup.firstChild);
      var N=10;
      for(var i=0;i<=N;i++){
        var vv=vmin+(vmax-vmin)*i/N,a=ang(vv,vmin,vmax);
        var o1=pol(78,a),o2=pol(66,a);
        ticksGroup.appendChild(svg("line",{x1:o1[0].toFixed(2),y1:o1[1].toFixed(2),x2:o2[0].toFixed(2),y2:o2[1].toFixed(2),"class":"vtickM"}));
        if(i<N){var a2=ang(vv+(vmax-vmin)/(2*N),vmin,vmax);var m1=pol(78,a2),m2=pol(73,a2);ticksGroup.appendChild(svg("line",{x1:m1[0].toFixed(2),y1:m1[1].toFixed(2),x2:m2[0].toFixed(2),y2:m2[1].toFixed(2),"class":"vtickm"}));}
        var tp=pol(55,a);var tx=svg("text",{x:tp[0].toFixed(2),y:tp[1].toFixed(2),"class":"vnum","text-anchor":"middle","dominant-baseline":"middle"});tx.textContent=String(Math.round(vv));ticksGroup.appendChild(tx);
      }
      for(var b=Math.ceil(vmin/2)*2;b<=vmax;b+=2){
        var ab=ang(b,vmin,vmax);
        var i1=pol(44,ab),i2=pol(50,ab);
        ticksGroup.appendChild(svg("line",{x1:i1[0].toFixed(2),y1:i1[1].toFixed(2),x2:i2[0].toFixed(2),y2:i2[1].toFixed(2),"class":"vticki"}));
        var tp2=pol(36,ab);var tx2=svg("text",{x:tp2[0].toFixed(2),y:tp2[1].toFixed(2),"class":"vnum2","text-anchor":"middle","dominant-baseline":"middle"});tx2.textContent=(b/10).toFixed(1);ticksGroup.appendChild(tx2);
      }
      function zlab(txt,a,cls){var p=pol(60,a);var rot=(a<0)?(a+90):(a-90);var t=svg("text",{x:p[0].toFixed(2),y:p[1].toFixed(2),"class":"vzonetxt "+cls,"text-anchor":"middle","dominant-baseline":"middle",transform:"rotate("+rot.toFixed(1)+" "+p[0].toFixed(2)+" "+p[1].toFixed(2)+")"});t.textContent=txt;ticksGroup.appendChild(t);}
      if(vmin < 0 && 0 <= vmax) zlab("ВАКУУМ",ang(Math.max(vmin,-0.5),vmin,vmax),"b");
      if(warnHigh <= vmax) zlab("АВАРИЯ",ang(Math.min(vmax, (warnHigh+vmax)/2),vmin,vmax),"r");
    }

    var lastKey="";
    function update(cfg){
      var vmin=num(cfg.min,-1), vmax=num(cfg.max,9); if(vmax<=vmin) vmax=vmin+1;
      var warnHigh=num(cfg.warnHigh, 7.5);
      var key=[vmin,vmax,warnHigh].join("|");
      if(key!==lastKey){ drawStatic(vmin,vmax,warnHigh); lastKey=key; }
      var v=num(cfg.value,0);
      var f=(v-vmin)/((vmax-vmin)||1); f=Math.max(0,Math.min(1,f));
      g.setAttribute("transform","rotate("+(-125+f*250).toFixed(2)+" "+cx+" "+cy+")");
      var dec=num(cfg.decimals,1); dec=Math.max(0,Math.min(3,Math.round(dec)));
      dv.textContent=((v>=0)?"+":"")+v.toFixed(dec);
      dv.style.color=(v<0)?"#7dd3fc":(v>warnHigh)?"#f87171":"#e2e8f0";
      uv.textContent = cfg.unit!=null?cfg.unit:"бар";
      var unit2 = cfg.unit2!=null?cfg.unit2:"МПа";
      var m2=v/10; sub.textContent=((m2>=0)?"+":"-")+Math.abs(m2).toFixed(2)+" "+unit2;
      wrap.querySelector(".vtitle").textContent = cfg.title!=null?cfg.title:"Вакуум / Давление";
      tu.textContent = String(cfg.unit!=null?cfg.unit:"бар").toUpperCase();
      tu2.textContent = String(unit2).toUpperCase();
      tb.textContent = "";
      lab.textContent = cfg.label!=null?cfg.label:(vmin+" … "+vmax+" "+(cfg.unit||"бар")+" / "+unit2);
    }
    return { el: wrap, update: update };
  }

  function run() {
    var demo = { title: "Вакуум / Давление", value: 3.9, unit: "бар", unit2: "МПа", min: -1, max: 9, warnHigh: 7.5, decimals: 1 };
    var query = new URLSearchParams(window.location.search || "");
    var queryHas = {}, liveHas = {};
    function applyQuery() {
      ["title","value","unit","unit2","min","max","warnHigh","decimals","label"].forEach(function (k) {
        if (query.get(k) != null) { demo[k] = query.get(k); queryHas[k] = true; }
      });
    }
    applyQuery();
    var root = document.getElementById("wb");
    var g = makeVac();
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
