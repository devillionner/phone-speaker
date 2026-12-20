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
    background:rgba(20,20,20,.93);max-height:100vh;overflow:auto;box-sizing:border-box}
  #gear{position:fixed;right:max(12px,env(safe-area-inset-right));top:max(12px,env(safe-area-inset-top));z-index:3;
    display:none;background:rgba(60,60,60,.55);color:#fff;border:0;border-radius:50%;width:44px;height:44px;font-size:22px}
  body.on #gear{display:block}
  button.big{font-size:22px;padding:18px;border-radius:14px;border:0;background:#2e7d32;color:#fff;width:100%;margin-top:8px}
  h2{margin:8px 0 12px}
  label{display:block;margin:14px 0;font-size:16px}
  select,input[type=range]{width:100%;margin-top:6px;font-size:16px}
  .s{margin:14px 0;font-size:16px;color:#ccc}
  .h{color:#999;font-size:13px;line-height:1.4}
</style>
</head>
<body>
<canvas id="v"></canvas>
<button id="gear" aria-label="Налаштування">⚙</button>
<div id="start">
  <h2>📺 Екран і звук з ПК</h2>
  <label><input type="checkbox" id="showv" checked> Показувати картинку</label>
  <label>Екран <select id="scr"><option value="0">Екран 1</option></select></label>
  <label>Якість
    <select id="q">
      <option value="1280">Звичайна (720p)</option>
      <option value="1920">Висока (1080p)</option>
    </select>
  </label>
  <label>Затримка звуку: <b id="dv">150</b> мс
    <input type="range" id="d" min="0" max="800" step="10" value="150">
  </label>
  <label><input type="checkbox" id="allsnd" checked> Весь звук ноутбука → на айфон</label>
  <label><input type="checkbox" id="direct"> Прямий режим звуку</label>
  <button class="big" id="go">Почати</button>
  <div class="s" id="st"></div>
  <p class="h">Якщо вимкнути «Весь звук», на айфон іде тільки те, що в Мікшері гучності Windows направлено на «CABLE Input».<br>
  Якщо звук відстає від картинки — зменш затримку, якщо випереджає або заїкається — збільш.<br>
  Порада: «Поділитися» → «На початковий екран» — тоді відкриватиметься на весь екран без рядка Safari. Поверни телефон горизонтально.</p>
</div>
<audio id="out" playsinline></audio>
<script>
const RATE = 48000;
let ctx, master, dest, ws, vws, playHead = 0, started = false, lastMsg = 0, lastFrame = 0, frames = 0, wakeLock = null;
const $ = id => document.getElementById(id);
const d = $('d'), dv = $('dv'), st = $('st'), out = $('out'), direct = $('direct');
const scr = $('scr'), q = $('q'), showv = $('showv'), cv = $('v'), g = cv.getContext('2d');

d.value = localStorage.getItem('delay') || 150;
dv.textContent = d.value;
direct.checked = localStorage.getItem('direct') === '1';
showv.checked = localStorage.getItem('showv') !== '0';
q.value = localStorage.getItem('q') || '1280';

d.oninput = () => { dv.textContent = d.value; localStorage.setItem('delay', d.value); };
direct.onchange = () => { localStorage.setItem('direct', direct.checked ? '1' : '0'); route(); };
showv.onchange = () => { localStorage.setItem('showv', showv.checked ? '1' : '0'); if (started) startVideo(); };
q.onchange = () => { localStorage.setItem('q', q.value); if (started) startVideo(); };
scr.onchange = () => { localStorage.setItem('scr', scr.value); if (started) startVideo(); };
const allsnd = $('allsnd');
fetch('/api/state').then(r => r.json()).then(j => { allsnd.checked = j.allSound; }).catch(() => {});
allsnd.onchange = () => {
  fetch('/api/allsound?on=' + (allsnd.checked ? 1 : 0)).then(r => r.json())
    .then(j => { allsnd.checked = j.allSound; }).catch(() => {});
};
$('gear').onclick = () => document.body.classList.toggle('panel');
cv.onclick = () => document.body.classList.remove('panel');

fetch('/screens').then(r => r.json()).then(list => {
  if (!list.length) return;
  scr.innerHTML = '';
  list.forEach(s => {
    const o = document.createElement('option');
    o.value = s.index;
    o.textContent = 'Екран ' + (s.index + 1) + ' — ' + s.width + '×' + s.height + (s.primary ? ' (основний)' : '');
    scr.appendChild(o);
  });
  const saved = localStorage.getItem('scr');
  const def = list.find(s => !s.primary) || list[0];
  scr.value = (saved !== null && list.some(s => String(s.index) === saved)) ? saved : def.index;
}).catch(() => {});

function route() {
  if (!master) return;
  master.disconnect();
  if (direct.checked) { master.connect(ctx.destination); out.pause(); }
  else { master.connect(dest); out.play().catch(() => {}); }
}

async function keepAwake() {
  try {
    if ('wakeLock' in navigator && document.visibilityState === 'visible') wakeLock = await navigator.wakeLock.request('screen');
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
  dest = ctx.createMediaStreamDestination();
  out.srcObject = dest.stream;
  route();
  await ctx.resume();
  if ('mediaSession' in navigator) {
    try { navigator.mediaSession.metadata = new MediaMetadata({ title: 'Екран з ПК', artist: 'PhoneSpeaker' }); } catch (e) {}
  }
  keepAwake();
  connectAudio();
  startVideo();
  setInterval(tick, 500);
};

function connectAudio() {
  ws = new WebSocket('ws://' + location.host + '/ws');
  ws.binaryType = 'arraybuffer';
  ws.onmessage = e => play(e.data);
  ws.onclose = () => setTimeout(connectAudio, 1000);
  ws.onerror = () => { try { ws.close(); } catch (e) {} };
}

function play(ab) {
  lastMsg = Date.now();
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
  if (!showv.checked) { document.body.classList.remove('on', 'panel'); return; }
  document.body.classList.add('on');
  document.body.classList.remove('panel');
  const sock = new WebSocket('ws://' + location.host + '/video?screen=' + scr.value + '&w=' + q.value);
  sock.binaryType = 'arraybuffer';
  sock.onmessage = e => frame(e.data);
  sock.onclose = () => setTimeout(() => { if (vws === sock && showv.checked) startVideo(); }, 1000);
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
  const buf = Math.max(0, (playHead - ctx.currentTime) * 1000) | 0;
  const audio = ws && ws.readyState === 1 && Date.now() - lastMsg < 1000;
  const fps = frames * 2; frames = 0;
  st.textContent = 'Звук: ' + (audio ? '✅' : '…') + '  ·  Картинка: ' +
    (showv.checked ? (Date.now() - lastFrame < 1500 ? fps + ' к/с' : '…') : 'вимк.') + '  ·  буфер ' + buf + ' мс';
}
</script>
</body>
</html>
""";
}
