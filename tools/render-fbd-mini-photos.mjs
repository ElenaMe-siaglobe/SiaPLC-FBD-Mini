/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-FBD-Mini (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
/*
 * Photo Studio portraits for the FBD passport gallery.
 *
 * The old 170 PNGs are the canon and this tool never touches them in normal mode.
 * It reads the live palette from the running SiaPLC-FBD-Mini API, opens the
 * program's own web/index.html?studio=<id>&clean=1 in a private headless Edge
 * (temporary profile and free local debugging port), lets FBD.buildCard() draw
 * one block, and screenshots that real DOM. Nothing is drawn by this script.
 *
 * Usage (from the project directory):
 *   node tools/render-fbd-mini-photos.mjs
 *       Render only live passports that have no existing image mapping.
 *       Update gallery.json and keep all existing entries and files untouched.
 *
 *   node tools/render-fbd-mini-photos.mjs --force
 *       Re-shoot only the 26 portraits added on 2026-12-20.
 *
 *   node tools/render-fbd-mini-photos.mjs --id=logic.event_log
 *       Re-shoot explicitly named blocks (repeat --id for several).
 *
 * The running program is only read through GET /api/palette. It is not rebuilt,
 * restarted, modified, or asked to save anything. SiaWidgetInspector is for HMI
 * widgets and is not involved in FBD rendering.
 */
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const WIDGETS = join(ROOT, 'assets', 'fbd-mini', 'widgets');
const GALLERY = join(WIDGETS, 'gallery.json');
const STUDIO_HTML = join(ROOT, 'web', 'index.html');
const PAGE_WIDTH = 800;
const CANVAS_WIDTH = 560;
const OUT_WIDTH = 600;
const RIGHT_PAD = OUT_WIDTH - CANVAS_WIDTH;
const CANON_GUTTER = 74;
const DEFAULT_OUTER_WIDTH = 252; // 250px content + 1px borders in the old canon.
const DEFAULT_SCALE = 2.092;     // 250px content -> 523px, centred in the 560px studio canvas.
const FRAME_BG = '#f3f6fb';

// Added on 2026-12-20 to the 170 already valid canonical screenshots.
const RESTORED_IDS = Object.freeze([
  'display.max7219_matrix', 'display.max7219_matrix_probe', 'hmi.web_header',
  'io.can_bool_to_byte', 'io.can_byte_to_bool', 'io.can_bytes_to_float',
  'io.can_bytes_to_string', 'io.can_float_to_bytes', 'io.can_rx', 'io.can_rx_data',
  'io.can_string_to_bytes', 'io.can_text_collector', 'io.can_text_part',
  'io.can_tx', 'io.can_tx_data', 'logic.call', 'logic.clock_face', 'logic.constant',
  'logic.decode', 'logic.event_log', 'logic.keybase', 'logic.line', 'logic.sim_line',
  'time.split', 'ui.screen_panel', 'web.dashboard'
]);

// The 170 old PNGs are dark cards on a pale studio canvas. The current live
// configuration uses the warm LUMA-1 theme, so it cannot be used for this set.
// These tokens are the dark tokens of web/fbd-base.css plus the dark completion
// tokens required by FBD.visualGlyph(); the gradient direction, content-box
// width and 74px vertical gutter reproduce the old canonical frames. Applied
// in the private page only; no project source file or user setting is changed.
const CANON_CSS = [
  ':root{',
  '--line-strong:#2b3d5f;--blue:#4f8cff;--green:#34d399;--green-soft:#0f332c;',
  '--acc-hover:#5a9bff;--acc-soft:#12335c;--acc-text:#e8eefb;',
  '--alarm:#ff6b6b;--alarm-soft:#3a1b22;--primary:#2f7bff;--primary-fg:#ffffff;',
  '--input-bg:#070b14;',
  '}',
  '.studio-mode .fbd-block{',
  'box-sizing:content-box;',
  'background:linear-gradient(180deg,var(--panel2),var(--panel));',
  '}'
].join('');

const sleep = (ms) => new Promise((done) => setTimeout(done, ms));
const sha256 = (buffer) => createHash('sha256').update(buffer).digest('hex');

function parseArgs(argv) {
  const ids = [];
  for (const arg of argv) {
    if (arg.startsWith('--id=')) ids.push(...arg.slice(5).split(',').map((part) => part.trim()).filter(Boolean));
    else if (arg !== '--force') throw new Error('Unknown argument: ' + arg);
  }
  return { force: argv.includes('--force'), ids };
}

function readPort() {
  const config = JSON.parse(readFileSync(join(ROOT, 'config.json'), 'utf8'));
  const port = Number(config.port);
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new Error('No valid port in config.json');
  return port;
}

function findEdge() {
  const candidates = [
    process.env['ProgramFiles(x86)'] && join(process.env['ProgramFiles(x86)'], 'Microsoft', 'Edge', 'Application', 'msedge.exe'),
    process.env.ProgramFiles && join(process.env.ProgramFiles, 'Microsoft', 'Edge', 'Application', 'msedge.exe'),
    process.env.LOCALAPPDATA && join(process.env.LOCALAPPDATA, 'Microsoft', 'Edge', 'Application', 'msedge.exe')
  ].filter(Boolean);
  const edge = candidates.find((candidate) => existsSync(candidate));
  if (!edge) throw new Error('Microsoft Edge not found');
  return edge;
}

async function freePort() {
  return await new Promise((done, fail) => {
    const server = createServer();
    server.once('error', fail);
    server.listen(0, '127.0.0.1', () => {
      const { port } = server.address();
      server.close(() => done(port));
    });
  });
}

class CDP {
  constructor(url) { this.url = url; this.seq = 0; this.waiting = new Map(); }
  async open() {
    this.ws = new WebSocket(this.url);
    await new Promise((done, fail) => {
      this.ws.onopen = done;
      this.ws.onerror = () => fail(new Error('Cannot open DevTools WebSocket'));
    });
    this.ws.onmessage = (event) => {
      const message = JSON.parse(event.data);
      if (!message.id || !this.waiting.has(message.id)) return;
      this.waiting.get(message.id)(message);
      this.waiting.delete(message.id);
    };
  }
  call(method, params = {}) {
    const id = ++this.seq;
    this.ws.send(JSON.stringify({ id, method, params }));
    return new Promise((done) => this.waiting.set(id, done));
  }
  async ev(expression) {
    const reply = await this.call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (reply.error) throw new Error(methodError('Runtime.evaluate', reply.error));
    if (reply.result?.exceptionDetails) {
      const detail = reply.result.exceptionDetails;
      throw new Error('Page JS exception: ' + (detail.exception?.description || detail.text || JSON.stringify(detail)));
    }
    return reply.result?.result?.value;
  }
  close() { try { this.ws?.close(); } catch {} }
}

function methodError(method, error) {
  return method + ': ' + (error.message || JSON.stringify(error));
}

async function launchEdge() {
  const port = await freePort();
  const profile = mkdtempSync(join(tmpdir(), 'fbd-mini-photo-edge-'));
  const child = spawn(findEdge(), [
    '--headless=new', '--remote-debugging-port=' + port, '--remote-debugging-address=127.0.0.1',
    '--user-data-dir=' + profile, '--no-first-run', '--no-default-browser-check',
    '--disable-extensions', '--disable-sync', '--disable-background-networking',
    '--disable-component-update', '--disable-default-apps', '--disable-notifications',
    '--mute-audio', '--hide-scrollbars', '--window-size=1000,1000', 'about:blank'
  ], { stdio: 'ignore', windowsHide: true });
  child.on('error', () => {});
  let version = null;
  for (let attempt = 0; attempt < 120; attempt++) {
    try {
      const response = await fetch(`http://127.0.0.1:${port}/json/version`);
      if (response.ok) { version = await response.json(); break; }
    } catch {}
    await sleep(100);
  }
  if (!version) throw new Error('Private headless Edge did not expose its DevTools endpoint');
  return { port, profile, version };
}

async function pageSocketUrl(port, create = false) {
  if (create) {
    const response = await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: 'PUT' });
    if (!response.ok) throw new Error('Cannot create a compositor page: HTTP ' + response.status);
    return (await response.json()).webSocketDebuggerUrl;
  }
  const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  const page = list.find((target) => target.type === 'page' && target.url === 'about:blank')
    || list.find((target) => target.type === 'page');
  if (!page) throw new Error('No page target in private Edge');
  return page.webSocketDebuggerUrl;
}

async function closeEdge(edge, browser) {
  try { await Promise.race([browser.call('Browser.close'), sleep(1500)]); } catch {}
  browser.close();
  await sleep(350);
  try { rmSync(edge.profile, { recursive: true, force: true, maxRetries: 8, retryDelay: 200 }); } catch {}
}

function itemFor(passport, slug) {
  return {
    id: passport.id,
    name: passport.name,
    group: passport.group,
    desc: passport.human?.problem || '',
    how: passport.human?.how || '',
    inputs: (passport.inputs || []).map((port) => port.id).join(', '),
    outputs: (passport.outputs || []).map((port) => port.id).join(', '),
    image: slug + '/' + passport.id + '.png'
  };
}

function loadGallery() {
  const gallery = JSON.parse(readFileSync(GALLERY, 'utf8'));
  if (!Array.isArray(gallery.groups)) throw new Error('gallery.json has no groups');
  return gallery;
}

function galleryItems(gallery) {
  const items = [];
  for (const group of gallery.groups) for (const item of group.items || []) items.push(item);
  return items;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  const apiPort = readPort();
  const paletteUrl = `http://127.0.0.1:${apiPort}/api/palette`;
  let palette;
  try {
    const response = await fetch(paletteUrl, { signal: AbortSignal.timeout(15000) });
    if (!response.ok) throw new Error('HTTP ' + response.status);
    palette = await response.json();
  } catch (error) {
    throw new Error(`Live API ${paletteUrl} is unavailable (${error.message}). Start the existing SiaPLC-FBD-Mini normally; this tool does not launch, rebuild or restart it.`);
  }
  const live = Array.isArray(palette.blocks) ? palette.blocks : [];
  if (!live.length) throw new Error('Live /api/palette returned no blocks');
  const liveById = new Map(live.map((block) => [block.id, block]));
  if (liveById.size !== live.length) throw new Error('Live palette contains duplicate ids');

  const gallery = loadGallery();
  const beforeItems = galleryItems(gallery);
  const mapped = new Map(beforeItems.map((item) => [item.id, item]));
  const groupByTitle = new Map(gallery.groups.map((group) => [group.title, group]));

  let targets;
  if (args.force || args.ids.length) {
    const wanted = new Set(args.ids);
    if (args.force) for (const id of RESTORED_IDS) wanted.add(id);
    for (const id of wanted) if (!liveById.has(id)) throw new Error('No live passport with id ' + id);
    targets = live.filter((block) => wanted.has(block.id));
  } else {
    targets = live.filter((block) => {
      const item = mapped.get(block.id);
      return !item?.image || !existsSync(join(WIDGETS, item.image));
    });
  }

  if (!targets.length) {
    const missing = live.filter((block) => !mapped.has(block.id)).map((block) => block.id);
    console.log(`Live passports: ${live.length}; gallery: ${beforeItems.filter((item) => liveById.has(item.id)).length}; missing images: ${missing.length}. Nothing to render. Use --force to re-shoot the 26 restored portraits.`);
    if (missing.length) process.exitCode = 1;
    return;
  }

  const knownSlugByGroup = new Map([
    ['Входы', 'inputs'], ['Датчики', 'sensors'], ['Дисплеи и индикация', 'displays'],
    ['Исполнительные устройства', 'actuators'], ['Связь и сеть', 'network'],
    ['Логические операции', 'logic'], ['Триггеры и счётчики', 'triggers'], ['Таймеры', 'timers'],
    ['Математика', 'math'], ['Строки и данные', 'data'], ['Веб-кубики', 'web'],
    ['ПЛК (визуал)', 'plc']
  ]);
  for (const block of targets) {
    if (!groupByTitle.has(block.group) && !knownSlugByGroup.has(block.group)) {
      throw new Error(`No gallery group for ${block.id}: ${JSON.stringify(block.group)}`);
    }
  }

  const edge = await launchEdge();
  const browser = new CDP(edge.version.webSocketDebuggerUrl);
  let page = null;
  let comp = null;
  try {
    await browser.open();
    page = new CDP(await pageSocketUrl(edge.port));
    await page.open();
    await page.call('Page.enable');
    await page.call('Runtime.enable');
    comp = new CDP(await pageSocketUrl(edge.port, true));
    await comp.open();
    await comp.call('Page.enable');
    await comp.call('Runtime.enable');

    const studioUrl = pathToFileURL(STUDIO_HTML).href;
    const paletteJson = JSON.stringify(live);
    const rendered = [];

    for (const block of targets) {
      const id = block.id;
      await page.call('Emulation.setDeviceMetricsOverride', { width: 900, height: 1000, deviceScaleFactor: 1, mobile: false });
      const nav = await page.call('Page.navigate', { url: studioUrl + '?studio=' + encodeURIComponent(id) + '&clean=1' });
      if (nav.error) throw new Error(methodError('Page.navigate', nav.error));
      let active = false;
      for (let attempt = 0; attempt < 120; attempt++) {
        await sleep(100);
        try { active = await page.ev('Boolean(window.FBD && FBD.studioActive)'); } catch {}
        if (active) break;
      }
      if (!active) throw new Error('Photo Studio did not open the block ' + id);

      // Live API is authoritative: its card lines/ports/short names are newer than web/palette.js.
      await page.ev(`FBD.handleMessage({type:'palette',blocks:${paletteJson}}); FBD.enterStudio(${JSON.stringify(id)}); 'ok'`);
      const kind = await page.ev(`(() => { const b=document.querySelector('.studio-mode .fbd-block'); return b.classList.contains('fbd-visual') ? 'visual' : 'plain'; })()`);
      if (!['visual', 'plain'].includes(kind)) throw new Error('Unsupported block kind for ' + id + ': ' + kind);

      // Photo Studio currently omits block.view, which selects the compact chip.
      // 'text' is the FBD renderer's own full portrait view: icon, name, typed ports.
      await page.ev(`FBD.state.scheme.blocks[0].view='text'; FBD.renderAll(); 'ok'`);
      await sleep(100);

      // Same dark canonical palette as the old 170 PNGs (private page only).
      await page.ev(`(() => {
        if (document.getElementById('fbdCanonPhotoStyle')) return 'ok';
        const style=document.createElement('style');
        style.id='fbdCanonPhotoStyle';
        style.textContent=${JSON.stringify(CANON_CSS)};
        document.head.appendChild(style);
        return 'ok';
      })()`);

      // Unnamed web-cube blocks are painted amber with "назовите блок" while editing.
      // A portrait is the named example block, as in the old canon, so give the
      // preview instance the passport's own name (the summary text is unchanged).
      const titleFix = await page.ev(`(() => {
        const bl=FBD.state.scheme.blocks[0];
        if (bl.params && bl.params.title === '' && FBD.needsName && FBD.needsName(bl)) {
          bl.params.title=FBD.passportById(bl.passport).name;
          FBD.renderAll();
          return true;
        }
        return false;
      })()`);

      const sizing = await page.ev(`(() => {
        const b=document.querySelector('.studio-mode .fbd-block');
        b.style.transform='translate(-50%,-50%) scale(1)';
        const inspect=()=>{
          const q=b.getBoundingClientRect();
          const nodes=[...b.querySelectorAll('.plabel,.ptype,.fbd-port,.chip-label,.nm,.ic,.pin-badge,.name-need')];
          const rects=nodes.map(e=>({e,r:e.getBoundingClientRect()}));
          const outside=rects.map(({e,r})=>({
            cls:String(e.className),text:(e.textContent||'').trim(),
            overLeft:Math.round((q.left-r.left)*10)/10,overRight:Math.round((r.right-q.right)*10)/10,
            overTop:Math.round((q.top-r.top)*10)/10,overBottom:Math.round((r.bottom-q.bottom)*10)/10
          })).filter(x=>x.overLeft>0.8||x.overRight>0.8||x.overTop>0.8||x.overBottom>0.8);
          const clipped=[...b.querySelectorAll('.nm,.plabel,.ptype,.chip-label,.fbd-card span,.visual-label')].filter(e=>e.scrollWidth>e.clientWidth+1||e.scrollHeight>e.clientHeight+1).map(e=>({cls:String(e.className),text:e.textContent}));
          const overlaps=[];
          for(let i=0;i<rects.length;i++) for(let j=i+1;j<rects.length;j++) {
            const a=rects[i],c=rects[j];
            if(a.e.contains(c.e)||c.e.contains(a.e)) continue;
            const dx=Math.min(a.r.right,c.r.right)-Math.max(a.r.left,c.r.left);
            const dy=Math.min(a.r.bottom,c.r.bottom)-Math.max(a.r.top,c.r.top);
            if(dx>1.2&&dy>1.2) overlaps.push(a.e.textContent+' <> '+c.e.textContent);
          }
          return {w:b.offsetWidth,h:b.offsetHeight,outside,clipped,overlaps};
        };
        const original=inspect();
        let natural=null;
        if(original.outside.length){
          b.style.width='auto';
          natural=inspect();
          const naturalContentWidth=b.offsetWidth-2;
          b.style.width=naturalContentWidth+'px';
        }
        const final=inspect();
        return {originalWidth:${DEFAULT_OUTER_WIDTH},width:b.offsetWidth,height:b.offsetHeight,kind:${JSON.stringify(kind)},titleFix:${JSON.stringify(titleFix)},natural,original,final,cls:String(b.className)};
      })()`);
      if (sizing.final.outside.length) throw new Error('Port/text outside block ' + id + ': ' + JSON.stringify(sizing.final.outside));
      if (sizing.final.clipped.length) throw new Error('Clipped text in ' + id + ': ' + JSON.stringify(sizing.final.clipped));
      if (sizing.final.overlaps.length) throw new Error('Overlapping labels/ports in ' + id + ': ' + JSON.stringify(sizing.final.overlaps));

      const contentWidth = sizing.width - 2;
      const targetScale = contentWidth === 300 ? 523 / 300 : (contentWidth > 250 ? 523 / contentWidth : DEFAULT_SCALE);
      const viewportHeight = Math.ceil((targetScale * sizing.height) / 0.68);
      await page.call('Emulation.setDeviceMetricsOverride', { width: PAGE_WIDTH, height: viewportHeight, deviceScaleFactor: 1, mobile: false });
      await sleep(80);
      await page.ev(`document.fonts.ready.then(() => { FBD.fitStudioBlock(); return 'ok'; })`);
      await sleep(160);

      const geom = await page.ev(`(() => {
        const b=document.querySelector('.studio-mode .fbd-block');
        const r=b.getBoundingClientRect();
        const ports=[...b.querySelectorAll('.fbd-port')].map(p=>({id:p.dataset.port,dir:p.dataset.dir,type:p.dataset.type}));
        const labels=[...b.querySelectorAll('.plabel')].map(p=>p.textContent);
        const types=[...b.querySelectorAll('.ptype')].map(p=>p.textContent);
        const cardLines=[...b.querySelectorAll('.fbd-card span')].map(p=>p.textContent);
        return {transform:b.style.transform, x:r.x,y:r.y,width:r.width,height:r.height,
          title:(b.querySelector('.nm')||{}).textContent||'', ports,labels,types,cardLines,
          cls:String(b.className),name:(b.querySelector('.nm')||{}).textContent||'',
          summary:b.querySelector('.fbd-card')?[...b.querySelectorAll('.fbd-card span')].map(e=>e.textContent):[]};
      })()`);
      const scaleMatch = String(geom.transform).match(/scale\(([^)]+)\)/);
      if (!scaleMatch) throw new Error('No fitted scale for ' + id + ': ' + geom.transform);
      const actualScale = Number(scaleMatch[1]);
      if (geom.cls.includes('selected') || geom.cls.includes('needs-name') || geom.cls.includes('fbd-chip')) throw new Error('Unexpected editing/warning classes on ' + id + ': ' + geom.cls);
      const wantedInputs = (block.inputs || []).map((port) => ({ id: port.id, dir: 'in', type: port.type || 'any' }));
      const wantedOutputs = (block.outputs || []).map((port) => ({ id: port.id, dir: 'out', type: port.type || 'any' }));
      const wantedPorts = [...wantedInputs, ...wantedOutputs];
      if (JSON.stringify(geom.ports) !== JSON.stringify(wantedPorts)) {
        throw new Error('Rendered ports do not match live passport ' + id + ': ' + JSON.stringify(geom.ports));
      }
      const wantedLabels = [...(block.inputs || []), ...(block.outputs || [])].map((port) => String(port.label || port.id));
      // FBD shows the short human label "int" for passport type "integer"
      // (fbd-panels.js portRow), while data-type stays "integer". Validate the
      // visible labels the same way the renderer writes them.
      const wantedTypes = [...(block.inputs || []), ...(block.outputs || [])].map((port) => {
        const type = String(port.type || 'any');
        return type === 'integer' ? 'int' : type;
      });
      if (JSON.stringify(geom.labels) !== JSON.stringify(wantedLabels)) throw new Error('Rendered port names do not match live passport ' + id);
      if (JSON.stringify(geom.types) !== JSON.stringify(wantedTypes)) throw new Error('Rendered port types do not match live passport ' + id);
      if (geom.name !== block.name) throw new Error('Rendered block name does not match live passport ' + id + ': ' + geom.name);
      const frameHeight = Math.ceil(geom.height) + CANON_GUTTER;
      const clip = { x: Math.round(PAGE_WIDTH / 2 - CANVAS_WIDTH / 2), y: Math.round(viewportHeight / 2 - frameHeight / 2), width: CANVAS_WIDTH, height: frameHeight, scale: 1 };
      if (clip.x < 0 || clip.y < 0 || clip.x + clip.width > PAGE_WIDTH || clip.y + clip.height > viewportHeight) {
        throw new Error('Portrait clip falls outside the studio viewport for ' + id + ': ' + JSON.stringify({ viewportHeight, frameHeight, clip }));
      }
      const raw = await page.call('Page.captureScreenshot', { format: 'png', fromSurface: true, clip });
      if (!raw.result?.data) throw new Error('No screenshot data for ' + id + ': ' + JSON.stringify(raw.error || raw.result || {}).slice(0, 300));

      // The old canon is 560px of live studio on the left and 40px of the neutral
      // #f3f6fb page background on the right. Compose that in Chromium, no Pillow.
      await comp.call('Emulation.setDeviceMetricsOverride', { width: OUT_WIDTH, height: frameHeight, deviceScaleFactor: 1, mobile: false });
      const html = '<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:' + FRAME_BG + '}img{display:block;width:' + CANVAS_WIDTH + 'px;height:' + frameHeight + 'px}</style><img src="data:image/png;base64,' + raw.result.data + '">';
      await comp.ev(`document.open(); document.write(${JSON.stringify(html)}); document.close(); 'ok'`);
      const decoded = await comp.ev(`(async () => { const i=document.querySelector('img'); await i.decode(); return [i.naturalWidth,i.naturalHeight]; })()`);
      if (decoded[0] !== CANVAS_WIDTH || decoded[1] !== frameHeight) throw new Error('Unexpected raw portrait size for ' + id + ': ' + decoded);
      await sleep(50);
      const shot = await comp.call('Page.captureScreenshot', { format: 'png', fromSurface: true });
      if (!shot.result?.data) throw new Error('No composed PNG for ' + id);
      const png = Buffer.from(shot.result.data, 'base64');
      if (png.readUInt32BE(0) !== 0x89504e47 || png.readUInt32BE(16) !== OUT_WIDTH || png.readUInt32BE(20) !== frameHeight) {
        throw new Error('Bad composed PNG header for ' + id);
      }

      const existing = mapped.get(id);
      const slug = existing?.image ? existing.image.split('/')[0] : groupByTitle.get(block.group)?.slug || knownSlugByGroup.get(block.group);
      const relative = existing?.image || slug + '/' + id + '.png';
      rendered.push({ id, relative, png, width: OUT_WIDTH, height: frameHeight, scale: actualScale, sizing, geom, titleFix });
    }

    // Only now, after every card has passed layout checks and produced PNG bytes,
    // touch the canonical asset directory. No old PNG is in `rendered`.
    for (const item of rendered) {
      const target = join(WIDGETS, item.relative);
      mkdirSync(dirname(target), { recursive: true });
      writeFileSync(target, item.png);
    }

    // Registry: preserve every existing live entry verbatim, remove the ui.note
    // orphan from the mapping (its old file remains on disk), append new entries.
    for (const group of gallery.groups) group.items = (group.items || []).filter((item) => liveById.has(item.id));
    gallery.groups = gallery.groups.filter((group) => group.items.length > 0);
    const groupNow = new Map(gallery.groups.map((group) => [group.title, group]));
    for (const item of rendered) {
      if (mapped.has(item.id)) continue;
      const block = liveById.get(item.id);
      const slug = knownSlugByGroup.get(block.group);
      let group = groupNow.get(block.group);
      if (!group) {
        group = { title: block.group, desc: '', slug, items: [] };
        gallery.groups.push(group);
        groupNow.set(block.group, group);
      }
      group.items.push(itemFor(block, slug));
    }
    gallery.generated = new Date().toISOString();
    writeFileSync(GALLERY, JSON.stringify(gallery, null, 2) + '\n', 'utf8');

    for (const item of rendered) {
      console.log(`rendered ${item.id} -> ${item.width}x${item.height}, ${item.png.length} bytes, sha256=${sha256(item.png)}, scale=${item.scale}, titleFix=${item.titleFix}, autoWidth=${Boolean(item.sizing.natural)}`);
    }
    const total = galleryItems(gallery).length;
    console.log(`gallery.json: ${total} live ids, ${total === live.length ? 'complete' : 'MISMATCH'}; rendered in this run: ${rendered.length}.`);
    if (total !== live.length) process.exitCode = 1;
  } finally {
    page?.close();
    comp?.close();
    await closeEdge(edge, browser);
  }
}

main().catch((error) => {
  console.error('FBD portraits: ' + error.message);
  process.exitCode = 1;
});
