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
<script>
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

function updateHint() {
  const h = $('shint');
  if (sound !== 'phone') h.textContent = 'Весь звук грає на ноутбуці.';
  else if (show.value === 'none' || show.value === '0')
    h.textContent = 'На айфон іде весь звук ноутбука.';
  else h.textContent = 'На айфоні звучать програми, чиї вікна ти переніс на другий екран. Решта — на ноутбуці.';
}
function sendMode() {
  updateHint();
  fetch('/api/mode?sound=' + sound + '&show=' + encodeURIComponent(show.value)).catch(() => {});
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
fetch('/api/state').then(r => r.json()).then(j => setSound(j.sound === 'laptop' ? 'laptop' : 'phone', false)).catch(() => {});

fetch('/screens').then(r => r.json()).then(list => {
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

async function keepAwake() {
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
};

function connectAudio() {
  ws = new WebSocket('ws://' + location.host + '/ws');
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
  const sock = new WebSocket('ws://' + location.host + '/video?screen=' + show.value + '&w=' + q.value);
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
