/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/*
 * Real full-scheme screenshots for USER-STANDART-Projects examples.
 * Loads the program's own web/index.html in a private headless Edge (fresh
 * profile, free ports), injects the live palette and the example scheme via
 * the normal FBD state/render functions, hides editor chrome, fits the whole
 * drawing and saves one RGB viewport PNG: <example>/media/scheme.png.
 *
 * Usage: node tools/screenshot-fbd-examples.mjs [slug ...]
 * Default: the four original basic/CAN examples. It never edits example.json
 * or scheme/settings files, never uses the running program's UI or API to save,
 * and never launches/restarts the application.
 */
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createServer as createNetServer } from 'node:net';
import { createServer as createHttpServer } from 'node:http';
import { tmpdir } from 'node:os';
import { dirname, extname, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const WEB = join(ROOT, 'web');
const EXAMPLES = join(ROOT, 'Projects', 'USER-STANDART-Projects', 'examples');
const WIDTH = 1600, HEIGHT = 960;
const DEFAULT_SLUGS = ['and-two-buttons-relay', 'blink-relay', 'can-receiver-value-256', 'can-transmitter-value-256'];
const CHROME_CSS = [
  'html,body{width:100%!important;height:100%!important;margin:0!important;overflow:hidden!important}',
  'body{display:block!important}',
  '.topbar,.project-bar,.project-path-bar,.app-footer,.serial,.palette,.props,.toast,.projects-screen,.modal,.studio-bar,.empty-hint,.overlap-warn{display:none!important}',
  '.layout{display:block!important;width:100vw!important;height:100vh!important;min-height:0!important}',
  '#canvasWrap{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;min-height:0!important}'
].join('');
const MIME = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8', '.json': 'application/json; charset=utf-8', '.png': 'image/png', '.svg': 'image/svg+xml' };
const sleep = (ms) => new Promise((done) => setTimeout(done, ms));

async function freePort() {
  return await new Promise((done, fail) => {
    const s = createNetServer(); s.once('error', fail); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => done(p)); });
  });
}
function findEdge() {
  const p = [process.env['ProgramFiles(x86)'], process.env.ProgramFiles, process.env.LOCALAPPDATA].filter(Boolean)
    .map((base) => join(base, 'Microsoft', 'Edge', 'Application', 'msedge.exe')).find(existsSync);
  if (!p) throw new Error('Microsoft Edge not found');
  return p;
}
function serveWeb() {
  return new Promise((done, fail) => {
    const server = createHttpServer((req, res) => {
      try {
        let pathname = decodeURIComponent(new URL(req.url, 'http://127.0.0.1').pathname);
        if (pathname === '/') pathname = '/index.html';
        const file = resolve(WEB, '.' + pathname);
        if (!file.startsWith(WEB + sep) || !existsSync(file)) { res.writeHead(404); res.end('not found'); return; }
        res.writeHead(200, { 'Content-Type': MIME[extname(file).toLowerCase()] || 'application/octet-stream', 'Cache-Control': 'no-store' });
        res.end(readFileSync(file));
      } catch { res.writeHead(500); res.end('error'); }
    });
    server.once('error', fail);
    server.listen(0, '127.0.0.1', () => done(server));
  });
}
class CDP {
  constructor(url) { this.url = url; this.seq = 0; this.waiting = new Map(); }
  async open() {
    this.ws = new WebSocket(this.url);
    await new Promise((ok, bad) => { this.ws.onopen = ok; this.ws.onerror = () => bad(new Error('DevTools WebSocket failed')); });
    this.ws.onmessage = (event) => { const m = JSON.parse(event.data); if (m.id && this.waiting.has(m.id)) { this.waiting.get(m.id)(m); this.waiting.delete(m.id); } };
  }
  call(method, params = {}) { const id = ++this.seq; this.ws.send(JSON.stringify({ id, method, params })); return new Promise((ok) => this.waiting.set(id, ok)); }
  async ev(expression) {
    const reply = await this.call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (reply.error) throw new Error('Runtime.evaluate: ' + (reply.error.message || JSON.stringify(reply.error)));
    if (reply.result?.exceptionDetails) throw new Error('Page exception: ' + (reply.result.exceptionDetails.exception?.description || reply.result.exceptionDetails.text));
    return reply.result?.result?.value;
  }
  close() { try { this.ws?.close(); } catch {} }
}

async function main() {
  const requested = process.argv.slice(2).filter((a) => !a.startsWith('--'));
  const slugs = requested.length ? requested : DEFAULT_SLUGS;
  const config = JSON.parse(readFileSync(join(ROOT, 'config.json'), 'utf8'));
  const paletteUrl = `http://127.0.0.1:${Number(config.port)}/api/palette`;
  const live = (await (await fetch(paletteUrl, { signal: AbortSignal.timeout(15000) })).json()).blocks;
  if (!Array.isArray(live) || !live.length) throw new Error('Live palette is empty');
  const examples = slugs.map((slug) => {
    const folder = join(EXAMPLES, slug);
    const scheme = JSON.parse(readFileSync(join(folder, 'project', 'scheme.json'), 'utf8'));
    if (!Array.isArray(scheme.blocks) || !scheme.blocks.length) throw new Error('Empty scheme: ' + slug);
    if (!Array.isArray(scheme.wires)) throw new Error('No wires array: ' + slug);
    return { slug, folder, scheme };
  });

  const debugPort = await freePort();
  const profile = mkdtempSync(join(tmpdir(), 'fbd-example-shot-edge-'));
  const httpd = await serveWeb();
  const webPort = httpd.address().port;
  const child = spawn(findEdge(), ['--headless=new', '--remote-debugging-port=' + debugPort, '--remote-debugging-address=127.0.0.1',
    '--user-data-dir=' + profile, '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-sync',
    '--disable-background-networking', '--disable-component-update', '--disable-default-apps', '--disable-notifications', '--mute-audio',
    '--hide-scrollbars', `--window-size=${WIDTH},${HEIGHT}`, 'about:blank'], { stdio: 'ignore', windowsHide: true });
  child.on('error', () => {});
  let browser = null, page = null, edgeClosed = false;
  const closeEdge = async () => {
    if (edgeClosed) return; edgeClosed = true;
    if (browser) { try { await Promise.race([browser.call('Browser.close'), sleep(1500)]); } catch {} browser.close(); }
    page?.close();
    await new Promise((done) => httpd.close(done));
    await sleep(300);
    try { rmSync(profile, { recursive: true, force: true, maxRetries: 8, retryDelay: 200 }); } catch {}
  };
  try {
    let version = null;
    for (let i = 0; i < 120; i++) {
      try { const r = await fetch(`http://127.0.0.1:${debugPort}/json/version`); if (r.ok) { version = await r.json(); break; } } catch {}
      await sleep(100);
    }
    if (!version) throw new Error('Private Edge did not start');
    browser = new CDP(version.webSocketDebuggerUrl); await browser.open();
    const targets = await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json();
    const target = targets.find((t) => t.type === 'page' && t.url === 'about:blank') || targets.find((t) => t.type === 'page');
    if (!target) throw new Error('No page target');
    page = new CDP(target.webSocketDebuggerUrl); await page.open();
    await page.call('Page.enable'); await page.call('Runtime.enable');
    await page.call('Emulation.setDeviceMetricsOverride', { width: WIDTH, height: HEIGHT, deviceScaleFactor: 1, mobile: false });
    const rendered = [];
    for (const example of examples) {
      await page.call('Page.navigate', { url: `http://127.0.0.1:${webPort}/index.html?example-shot=${encodeURIComponent(example.slug)}` });
      let ready = false;
      for (let i = 0; i < 120; i++) {
        await sleep(100);
        try { ready = await page.ev(`Boolean(window.FBD && FBD.state && FBD.renderAll && FBD.canvasTheme && FBD.canvasTheme() === 'qubit-11' && document.readyState === 'complete')`); } catch {}
        if (ready) break;
      }
      if (!ready) throw new Error('FBD web/index.html did not become ready for ' + example.slug);
      await page.ev(`(() => { const s=document.createElement('style'); s.id='exampleShotChrome'; s.textContent=${JSON.stringify(CHROME_CSS)}; document.head.appendChild(s); return 'ok'; })()`);
      await page.ev(`FBD.handleMessage({type:'palette',blocks:${JSON.stringify(live)}}); 'ok'`);
      await page.ev(`(() => {
        FBD.clearSelection();
        FBD.state.scheme = FBD.normalizeScheme(${JSON.stringify(example.scheme)});
        FBD.renderAll();
        return 'ok';
      })()`);
      await page.ev(`document.fonts.ready.then(() => 'ok')`);
      await sleep(250);
      await page.ev(`FBD.fitToWindow(true); 'ok'`);
      await sleep(220);
      await page.ev(`(() => { FBD.fitToWindow(true); FBD.updateOverlaps(); return 'ok'; })()`);
      await sleep(180);
      const audit = await page.ev(`(() => {
        const rect = (el) => { const r=el.getBoundingClientRect(); return {id:el.dataset.id||'',left:r.left,top:r.top,right:r.right,bottom:r.bottom,width:r.width,height:r.height}; };
        const blocks=[...document.querySelectorAll('#blocks .fbd-block')].map(rect);
        const wires=[...document.querySelectorAll('#wires path[data-wire]')].map((el)=>({index:Number(el.dataset.wire),d:el.getAttribute('d')||'',stroke:getComputedStyle(el).stroke,...rect(el)}));
        const ports=[...document.querySelectorAll('#blocks .fbd-port')].map(rect);
        const within=(r)=>r.width>=0&&r.height>=0&&r.left>=-0.5&&r.top>=-0.5&&r.right<=innerWidth+0.5&&r.bottom<=innerHeight+0.5;
        const overlaps=[];
        for(let i=0;i<blocks.length;i++) for(let j=i+1;j<blocks.length;j++) {
          const a=blocks[i],b=blocks[j];
          if(Math.min(a.right,b.right)-Math.max(a.left,b.left)>0.5&&Math.min(a.bottom,b.bottom)-Math.max(a.top,b.top)>0.5) overlaps.push(a.id+' <> '+b.id);
        }
        const style=(sel,prop)=>getComputedStyle(document.querySelector(sel)).getPropertyValue(prop);
        return {
          vw:innerWidth,vh:innerHeight,dpr:devicePixelRatio,theme:FBD.canvasTheme(),zoom:FBD.state.zoom,
          expectedBlocks:${example.scheme.blocks.length},expectedWires:${example.scheme.wires.length},
          domBlocks:blocks.length,domWires:wires.length,domPorts:ports.length,
          blockIds:blocks.map(b=>b.id).sort(),wireIndices:wires.map(w=>w.index).sort((a,b)=>a-b),
          wireDrawn:wires.every(w=>w.d.length>1&&w.stroke!=='none'&&w.stroke!=='rgba(0, 0, 0, 0)'),
          outsideBlocks:blocks.filter(r=>!within(r)).map(r=>r.id),outsideWires:wires.filter(r=>!within(r)).map(r=>r.index),outsidePorts:ports.filter(r=>!within(r)).length,
          overlaps,overlapClasses:[...document.querySelectorAll('#blocks .fbd-block.overlap')].map(e=>e.dataset.id),
          hiddenChrome:['.topbar','.palette','.props','.app-footer','.serial'].every(s=>style(s,'display')==='none'),
          bodyClass:document.body.className,selection:Array.isArray(FBD.state.selection)?FBD.state.selection.length:null,
          canvas:{left:blocks.length?Math.min(...blocks.map(b=>b.left)):0,top:blocks.length?Math.min(...blocks.map(b=>b.top)):0,right:blocks.length?Math.max(...blocks.map(b=>b.right)):0,bottom:blocks.length?Math.max(...blocks.map(b=>b.bottom)):0}
        };
      })()`);
      const expectedIds = example.scheme.blocks.map((b) => b.id).sort();
      const errors = [];
      if (audit.vw !== WIDTH || audit.vh !== HEIGHT || audit.dpr !== 1) errors.push('viewport ' + JSON.stringify([audit.vw, audit.vh, audit.dpr]));
      if (audit.domBlocks !== audit.expectedBlocks) errors.push(`blocks DOM ${audit.domBlocks} != ${audit.expectedBlocks}`);
      if (audit.domWires !== audit.expectedWires) errors.push(`wires DOM ${audit.domWires} != ${audit.expectedWires}`);
      if (JSON.stringify(audit.blockIds) !== JSON.stringify(expectedIds)) errors.push('block ids differ');
      if (JSON.stringify(audit.wireIndices) !== JSON.stringify(Array.from({ length: audit.expectedWires }, (_, i) => i))) errors.push('wire indices differ');
      if (!audit.wireDrawn) errors.push('some wires have no stroke/path');
      if (audit.outsideBlocks.length) errors.push('blocks outside frame: ' + audit.outsideBlocks.join(', '));
      if (audit.outsideWires.length) errors.push('wires outside frame: ' + audit.outsideWires.join(', '));
      if (audit.outsidePorts) errors.push('ports outside frame: ' + audit.outsidePorts);
      if (audit.overlaps.length || audit.overlapClasses.length) errors.push('overlaps: ' + JSON.stringify(audit.overlaps || audit.overlapClasses));
      if (!audit.hiddenChrome) errors.push('editor chrome still visible');
      if (audit.selection) errors.push('selection not cleared');
      if (errors.length) throw new Error(example.slug + ': ' + errors.join('; ') + ' | ' + JSON.stringify(audit));
      const shot = await page.call('Page.captureScreenshot', { format: 'png', fromSurface: true });
      if (!shot.result?.data) throw new Error('No screenshot data for ' + example.slug);
      const png = Buffer.from(shot.result.data, 'base64');
      if (png.readUInt32BE(0) !== 0x89504e47 || png.readUInt32BE(16) !== WIDTH || png.readUInt32BE(20) !== HEIGHT) throw new Error('Unexpected PNG header for ' + example.slug);
      rendered.push({ ...example, png, sha256: createHash('sha256').update(png).digest('hex'), audit });
    }
    for (const r of rendered) {
      mkdirSync(join(r.folder, 'media'), { recursive: true });
      writeFileSync(join(r.folder, 'media', 'scheme.png'), r.png);
      console.log(`${r.slug}: ${WIDTH}x${HEIGHT}, ${r.png.length} bytes, sha256=${r.sha256}, zoom=${r.audit.zoom}, blocks=${r.audit.domBlocks}, wires=${r.audit.domWires}, ports=${r.audit.domPorts}, overlaps=0, outside=0`);
    }
  } finally { await closeEdge(); }
}
main().catch((error) => { console.error('Example screenshot: ' + error.message); process.exitCode = 1; });
