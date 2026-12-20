namespace PhoneSpeaker;

internal static class PlayerPage
{
    public const string Html = """
<!doctype html>
<html lang="uk">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent">
<meta name="apple-mobile-web-app-title" content="Екран з ПК">
<title>Екран з ПК</title>
<style>
  html,body{margin:0;height:100%;background:#000;color:#eee;font-family:-apple-system,system-ui,sans-serif}
  #start{padding:24px;max-width:520px;margin:0 auto}
  #v{position:fixed;inset:0;width:100vw;height:100vh;object-fit:contain;background:#000;display:none}
  body.on #v{display:block}
  body.on #start{display:none}
  body.on.panel #start{display:block;position:fixed;left:0;right:0;top:0;z-index:2;max-width:none;
    background:rgba(20,20,20,.94);max-height:100vh;overflow:auto;box-sizing:border-box}
  #gear{position:fixed;right:max(12px,env(safe-area-inset-right));top:max(12px,env(safe-area-inset-top));z-index:3;
    display:none;background:rgba(60,60,60,.55);color:#fff;border:0;border-radius:50%;width:44px;height:44px;font-size:22px}
  body.on #gear{display:block}
  #appsnd{position:fixed;right:max(12px,env(safe-area-inset-right));top:calc(max(12px,env(safe-area-inset-top)) + 54px);z-index:3;
    display:none;background:rgba(60,60,60,.55);color:#fff;border:0;border-radius:22px;height:44px;min-width:44px;
    padding:0 10px;font-size:18px;white-space:nowrap}
  body.on.hasapp #appsnd{display:block}
  #appname{position:fixed;right:calc(max(12px,env(safe-area-inset-right)) + 0px);top:calc(max(12px,env(safe-area-inset-top)) + 104px);
    z-index:3;display:none;background:rgba(0,0,0,.6);color:#ddd;font-size:13px;padding:4px 8px;border-radius:8px;max-width:60vw;
    overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
  body.on.hasapp.showname #appname{display:block}
  h2{margin:8px 0 18px}
  .row{margin:18px 0}
  .lbl{font-size:15px;color:#aaa;margin-bottom:6px}
  select,input[type=range]{width:100%;font-size:17px}
  .seg{display:flex;gap:8px}
  .seg button{flex:1;font-size:17px;padding:13px;border-radius:12px;border:1px solid #444;background:#222;color:#ddd}
  .seg button.sel{background:#2e7d32;border-color:#2e7d32;color:#fff}
  button.big{font-size:22px;padding:18px;border-radius:14px;border:0;background:#2e7d32;color:#fff;width:100%;margin-top:10px}
  #done{display:none;background:#333}
  body.on #done{display:block}
  .s{margin:14px 0;font-size:15px;color:#ccc}
  .h{color:#888;font-size:13px;line-height:1.45}
  #paused{position:fixed;inset:0;z-index:1;display:none;align-items:center;justify-content:center;flex-direction:column;
    background:rgba(0,0,0,.62);text-align:center;padding:24px;box-sizing:border-box}
  body.on.stopped #paused{display:flex}
  #paused .t{font-size:26px;font-weight:600}
  #paused .sub{margin-top:10px;font-size:15px;color:#bbb}
  #shint{margin-top:8px;font-size:13px;color:#888}
</style>
</head>
<body>
<canvas id="v"></canvas>
<div id="paused"><div class="t">⏸ Трансляцію зупинено</div><div class="sub">Чекаю, поки PhoneSpeaker на ноутбуці знову запуститься…</div></div>
<button id="gear" aria-label="Налаштування">⚙</button>
<button id="appsnd" aria-label="Звук цього вікна">🔊📱</button>
<div id="appname"></div>
<div id="start">
  <h2>📺 Екран і звук з ПК</h2>

  <div class="row">
    <div class="lbl">Що показувати на айфоні</div>
    <select id="show">
      <option value="0">Екран ноутбука</option>
      <option value="none">Нічого — тільки звук</option>
    </select>
  </div>

  <div class="row">
    <div class="lbl">Звук</div>
    <div class="seg">
      <button type="button" id="sp" class="sel">📱 На айфоні</button>
      <button type="button" id="sl">💻 На ноутбуці</button>
    </div>
    <div id="shint"></div>
  </div>

  <div class="row" id="sync">
    <div class="lbl">Синхронізація звуку з картинкою: <b id="dv">150</b> мс</div>
    <input type="range" id="d" min="0" max="800" step="10" value="150">
  </div>

  <div class="row">
    <div class="lbl">Якість картинки</div>
    <select id="q">
      <option value="1280">Звичайна (плавніше)</option>
      <option value="1920">Висока (чіткіше)</option>
    </select>
  </div>

  <button class="big" id="go">Почати</button>
  <button class="big" id="done">Готово</button>
  <div class="s" id="st"></div>
  <p class="h">Щоб вікно з'явилося на айфоні — перетягни його мишкою за правий край екрана ноутбука.<br>
  Якщо звук відстає від картинки — зменш синхронізацію, якщо випереджає або заїкається — збільш.<br>
  Порада: «Поділитися» → «На початковий екран» — тоді відкриватиметься на весь екран. Поверни телефон горизонтально.</p>
</div>
<audio id="out" playsinline></audio>
<video id="nosleep" playsinline muted loop
  style="position:fixed;left:0;top:0;width:2px;height:2px;opacity:0.01;pointer-events:none"></video>
<script>
const KEY = new URLSearchParams(location.search).get('k') || '';
try { if (KEY) localStorage.setItem('k', KEY); } catch (e) {}
const withKey = u => u + (u.includes('?') ? '&' : '?') + 'k=' + encodeURIComponent(KEY);
const RATE = 48000;
let ctx, master, dest, ws, vws, playHead = 0, started = false, lastMsg = 0, lastFrame = 0, frames = 0, sound = 'phone';
const $ = id => document.getElementById(id);
const d = $('d'), dv = $('dv'), st = $('st'), out = $('out'), show = $('show'), q = $('q');
const sp = $('sp'), sl = $('sl'), cv = $('v'), g = cv.getContext('2d');

d.value = localStorage.getItem('delay') || 150;
dv.textContent = d.value;
q.value = localStorage.getItem('q') || '1280';
d.oninput = () => { dv.textContent = d.value; localStorage.setItem('delay', d.value); };
q.onchange = () => { localStorage.setItem('q', q.value); if (started) startVideo(); };
show.onchange = () => { localStorage.setItem('show', show.value); sendMode(); if (started) startVideo(); };
$('gear').onclick = () => document.body.classList.toggle('panel');
$('done').onclick = () => document.body.classList.remove('panel');
cv.onclick = () => document.body.classList.remove('panel');

function showVideo() { return show.value !== 'none'; }

// Sound button for the app on top of the iPhone screen: 🔊📱 = its sound on the iPhone, 🔊💻 = on the laptop.
let nameTimer = null;
function showApp(j, announce) {
  const has = !!(j && j.app);
  document.body.classList.toggle('hasapp', has);
  if (!has) return;
  $('appsnd').textContent = j.onPhone ? '🔊📱' : '🔊💻';
  $('appname').textContent = j.app + (j.onPhone ? ' — звук на айфоні' : ' — звук на ноутбуці');
  if (announce) {
    document.body.classList.add('showname');
    clearTimeout(nameTimer);
    nameTimer = setTimeout(() => document.body.classList.remove('showname'), 2500);
  }
}
function pollApp() {
  if (!started || !showVideo() || sound !== 'phone') { document.body.classList.remove('hasapp'); return; }
  fetch(withKey('/api/app')).then(r => r.json()).then(j => showApp(j, false)).catch(() => {});
}
$('appsnd').onclick = () => {
  fetch(withKey('/api/app/toggle')).then(r => r.json()).then(j => showApp(j, true)).catch(() => {});
};

function updateHint() {
  const h = $('shint');
  if (sound !== 'phone') h.textContent = 'Весь звук грає на ноутбуці.';
  else if (show.value === 'none' || show.value === '0')
    h.textContent = 'На айфон іде весь звук ноутбука.';
  else h.textContent = 'На айфоні звучать програми, чиї вікна ти переніс на другий екран. Решта — на ноутбуці.';
}
function sendMode() {
  updateHint();
  fetch(withKey('/api/mode?sound=' + sound + '&show=' + encodeURIComponent(show.value))).catch(() => {});
}
function setSound(s, push) {
  sound = s;
  sp.classList.toggle('sel', s === 'phone');
  sl.classList.toggle('sel', s === 'laptop');
  $('sync').style.display = s === 'phone' ? '' : 'none';
  if (master) master.gain.value = s === 'phone' ? 1 : 0;
  if (push) sendMode(); else updateHint();
}
sp.onclick = () => setSound('phone', true);
sl.onclick = () => setSound('laptop', true);
fetch(withKey('/api/state')).then(r => r.json()).then(j => setSound(j.sound === 'laptop' ? 'laptop' : 'phone', false)).catch(() => {});

fetch(withKey('/screens')).then(r => r.json()).then(list => {
  if (!list.length) return;
  show.innerHTML = '';
  const add = (v, t) => { const o = document.createElement('option'); o.value = v; o.textContent = t; show.appendChild(o); };
  const others = list.filter(s => !s.primary), prim = list.find(s => s.primary);
  others.forEach((s, i) => add(s.index, (others.length > 1 ? 'Другий екран ' + (i + 1) : 'Другий екран') + ' (' + s.width + '×' + s.height + ')'));
  if (prim) add(prim.index, 'Екран ноутбука (копія)');
  add('none', 'Нічого — тільки звук');
  const saved = localStorage.getItem('show');
  show.value = [...show.options].some(o => o.value === saved) ? saved : show.options[0].value;
  updateHint();
}).catch(() => {});

function route() {
  if (!master) return;
  master.disconnect();
  if (showVideo()) { master.connect(ctx.destination); out.pause(); }   // page is on screen: lowest delay
  else { master.connect(dest); out.play().catch(() => {}); }           // sound only: keeps playing in background
}

// iPhone dims and locks the screen unless something is "playing". Wake Lock works only on https pages,
// so we also loop a tiny silent black video (the same trick NoSleep.js uses).
const nosleep = $('nosleep');
nosleep.muted = true;
nosleep.src = 'data:video/mp4;base64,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';
async function keepAwake() {
  try { nosleep.muted = true; await nosleep.play(); } catch (e) {}
  try {
    if ('wakeLock' in navigator && document.visibilityState === 'visible') await navigator.wakeLock.request('screen');
  } catch (e) {}
}
document.addEventListener('visibilitychange', () => { if (started && document.visibilityState === 'visible') keepAwake(); });

$('go').onclick = async () => {
  if (started) return;
  started = true;
  $('go').style.display = 'none';
  try { if (navigator.audioSession) navigator.audioSession.type = 'playback'; } catch (e) {}
  const AC = window.AudioContext || window.webkitAudioContext;
  try { ctx = new AC({ sampleRate: RATE, latencyHint: 'interactive' }); } catch (e) { ctx = new AC(); }
  master = ctx.createGain();
  master.gain.value = sound === 'phone' ? 1 : 0;
  dest = ctx.createMediaStreamDestination();
  out.srcObject = dest.stream;
  await ctx.resume();
  if ('mediaSession' in navigator) {
    try { navigator.mediaSession.metadata = new MediaMetadata({ title: 'Екран з ПК', artist: 'PhoneSpeaker' }); } catch (e) {}
  }
  keepAwake();
  sendMode();
  connectAudio();
  startVideo();
  setInterval(tick, 500);
  setInterval(pollApp, 1000);
};

function connectAudio() {
  ws = new WebSocket(withKey('ws://' + location.host + '/ws'));
  ws.binaryType = 'arraybuffer';
  ws.onopen = () => sendMode();
  ws.onmessage = e => play(e.data);
  ws.onclose = () => setTimeout(connectAudio, 1000);
  ws.onerror = () => { try { ws.close(); } catch (e) {} };
}

function play(ab) {
  lastMsg = Date.now();
  if (sound !== 'phone') return;
  if (ctx.state !== 'running') ctx.resume();
  const s = new Int16Array(ab), n = s.length >> 1;
  if (!n) return;
  const now = ctx.currentTime, target = d.value / 1000;
  if (playHead < now + 0.005) playHead = now + target;      // start or underrun
  else if (playHead - now > target + 0.15) return;          // too far behind: drop
  const b = ctx.createBuffer(2, n, RATE), L = b.getChannelData(0), R = b.getChannelData(1);
  for (let i = 0; i < n; i++) { L[i] = s[2 * i] / 32768; R[i] = s[2 * i + 1] / 32768; }
  const src = ctx.createBufferSource();
  src.buffer = b;
  src.connect(master);
  src.start(playHead);
  playHead += n / RATE;
}

function startVideo() {
  if (vws) { vws.onclose = null; try { vws.close(); } catch (e) {} vws = null; }
  route();
  if (!showVideo()) { document.body.classList.remove('on', 'panel'); return; }
  document.body.classList.add('on');
  document.body.classList.remove('panel');
  const sock = new WebSocket(withKey('ws://' + location.host + '/video?screen=' + show.value + '&w=' + q.value));
  sock.binaryType = 'arraybuffer';
  sock.onmessage = e => frame(e.data);
  sock.onclose = () => setTimeout(() => { if (vws === sock && showVideo()) startVideo(); }, 1000);
  vws = sock;
}

let decoding = false, pendingFrame = null;
function frame(ab) {
  lastFrame = Date.now();
  if (decoding) { pendingFrame = ab; return; }
  decoding = true;
  draw(ab);
}
async function draw(ab) {
  try {
    const bmp = await createImageBitmap(new Blob([ab], { type: 'image/jpeg' }));
    if (cv.width !== bmp.width || cv.height !== bmp.height) { cv.width = bmp.width; cv.height = bmp.height; }
    g.drawImage(bmp, 0, 0);
    if (bmp.close) bmp.close();
    frames++;
  } catch (e) {}
  if (pendingFrame) { const p = pendingFrame; pendingFrame = null; draw(p); }
  else decoding = false;
}

function tick() {
  if (!ctx) return;
  const connected = ws && ws.readyState === 1 && Date.now() - lastMsg < 1500;
  const fps = frames * 2; frames = 0;
  const snd = !connected ? 'Звук: підключаюсь…' : (sound === 'phone' ? 'Звук: на айфоні ✅' : 'Звук: на ноутбуці');
  const pic = showVideo() ? (Date.now() - lastFrame < 1500 ? 'Картинка: ' + fps + ' к/с' : 'Картинка: підключаюсь…') : 'Картинка: вимк.';
  st.textContent = snd + '  ·  ' + pic;
  const live = Date.now() - lastFrame < 2000 && vws && vws.readyState === 1;
  document.body.classList.toggle('stopped', showVideo() && !live && lastFrame > 0);
}
</script>
</body>
</html>
""";
}
