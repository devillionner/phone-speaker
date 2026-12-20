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
<link rel="apple-touch-icon" href="/apple-touch-icon.png">
<link rel="manifest" href="/manifest.webmanifest">
<style>
  html,body{margin:0;height:100%;background:#000;color:#eee;font-family:-apple-system,system-ui,sans-serif;
    overscroll-behavior:none;-webkit-text-size-adjust:100%}
  body.on{overflow:hidden;position:fixed;inset:0}
  #start{padding:24px;max-width:520px;margin:0 auto}
  #v{position:fixed;left:0;top:0;width:100vw;height:100vh;height:100dvh;object-fit:contain;background:#000;display:none;touch-action:none}
  body.on #v{display:block}
  body.on #start{display:none}
  body.on.panel #start{display:block;position:fixed;inset:0;z-index:2;max-width:none;
    background:rgba(20,20,20,.95);overflow:auto;-webkit-overflow-scrolling:touch;box-sizing:border-box;
    padding-left:max(24px,env(safe-area-inset-left));padding-right:max(24px,env(safe-area-inset-right))}
  #handle{position:fixed;left:max(2px,calc(env(safe-area-inset-left) + 2px));top:50%;transform:translateY(-50%);
    width:30px;height:110px;z-index:3;display:none;touch-action:none;-webkit-tap-highlight-color:transparent}
  #handle::after{content:'';position:absolute;left:11px;top:0;bottom:0;width:5px;border-radius:3px;background:rgba(255,255,255,.14)}
  body.on #handle{display:block}
  body.menu #handle::after{background:rgba(255,255,255,.55)}
  #menu{position:fixed;left:calc(max(2px,env(safe-area-inset-left) + 2px) + 34px);top:50%;transform:translateY(-50%);z-index:3;
    display:none;flex-direction:column;gap:4px;background:rgba(28,28,28,.94);border:1px solid #3a3a3a;border-radius:16px;padding:6px;max-width:70vw}
  body.on.menu #menu{display:flex}
  #menu button{display:none;align-items:center;gap:10px;background:transparent;color:#fff;border:0;font-size:16px;
    padding:11px 14px;border-radius:11px;text-align:left;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
  #menu button:active{background:rgba(255,255,255,.12)}
  #menu #mGear{display:flex}
  body.hasapp #menu #mApp{display:flex}
  body.canfs #menu #mFs{display:flex}
  #appname{position:fixed;left:50%;transform:translateX(-50%);top:max(10px,env(safe-area-inset-top));z-index:3;display:none;
    background:rgba(0,0,0,.75);color:#eee;font-size:14px;padding:6px 12px;border-radius:10px;max-width:80vw;
    text-align:center;line-height:1.35}
  body.on.showname #appname{display:block}
  body.panel #handle, body.panel #menu, body.panel #appname{display:none !important}
  #gest{position:fixed;inset:0;z-index:4;display:none;align-items:center;justify-content:center;background:rgba(0,0,0,.72);
    padding:max(16px,env(safe-area-inset-top)) max(16px,env(safe-area-inset-right)) 16px max(16px,env(safe-area-inset-left))}
  body.gest #gest{display:flex}
  #gest .card{background:#1c1c1c;border:1px solid #3a3a3a;border-radius:18px;padding:18px 20px;max-width:560px;width:100%;
    max-height:100%;overflow:auto;box-sizing:border-box}
  #gest h3{margin:0 0 12px;font-size:19px;font-weight:600}
  #gest .g{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:10px 18px}
  #gest .it{display:flex;align-items:center;gap:12px;font-size:15px;line-height:1.3}
  #gest .ic{flex:none;width:46px;height:46px;border-radius:12px;background:#2a2a2a;display:flex;align-items:center;justify-content:center;font-size:22px}
  #gest .it b{display:block;font-size:15px}
  #gest .it span{color:#aaa;font-size:13px}
  #gest button{margin-top:14px;width:100%;font-size:17px;padding:12px;border-radius:12px;border:0;background:#2e7d32;color:#fff}
  .inst{background:#1a1a1a;border:1px solid #333;border-radius:12px;padding:10px 14px;font-size:14px;line-height:1.5;color:#ccc}
  .inst b{color:#eee}
  h2{margin:8px 0 18px}
  .row{margin:18px 0}
  .lbl{font-size:15px;color:#aaa;margin-bottom:6px}
  .hint{font-size:12px;color:#777;margin:-2px 0 6px}
  select{width:100%;font-size:17px;padding:12px 40px 12px 14px;border-radius:12px;border:1px solid #444;background:#1e1e1e;color:#eee;
    -webkit-appearance:none;appearance:none;
    background-image:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='8'%3E%3Cpath d='M1 1l5 5 5-5' stroke='%23aaa' stroke-width='2' fill='none'/%3E%3C/svg%3E");
    background-repeat:no-repeat;background-position:right 14px center}
  input[type=range]{width:100%;accent-color:#2e7d32}
  input[type=checkbox]{accent-color:#2e7d32;width:20px;height:20px;flex:none}
  .chk{font-size:16px;display:flex;align-items:center;gap:8px}
  .seg{display:flex;gap:8px}
  .seg button{flex:1;font-size:17px;padding:13px;border-radius:12px;border:1px solid #444;background:#222;color:#ddd}
  .seg button.sel{background:#2e7d32;border-color:#2e7d32;color:#fff}
  button.big{font-size:22px;padding:18px;border-radius:14px;border:0;background:#2e7d32;color:#fff;width:100%;margin-top:10px}
  #done{display:none;background:#333}
  body.on #done{display:block}
  .s{margin:14px 0;font-size:15px;color:#ccc}
  .h{color:#888;font-size:13px;line-height:1.45}
  #shint{margin-top:8px;font-size:13px;color:#888}
  #paused{position:fixed;inset:0;z-index:1;display:none;align-items:center;justify-content:center;flex-direction:column;
    background:rgba(0,0,0,.62);text-align:center;padding:24px;box-sizing:border-box;pointer-events:none}
  body.on.stopped #paused{display:flex}
  #paused .t{font-size:26px;font-weight:600}
  #paused .sub{margin-top:10px;font-size:15px;color:#bbb}
  @media (orientation: landscape) and (max-height: 560px) {
    #start, body.on.panel #start{display:grid;grid-template-columns:1fr 1fr;column-gap:24px;align-content:start;max-width:none;
      padding:12px max(24px, env(safe-area-inset-right), calc((100vw - 800px) / 2)) 12px max(24px, env(safe-area-inset-left), calc((100vw - 800px) / 2))}
    body.on #start{display:none}
    #start .full{grid-column:1 / -1}
    h2{margin:2px 0 6px;font-size:22px}
    .row{margin:8px 0}
    .lbl{font-size:14px;margin-bottom:4px}
    select{padding:9px 36px 9px 12px;font-size:16px}
    .seg button{padding:9px;font-size:16px}
    button.big{padding:11px;font-size:19px;margin-top:6px}
    .s{margin:8px 0}
    .chk{font-size:15px}
    #shint{display:none}
    .row{margin:4px 0}
    .s{margin:4px 0}
  }
</style>
</head>
<body>
<canvas id="v"></canvas>
<div id="paused"><div class="t">⏸ Трансляцію зупинено</div><div class="sub">Чекаю, поки PhoneSpeaker на ноутбуці знову запуститься…</div></div>
<div id="handle" role="button" aria-label="Меню"></div>
<div id="menu">
  <button type="button" id="mGear">⚙&nbsp; Налаштування</button>
  <button type="button" id="mApp">🔊📱&nbsp; Звук вікна</button>
  <button type="button" id="mFs">⛶&nbsp; Повний екран</button>
  <button type="button" id="mGest" style="display:flex">✋&nbsp; Жести</button>
</div>
<div id="appname"></div>
<div id="gest">
  <div class="card">
    <h3>Як керувати ноутбуком з цього екрана</h3>
    <div class="g">
      <div class="it"><div class="ic">👆</div><div><b>Тап</b><span>клік лівою кнопкою</span></div></div>
      <div class="it"><div class="ic" style="font-size:15px;letter-spacing:-3px;white-space:nowrap">👆👆</div><div><b>Подвійний тап</b><span>подвійний клік (відкрити)</span></div></div>
      <div class="it"><div class="ic">✋</div><div><b>Утримання ~0,6 с</b><span>правий клік (меню)</span></div></div>
      <div class="it"><div class="ic">↕️</div><div><b>Свайп пальцем</b><span>прокрутка вгору-вниз і вбік</span></div></div>
      <div class="it"><div class="ic">✌️</div><div><b>Тап двома пальцями</b><span>меню PhoneSpeaker</span></div></div>
      <div class="it"><div class="ic">▕</div><div><b>Смужка зліва</b><span>теж відкриває меню</span></div></div>
    </div>
    <button type="button" id="gestOk">Зрозуміло</button>
  </div>
</div>
<div id="start">
  <h2 class="full">📺 Екран і звук з ПК</h2>

  <div class="row">
    <div class="lbl">Що показувати тут</div>
    <select id="show">
      <option value="0">Екран ноутбука</option>
      <option value="none">Нічого — тільки звук</option>
    </select>
  </div>

  <div class="row">
    <div class="lbl">Звук</div>
    <div class="seg">
      <button type="button" id="sp" class="sel">📱 Тут</button>
      <button type="button" id="sl">💻 На ноутбуці</button>
    </div>
    <div id="shint"></div>
  </div>

  <div class="row" id="sync">
    <div class="lbl">Синхронізація: авто (<span id="auto">—</span>), підправити: <b id="dv">0</b> мс</div>
    <div class="hint">Звук відстає — тягни вліво, звук поспішає — вправо.</div>
    <input type="range" id="d" min="-300" max="300" step="10" value="0">
  </div>

  <div class="row">
    <div class="lbl">Якість картинки</div>
    <select id="q">
      <option value="1280">Звичайна (плавніше)</option>
      <option value="1920">Висока (чіткіше)</option>
    </select>
  </div>

  <div class="row full">
    <label class="chk"><input type="checkbox" id="fill"> Заповнити весь екран телефону</label>
  </div>

  <div class="row full">
    <label class="chk"><input type="checkbox" id="touch" checked> Керування дотиком (тап — клік, утримання — правий клік, свайп — прокрутка)</label>
  </div>

  <div class="row full">
    <div class="lbl">Відкривати як застосунок, з іконки</div>
    <div class="inst" id="inst"></div>
  </div>

  <button class="big full" id="go">Почати</button>
  <button class="big full" id="done">Готово</button>
  <div class="s full" id="st"></div>
  <p class="h full">Щоб вікно з'явилося тут — перетягни його мишкою за правий край екрана ноутбука.<br>
  Меню — тонка смужка біля лівого краю (або тап двома пальцями).<br>
  Звук і картинка вирівнюються автоматично; повзунок — якщо хочеш підправити вручну.<br>
  <span id="tip"></span></p>
</div>
<audio id="out" playsinline></audio>
<video id="nosleep" playsinline muted loop
  style="position:fixed;left:0;top:0;width:2px;height:2px;opacity:0.01;pointer-events:none"></video>
<video id="nosleep2" playsinline muted
  style="position:fixed;left:2px;top:0;width:2px;height:2px;opacity:0.01;pointer-events:none"></video>
<script>
const KEY = new URLSearchParams(location.search).get('k') || '';
try { if (KEY) localStorage.setItem('k', KEY); } catch (e) {}
const withKey = u => u + (u.includes('?') ? '&' : '?') + 'k=' + encodeURIComponent(KEY);
const $ = id => document.getElementById(id);
const RATE = 48000;

let ctx, master, dest, ws, vws, started = false, sound = 'phone', codec = 'jpeg', h264Failed = false;
let playHead = 0, lastMsg = 0, lastFrame = 0, frames = 0;
let autoDelay = 150, videoDelay = 0, audioLag = null, videoLag = null;   // ms; lags include an unknown clock offset that cancels out

const d = $('d'), dv = $('dv'), st = $('st'), out = $('out'), show = $('show'), q = $('q'), touch = $('touch');
const sp = $('sp'), sl = $('sl'), cv = $('v'), g = cv.getContext('2d');

d.value = localStorage.getItem('adjust') || 0;
dv.textContent = d.value;
q.value = localStorage.getItem('q') || '1280';
touch.checked = localStorage.getItem('touch') !== '0';
const fill = $('fill');
fill.checked = localStorage.getItem('fill') !== '0';
function applyFill() { cv.style.objectFit = fill.checked ? 'cover' : 'contain'; }
applyFill();
fill.onchange = () => { localStorage.setItem('fill', fill.checked ? '1' : '0'); applyFill(); lastFitAspect = 0; fitScreen(); };
d.oninput = () => { dv.textContent = d.value; localStorage.setItem('adjust', d.value); };
q.onchange = () => { localStorage.setItem('q', q.value); if (started) startVideo(); };
touch.onchange = () => localStorage.setItem('touch', touch.checked ? '1' : '0');
show.onchange = () => { localStorage.setItem('show', show.value); sendMode(); if (started) { startVideo(); lastFitAspect = 0; setTimeout(fitScreen, 600); } };
$('done').onclick = () => document.body.classList.remove('panel');

// side handle → small menu (stays clear of the Dynamic Island / notch via the safe-area insets)
let menuTimer = null;
function openMenu() {
  document.body.classList.add('menu');
  clearTimeout(menuTimer);
  menuTimer = setTimeout(closeMenu, 5000);
}
function closeMenu() { document.body.classList.remove('menu'); clearTimeout(menuTimer); }
function menuOpen() { return document.body.classList.contains('menu'); }
$('handle').addEventListener('touchstart', e => { e.preventDefault(); menuOpen() ? closeMenu() : openMenu(); }, { passive: false });
$('handle').addEventListener('click', () => { if (!('ontouchstart' in window)) (menuOpen() ? closeMenu() : openMenu()); });
$('mGear').onclick = () => { closeMenu(); document.body.classList.add('panel'); };

function showVideo() { return show.value !== 'none'; }

const isIOS = /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
const canFs = !!(document.fullscreenEnabled || document.webkitFullscreenEnabled);
if (canFs && !/iPhone|iPod/.test(navigator.userAgent)) document.body.classList.add('canfs');
$('tip').textContent = isIOS
  ? 'Порада: «Поділитися» → «На початковий екран» — з іконки сторінка відкривається на весь екран, без панелей Safari. Поверни телефон горизонтально.'
  : 'Порада: смужка зліва відкриває меню, там є повний екран.';
const isAndroid = /Android/i.test(navigator.userAgent);
$('inst').innerHTML = isIOS
  ? '<b>iPhone / iPad:</b> «Поділитися» (квадрат зі стрілкою) → «На початковий екран» → увімкни «Відкрити як вебзастосунок» → «Додати». З іконки сторінка відкривається на весь екран, без панелей Safari.'
  : isAndroid
  ? '<b>Android (Chrome):</b> меню ⋮ → «Додати на головний екран» → «Додати». Іконка відкриває цю сторінку, а «Почати» вмикає повний екран без панелей браузера.'
  : '<b>iPhone / iPad:</b> «Поділитися» → «На початковий екран». <b>Android:</b> меню ⋮ → «Додати на головний екран». <b>Комп’ютер:</b> пункт ⛶ у меню — повний екран.';

function showGestures() { closeMenu(); document.body.classList.add('gest'); }
$('gestOk').onclick = () => { document.body.classList.remove('gest'); try { localStorage.setItem('gestSeen', '1'); } catch (e) {} };
$('mGest').onclick = showGestures;

$('mFs').onclick = () => {
  closeMenu();
  const el = document.documentElement;
  if (document.fullscreenElement || document.webkitFullscreenElement) {
    (document.exitFullscreen || document.webkitExitFullscreen).call(document);
  } else {
    const req = el.requestFullscreen || el.webkitRequestFullscreen;
    if (req) { const r = req.call(el); if (r && r.catch) r.catch(() => {}); }
  }
};

// ---------- sound mode ----------
function updateHint() {
  const h = $('shint');
  if (sound !== 'phone') h.textContent = 'Весь звук грає на ноутбуці.';
  else if (show.value === 'none' || show.value === '0') h.textContent = 'Сюди йде весь звук ноутбука.';
  else h.textContent = 'Тут звучать програми, чиї вікна ти переніс на другий екран. Решта — на ноутбуці.';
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

// ---------- per-window sound button ----------
let nameTimer = null;
function showApp(j, announce) {
  const has = !!(j && j.app);
  document.body.classList.toggle('hasapp', has);
  if (!has) return;
  $('mApp').textContent = (j.onPhone ? '🔊📱  ' : '🔊💻  ') + j.app + (j.onPhone ? ' — тут' : ' — на ноутбуці');
  $('appname').textContent = j.app + (j.onPhone ? ' — звук тут' : ' — звук на ноутбуці');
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
$('mApp').onclick = () => {
  openMenu();
  fetch(withKey('/api/app/toggle')).then(r => r.json()).then(j => showApp(j, true)).catch(() => {});
};

// ---------- keep the iPhone awake (Wake Lock needs https, so also loop a tiny silent video) ----------
const nosleep = $('nosleep');
nosleep.muted = true;
nosleep.src = 'data:video/mp4;base64,AAAAIGZ0eXBpc29tAAACAGlzb21pc28yYXZjMW1wNDEAAANybW9vdgAAAGxtdmhkAAAAAAAAAAAAAAAAAAAD6AAAB9AAAQAAAQAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAApx0cmFrAAAAXHRraGQAAAADAAAAAAAAAAAAAAABAAAAAAAAB9AAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAABAAAAAAEAAAABAAAAAAAAkZWR0cwAAABxlbHN0AAAAAAAAAAEAAAfQAAAAAAABAAAAAAIUbWRpYQAAACBtZGhkAAAAAAAAAAAAAAAAAAAoAAAAUABVxAAAAAAALWhkbHIAAAAAAAAAAHZpZGUAAAAAAAAAAAAAAABWaWRlb0hhbmRsZXIAAAABv21pbmYAAAAUdm1oZAAAAAEAAAAAAAAAAAAAACRkaW5mAAAAHGRyZWYAAAAAAAAAAQAAAAx1cmwgAAAAAQAAAX9zdGJsAAAAt3N0c2QAAAAAAAAAAQAAAKdhdmMxAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAEAAQABIAAAASAAAAAAAAAABFUxhdmM2MC4zMS4xMDIgbGlieDI2NAAAAAAAAAAAAAAAGP//AAAALWF2Y0MBQsAe/+EAFmdCwB7aEJsBEAAAAwAQAAADAUDxYuoBAARozjyAAAAAEHBhc3AAAAABAAAAAQAAABRidHJ0AAAAAAAADcQAAA3EAAAAGHN0dHMAAAAAAAAAAQAAABQAAAQAAAAAFHN0c3MAAAAAAAAAAQAAAAEAAAAcc3RzYwAAAAAAAAABAAAAAQAAABQAAAABAAAAZHN0c3oAAAAAAAAAAAAAABQAAAKgAAAACwAAAAsAAAALAAAACwAAAAsAAAALAAAACwAAAAsAAAALAAAACwAAAAsAAAALAAAACwAAAAsAAAALAAAACwAAAAsAAAALAAAACwAAABRzdGNvAAAAAAAAAAEAAAOiAAAAYnVkdGEAAABabWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAbWRpcmFwcGwAAAAAAAAAAAAAAAAtaWxzdAAAACWpdG9vAAAAHWRhdGEAAAABAAAAAExhdmY2MC4xNi4xMDAAAAAIZnJlZQAAA3ltZGF0AAACfQYF//953EXpvebZSLeWLNgg2SPu73gyNjQgLSBjb3JlIDE2NCByMzEwOCAzMWUxOWY5IC0gSC4yNjQvTVBFRy00IEFWQyBjb2RlYyAtIENvcHlsZWZ0IDIwMDMtMjAyMyAtIGh0dHA6Ly93d3cudmlkZW9sYW4ub3JnL3gyNjQuaHRtbCAtIG9wdGlvbnM6IGNhYmFjPTAgcmVmPTEgZGVibG9jaz0xOi0zOi0zIGFuYWx5c2U9MHgxOjB4MSBtZT1oZXggc3VibWU9MiBwc3k9MSBwc3lfcmQ9Mi4wMDowLjcwIG1peGVkX3JlZj0wIG1lX3JhbmdlPTE2IGNocm9tYV9tZT0xIHRyZWxsaXM9MCA4eDhkY3Q9MCBjcW09MCBkZWFkem9uZT0yMSwxMSBmYXN0X3Bza2lwPTEgY2hyb21hX3FwX29mZnNldD0wIHRocmVhZHM9MiBsb29rYWhlYWRfdGhyZWFkcz0xIHNsaWNlZF90aHJlYWRzPTAgbnI9MCBkZWNpbWF0ZT0xIGludGVybGFjZWQ9MCBibHVyYXlfY29tcGF0PTAgc3RpdGNoYWJsZT0xIGNvbnN0cmFpbmVkX2ludHJhPTAgYmZyYW1lcz0wIHdlaWdodHA9MCBrZXlpbnQ9MjUwIGtleWludF9taW49MTAgc2NlbmVjdXQ9NDAgaW50cmFfcmVmcmVzaD0wIHJjX2xvb2thaGVhZD0xMCByYz1jcmYgbWJ0cmVlPTEgY3JmPTIzLjAgcWNvbXA9MC42MCBxcG1pbj0wIHFwbWF4PTY5IHFwc3RlcD00IGlwX3JhdGlvPTEuNDAgYXE9MToxLjIwAIAAAAAbZYiEBXOf//8PRQABL78nJyddddddddddddeAAAAAB0GaIBXOcIwAAAAHQZpAFc5wjAAAAAdBmmAVznCMAAAAB0GagBXOcIwAAAAHQZqgFc5wjAAAAAdBmsAVznCMAAAAB0Ga4BXOcIwAAAAHQZsAFc5wjAAAAAdBmyAVznCMAAAAB0GbQBXOcIwAAAAHQZtgFc5wjAAAAAdBm4AVznCMAAAAB0GboBXOcIwAAAAHQZvAFc5wjAAAAAdBm+AVznCMAAAAB0GaABXOcIwAAAAHQZogFc5wjAAAAAdBmkAUznCMAAAAB0GaYBPOcIw=';
// iOS keeps the screen on only for a playing video that has sound, or for a live video stream (like a video call).
// So also play a tiny live stream from a 2×2 canvas.
const nosleep2 = $('nosleep2');
let wakeStream = null;
function liveStream() {
  if (wakeStream) return wakeStream;
  const c = document.createElement('canvas');
  c.width = c.height = 2;
  if (!c.captureStream) return null;
  const x = c.getContext('2d');
  let t = 0;
  const paint = () => { x.fillStyle = (t++ & 1) ? '#000' : '#010101'; x.fillRect(0, 0, 2, 2); };
  paint();
  setInterval(paint, 1000);
  wakeStream = c.captureStream(2);
  return wakeStream;
}
async function keepAwake() {
  try { nosleep.muted = true; await nosleep.play(); } catch (e) {}
  try {
    const st = liveStream();
    if (st) {
      if (nosleep2.srcObject !== st) nosleep2.srcObject = st;
      nosleep2.muted = true;
      await nosleep2.play();
    }
  } catch (e) {}
  try {
    if ('wakeLock' in navigator && document.visibilityState === 'visible') await navigator.wakeLock.request('screen');
  } catch (e) {}
}
document.addEventListener('visibilitychange', () => { if (started && document.visibilityState === 'visible') keepAwake(); });
setInterval(() => { if (started && document.visibilityState === 'visible' && (nosleep.paused || nosleep2.paused)) keepAwake(); }, 10000);

function route() {
  if (!master) return;
  master.disconnect();
  if (showVideo()) { master.connect(ctx.destination); out.pause(); }   // page on screen: lowest delay
  else { master.connect(dest); out.play().catch(() => {}); }           // sound only: keeps playing in background
}

$('go').onclick = async () => {
  if (started) return;
  started = true;
  // Android & other non-iOS phones: full screen right away (must happen in the tap itself)
  if (!isIOS && canFs && 'ontouchstart' in window && showVideo()) {
    const el = document.documentElement, req = el.requestFullscreen || el.webkitRequestFullscreen;
    if (req) { try { const r = req.call(el); if (r && r.catch) r.catch(() => {}); } catch (e) {} }
  }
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
  const standalone = navigator.standalone === true || matchMedia('(display-mode: standalone)').matches || matchMedia('(display-mode: fullscreen)').matches;
  if (isIOS && !standalone && showVideo()) {
    const n = $('appname');
    n.textContent = 'Без панелей Safari: «Поділитися» → «На початковий екран» і відкривай з іконки';
    document.body.classList.add('showname');
    clearTimeout(nameTimer);
    nameTimer = setTimeout(() => document.body.classList.remove('showname'), 7000);
  }
  // the edge "Back" swipe (Android, Safari) must not leave the stream: it toggles the menu instead
  try {
    history.pushState({ ps: 1 }, '');
    window.addEventListener('popstate', () => {
      history.pushState({ ps: 1 }, '');
      if (document.body.classList.contains('panel')) document.body.classList.remove('panel');
      else menuOpen() ? closeMenu() : openMenu();
    });
  } catch (e) {}
  sendMode();
  connectAudio();
  startVideo();
  setTimeout(fitScreen, 600);
  setInterval(tick, 500);
  setInterval(pollApp, 1000);
  let seen = null;
  try { seen = localStorage.getItem('gestSeen'); } catch (e) {}
  if (!seen && touch.checked && 'ontouchstart' in window && showVideo()) setTimeout(showGestures, 1500);
};

// ---------- audio: [8 bytes capture time][PCM 48 kHz stereo s16le] ----------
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
  if (sound !== 'phone' || ab.byteLength <= 8) return;
  if (ctx.state !== 'running') ctx.resume();
  const ts = new DataView(ab).getFloat64(0, true);
  const s = new Int16Array(ab, 8), n = s.length >> 1;
  if (!n) return;
  const now = ctx.currentTime;
  const target = Math.max(0.03, (autoDelay + manualAudio()) / 1000);
  if (playHead < now + 0.005 || playHead - now < target - 0.04) playHead = now + target;   // start, underrun or delay raised
  else if (playHead - now > target + 0.08) return;                                         // too far behind or delay lowered: drop
  const b = ctx.createBuffer(2, n, RATE), L = b.getChannelData(0), R = b.getChannelData(1);
  for (let i = 0; i < n; i++) { L[i] = s[2 * i] / 32768; R[i] = s[2 * i + 1] / 32768; }
  const src = ctx.createBufferSource();
  src.buffer = b;
  src.connect(master);
  src.start(playHead);
  const heard = performance.now() + (playHead - now + (ctx.outputLatency || ctx.baseLatency || 0)) * 1000;
  const lag = heard - ts - manualAudio();
  audioLag = audioLag == null ? lag : audioLag * 0.95 + lag * 0.05;
  playHead += n / RATE;
}

// ---------- make the second screen the same shape as this device (no black bars) ----------
let fitTimer = null, lastFitAspect = 0;
function deviceAspect() {
  const landscapeNow = innerWidth > innerHeight;
  if (landscapeNow) return innerWidth / innerHeight;                 // what is visible right now
  const a = Math.max(screen.width, screen.height), b = Math.min(screen.width, screen.height);
  return a / b;                                                      // held upright: assume it will be turned
}
function fitScreen() {
  if (!started || !showVideo() || show.value === '0') return;        // only the virtual (second) screen
  const a = fill.checked ? deviceAspect() : 16 / 9;                 // off: a normal 16:9 screen with black bars
  if (Math.abs(a - lastFitAspect) < 0.02) return;
  lastFitAspect = a;
  fetch(withKey('/api/fit?a=' + a.toFixed(3))).then(r => r.json()).then(j => {
    if (j.changed) setTimeout(() => startVideo(), 1200);             // the screen size changed: restart the picture
  }).catch(() => {});
}
addEventListener('resize', () => { clearTimeout(fitTimer); fitTimer = setTimeout(fitScreen, 900); });

// ---------- video: [1 byte type][8 bytes capture time][data]; type 0 = JPEG, 1 = H.264, 2 = H.264 keyframe ----------
let decoder = null, needKey = true;

async function startVideo() {
  if (vws) { vws.onclose = null; try { vws.close(); } catch (e) {} vws = null; }
  closeDecoder();
  route();
  if (!showVideo()) { document.body.classList.remove('on', 'panel', 'stopped'); return; }
  document.body.classList.add('on');
  document.body.classList.remove('panel');
  codec = 'jpeg';
  if (!h264Failed && 'VideoDecoder' in window) {
    try { const caps = await (await fetch(withKey('/api/caps'))).json(); if (caps.h264) codec = 'h264'; } catch (e) {}
  }
  const sock = new WebSocket(withKey('ws://' + location.host + '/video?screen=' + show.value + '&w=' + q.value + '&codec=' + codec));
  sock.binaryType = 'arraybuffer';
  sock.onmessage = e => frame(e.data);
  sock.onclose = () => setTimeout(() => { if (vws === sock && showVideo()) startVideo(); }, 1000);
  vws = sock;
}

function frame(ab) {
  if (ab.byteLength <= 9) return;
  const view = new DataView(ab);
  const type = view.getUint8(0), ts = view.getFloat64(1, true);
  const data = new Uint8Array(ab, 9);
  lastFrame = Date.now();
  if (type === 0) jpeg(data, ts);
  else h264(data, type === 2, ts);
}

function manualAudio() { return Math.max(0, Number(d.value)); }   // slider right: sound later
function manualVideo() { return Math.max(0, -Number(d.value)); }  // slider left: picture later
function noteVideoLag(ts) {
  const lag = performance.now() - ts - manualVideo();
  videoLag = videoLag == null ? lag : videoLag * 0.9 + lag * 0.1;
  frames++;
}

let decoding = false, pendingJpeg = null;
function jpeg(data, ts) {
  if (decoding) { pendingJpeg = [data, ts]; return; }
  decoding = true;
  drawJpeg(data, ts);
}
async function drawJpeg(data, ts) {
  try {
    const bmp = await createImageBitmap(new Blob([data], { type: 'image/jpeg' }));
    showFrame(bmp, ts);
  } catch (e) {}
  if (pendingJpeg) { const [p, t] = pendingJpeg; pendingJpeg = null; drawJpeg(p, t); }
  else decoding = false;
}

// ---------- picture delay (when the sound on this device comes out later than the picture) ----------
const vq = [];
let vqRunning = false;
function videoHold() { return videoDelay + manualVideo(); }
function drawFrame(f, ts) {
  const w = f.displayWidth || f.width, h = f.displayHeight || f.height;
  if (cv.width !== w || cv.height !== h) { cv.width = w; cv.height = h; }
  g.drawImage(f, 0, 0, w, h);
  f.close();
  noteVideoLag(ts);
}
function showFrame(bmp, ts) {
  const hold = videoHold();
  if (hold < 5 && !vq.length) { drawFrame(bmp, ts); return; }
  vq.push({ bmp, ts, due: performance.now() + hold });
  while (vq.length > 45) vq.shift().bmp.close();
  if (!vqRunning) { vqRunning = true; requestAnimationFrame(vqTick); }
}
function vqTick() {
  const now = performance.now();
  let item = null;
  while (vq.length && vq[0].due <= now) { if (item) item.bmp.close(); item = vq.shift(); }
  if (item) drawFrame(item.bmp, item.ts);
  if (vq.length) requestAnimationFrame(vqTick); else vqRunning = false;
}

function codecFromSps(b) {
  for (let i = 0; i + 6 < b.length; i++) {
    if (b[i] === 0 && b[i + 1] === 0 && b[i + 2] === 1 && (b[i + 3] & 0x1f) === 7) {
      return 'avc1.' + [b[i + 4], b[i + 5], b[i + 6]].map(x => x.toString(16).padStart(2, '0')).join('');
    }
  }
  return null;
}
function closeDecoder() {
  if (decoder) { try { decoder.close(); } catch (e) {} }
  decoder = null;
  needKey = true;
}
function h264Fail() {
  if (h264Failed) return;
  h264Failed = true;   // this phone can't decode our H.264 — use JPEG from now on
  startVideo();
}
function h264(data, key, ts) {
  if (!decoder) {
    if (!key) return;
    const c = codecFromSps(data);
    if (!c) return;
    try {
      decoder = new VideoDecoder({
        output: f => {
          const t = f.timestamp / 1000;
          if (videoHold() < 5 && !vq.length) { drawFrame(f, t); return; }
          createImageBitmap(f).then(b => showFrame(b, t)).catch(() => {}).finally(() => f.close());   // don't hold the decoder's frames
        },
        error: () => h264Fail(),
      });
      decoder.configure({ codec: c, optimizeForLatency: true });
    } catch (e) { h264Fail(); return; }
  }
  if (needKey && !key) return;
  needKey = false;
  if (decoder.decodeQueueSize > 4) { needKey = true; return; }   // falling behind: skip to the next keyframe
  try {
    decoder.decode(new EncodedVideoChunk({ type: key ? 'key' : 'delta', timestamp: Math.round(ts * 1000), data }));
  } catch (e) { h264Fail(); }
}

// ---------- touch → mouse on the laptop ----------
let tStart = null, tMoved = false, lastY = 0, lastX = 0, swipeAxis = null, lpTimer = null, lastTapTime = 0, lastTapPos = null;
function toPicture(x, y) {
  const r = cv.getBoundingClientRect(), cw = cv.width, ch = cv.height;
  if (!cw || !ch) return null;
  const sc = (fill.checked ? Math.max : Math.min)(r.width / cw, r.height / ch), w = cw * sc, h = ch * sc;
  const nx = (x - r.left - (r.width - w) / 2) / w, ny = (y - r.top - (r.height - h) / 2) / h;
  return (nx < 0 || ny < 0 || nx > 1 || ny > 1) ? null : { nx, ny };
}
function sendInput(t, p, delta) {
  if (!touch.checked || show.value === 'none') return;
  const q2 = toPicture(p.x, p.y);
  if (!q2) return;
  fetch(withKey('/api/input?t=' + t + '&x=' + q2.nx.toFixed(4) + '&y=' + q2.ny.toFixed(4) + '&d=' + (delta || 0) + '&s=' + show.value)).catch(() => {});
}
let lastTouch = 0;
cv.addEventListener('touchstart', e => {
  e.preventDefault();
  lastTouch = Date.now();
  if (document.body.classList.contains('panel')) { document.body.classList.remove('panel'); tStart = null; return; }
  if (menuOpen()) { closeMenu(); tStart = null; return; }
  if (e.touches.length === 2) { tStart = null; clearTimeout(lpTimer); openMenu(); return; }
  if (e.touches.length !== 1) { tStart = null; return; }
  const t = e.touches[0];
  tStart = { x: t.clientX, y: t.clientY };
  tMoved = false;
  swipeAxis = null;
  lastY = t.clientY;
  lastX = t.clientX;
  clearTimeout(lpTimer);
  lpTimer = setTimeout(() => { if (tStart && !tMoved) { sendInput('rclick', tStart); tStart = null; lastTapTime = 0; } }, 600);
}, { passive: false });
cv.addEventListener('touchmove', e => {
  e.preventDefault();
  if (!tStart) return;
  const t = e.touches[0];
  const dxAll = t.clientX - tStart.x, dyAll = t.clientY - tStart.y;
  if (!tMoved && (Math.abs(dxAll) > 12 || Math.abs(dyAll) > 12)) {
    tMoved = true;
    clearTimeout(lpTimer);
    swipeAxis = Math.abs(dyAll) >= Math.abs(dxAll) ? 'y' : 'x';
  }
  if (!tMoved) return;
  if (swipeAxis === 'y') {
    const dy = t.clientY - lastY;
    if (Math.abs(dy) >= 8) { sendInput('wheel', tStart, Math.round(dy * 4)); lastY = t.clientY; }
  } else {
    const dx = t.clientX - lastX;
    if (Math.abs(dx) >= 8) { sendInput('hwheel', tStart, Math.round(-dx * 4)); lastX = t.clientX; }
  }
}, { passive: false });
cv.addEventListener('touchend', e => {
  e.preventDefault();
  clearTimeout(lpTimer);
  if (tStart && !tMoved) {
    const now = Date.now();
    const near = lastTapPos && Math.hypot(tStart.x - lastTapPos.x, tStart.y - lastTapPos.y) < 40;
    if (now - lastTapTime < 400 && near) {
      sendInput('click', lastTapPos);   // second click on exactly the same spot → Windows sees a double-click
      lastTapTime = 0;
    } else {
      sendInput('click', tStart);
      lastTapTime = now;
      lastTapPos = tStart;
    }
  }
  tStart = null;
}, { passive: false });
// mouse (computers, tablets with a mouse)
cv.addEventListener('click', e => {
  if (document.body.classList.contains('panel')) { document.body.classList.remove('panel'); return; }
  if (menuOpen()) { closeMenu(); return; }
  if (Date.now() - lastTouch < 800) return;
  sendInput('click', { x: e.clientX, y: e.clientY });
});
cv.addEventListener('contextmenu', e => {
  e.preventDefault();
  if (Date.now() - lastTouch < 800) return;
  sendInput('rclick', { x: e.clientX, y: e.clientY });
});
let wheelAcc = 0, wheelTimer = null, wheelAt = null;
cv.addEventListener('wheel', e => {
  e.preventDefault();
  wheelAcc += -e.deltaY * (e.deltaMode === 1 ? 40 : 1);
  wheelAt = { x: e.clientX, y: e.clientY };
  if (!wheelTimer) wheelTimer = setTimeout(() => {
    const dd = Math.round(Math.max(-1200, Math.min(1200, wheelAcc)));
    wheelAcc = 0; wheelTimer = null;
    if (dd) sendInput('wheel', wheelAt, dd);
  }, 60);
}, { passive: false });

// ---------- status, auto-sync, "stopped" overlay ----------
function tick() {
  if (!ctx) return;
  const connected = ws && ws.readyState === 1 && Date.now() - lastMsg < 1500;
  const fps = frames * 2; frames = 0;
  const live = vws && vws.readyState === 1 && Date.now() - lastFrame < 2000;

  if (sound === 'phone' && showVideo() && live && audioLag != null && videoLag != null) {
    const diff = videoLag - audioLag;   // > 0: the picture shows later than the sound is heard
    if (diff > 15) {            // picture late: first stop holding it back, then delay the sound
      if (videoDelay > 0) videoDelay = Math.max(0, videoDelay - diff * 0.5);
      else autoDelay = Math.min(1000, autoDelay + diff * 0.5);
    } else if (diff < -15) {    // sound late (slow speaker/Bluetooth, common on Android): play sound sooner, else hold the picture
      if (autoDelay > 30) autoDelay = Math.max(30, autoDelay + diff * 0.5);
      else videoDelay = Math.min(600, videoDelay - diff * 0.5);
    }
  } else if (!showVideo()) {
    autoDelay = 80;   // no picture to wait for
    videoDelay = 0;
  }
  $('auto').textContent = videoDelay > 5 ? 'картинка +' + Math.round(videoDelay) + ' мс' : 'звук +' + Math.round(autoDelay) + ' мс';

  const snd = !connected ? 'Звук: підключаюсь…' : (sound === 'phone' ? 'Звук: тут ✅' : 'Звук: на ноутбуці');
  const pic = showVideo() ? (live ? 'Картинка: ' + fps + ' к/с (' + (codec === 'h264' ? 'H.264' : 'JPEG') + ')' : 'Картинка: підключаюсь…') : 'Картинка: вимк.';
  st.textContent = snd + '  ·  ' + pic;
  document.body.classList.toggle('stopped', showVideo() && !live && lastFrame > 0);
}
</script>
</body>
</html>
""";
}
