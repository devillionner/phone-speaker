namespace PhoneSpeaker;

internal static class PlayerPage
{
    public const string Html = """
<!doctype html>
<html lang="uk">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Звук з ПК</title>
<style>
  body{font-family:-apple-system,system-ui,sans-serif;background:#111;color:#eee;margin:0;padding:24px;text-align:center}
  h2{margin-top:8px}
  button{font-size:22px;padding:18px 28px;border-radius:14px;border:0;background:#2e7d32;color:#fff;width:100%}
  .s{margin:20px 0;font-size:18px}
  .h{color:#999;font-size:14px;line-height:1.4}
  label{display:block;margin:16px 0;text-align:left;font-size:16px}
  input[type=range]{width:100%;margin-top:8px}
</style>
</head>
<body>
<h2>🔊 Звук з ПК</h2>
<button id="go">Увімкнути звук</button>
<div class="s" id="st">Натисни кнопку вище</div>
<label>Затримка звуку: <b id="dv">150</b> мс
  <input type="range" id="d" min="30" max="800" step="10" value="150">
</label>
<label><input type="checkbox" id="direct"> Прямий режим (спробуй, якщо у фоні звук пропадає)</label>
<p class="h">Після запуску можна перейти в spacedesk — не закривай цю вкладку.<br>
Якщо звук відстає від картинки — зменш затримку, якщо заїкається — збільш.</p>
<audio id="out" playsinline></audio>
<script>
const RATE = 48000;
let ctx, master, dest, ws, playHead = 0, started = false, lastMsg = 0;
const $ = id => document.getElementById(id);
const d = $('d'), dv = $('dv'), st = $('st'), out = $('out'), direct = $('direct');

d.value = localStorage.getItem('delay') || 150;
dv.textContent = d.value;
direct.checked = localStorage.getItem('direct') === '1';
d.oninput = () => { dv.textContent = d.value; localStorage.setItem('delay', d.value); };
direct.onchange = () => { localStorage.setItem('direct', direct.checked ? '1' : '0'); route(); };

function route() {
  if (!master) return;
  master.disconnect();
  if (direct.checked) { master.connect(ctx.destination); out.pause(); }
  else { master.connect(dest); out.play().catch(() => {}); }
}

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
    try { navigator.mediaSession.metadata = new MediaMetadata({ title: 'Звук з ПК', artist: 'PhoneSpeaker' }); } catch (e) {}
  }
  connect();
  setInterval(tick, 500);
};

function connect() {
  st.textContent = 'Підключаюсь…';
  ws = new WebSocket('ws://' + location.host + '/ws');
  ws.binaryType = 'arraybuffer';
  ws.onopen = () => { st.textContent = 'Підключено ✅'; };
  ws.onmessage = e => play(e.data);
  ws.onclose = () => { st.textContent = 'Зв’язок втрачено, перепідключаюсь…'; setTimeout(connect, 1000); };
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

function tick() {
  if (!ctx || !ws || ws.readyState !== 1) return;
  const buf = Math.max(0, (playHead - ctx.currentTime) * 1000) | 0;
  st.textContent = (Date.now() - lastMsg < 1000 ? 'Звук іде ✅' : 'Підключено, чекаю звук…') + '  (буфер ' + buf + ' мс)';
}
</script>
</body>
</html>
""";
}
