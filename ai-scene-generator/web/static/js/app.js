// Sahne Atölyesi — interface logic: compose a request, follow the job over SSE, then watch the scene form.
import { Forge, STAGES, escapeHtml } from './forge.js';
import { Backdrop } from './backdrop.js';
import { sound } from './audio.js';

const $ = (s, el = document) => el.querySelector(s);
const $$ = (s, el = document) => [...el.querySelectorAll(s)];

const VOICE = {
  perception: { name: 'GÖZ', c: 'var(--v-perception)', num: '0' },
  form: { name: 'BİÇİM', c: 'var(--v-form)' },
  colour: { name: 'RENK', c: 'var(--v-colour)' },
  material: { name: 'MALZEME', c: 'var(--v-material)' },
  light: { name: 'IŞIK', c: 'var(--v-light)' },
  detail: { name: 'AYRINTI', c: 'var(--v-detail)' },
  atmosphere: { name: 'ATMOSFER', c: 'var(--v-atmosphere)' },
  camera: { name: 'KAMERA', c: 'var(--v-camera)' },
};

const LOCAL_VOICES = {
  perception: 'Bir oda daha. Işık bir yerden giriyor, gölgeler bir yere kaçıyor. Önce yalnızca bakıyorum.',
  form: 'Kil gibi, renksiz. Duvarlar, zemin, büyük kütleler: önce iskelet, sonra ruh.',
  colour: 'Düz renkler sürülüyor. Henüz doku yok, yalnızca niyet var.',
  material: 'Ahşap ahşap gibi, kumaş kumaş gibi davranmayı öğreniyor. Yüzeyler hafızasını geri alıyor.',
  light: 'Işık geldi. Gölgeler nesneleri yere bağlıyor; oda ilk kez nefes alıyor.',
  detail: 'Küçük şeyler. Kimse onları fark etmez ama yokluklarını herkes hisseder.',
  atmosphere: 'Hava kalınlaşıyor, toz ışıkta asılı. Bir yerin havası olmadan o yer yoktur.',
  camera: 'Ve bakış. Öğrencinin gözü buradan başlayacak; gerisi onun merakına kalmış.',
};

const state = {
  file: null,
  place: 'auto',
  job: null,
  es: null,
  plan: null,
  voices: { ...LOCAL_VOICES },
  result: null,
  project: null,
  source: null,
  startedAt: 0,
  timer: 0,
  speeds: [1, 2, 0.5],
  outputDir: '',
};

// ------------------------------------------------------------------ boot
const backdrop = new Backdrop($('#backdrop'));
let forge = null;

function toast(text, error = false) {
  const t = $('#toast');
  t.textContent = text;
  t.classList.toggle('error', error);
  t.classList.add('show');
  clearTimeout(toast.h);
  toast.h = setTimeout(() => t.classList.remove('show'), 4200);
}

function wireSounds(root = document) {
  $$('button, .card, .dropzone, .suggest, .toggle', root).forEach((el) => {
    if (el.dataset.snd) return;
    el.dataset.snd = '1';
    el.addEventListener('mouseenter', () => sound.hover());
  });
}

const soundBtn = $('#sound-toggle');
soundBtn.setAttribute('aria-pressed', String(sound.enabled));
soundBtn.addEventListener('click', () => {
  sound.setEnabled(!sound.enabled);
  soundBtn.setAttribute('aria-pressed', String(sound.enabled));
  if (sound.enabled) sound.toggle(true);
});
document.addEventListener('pointerdown', () => sound.ensure(), { once: true });

state.mode = 'fast';
const MODE_HINT = {
  fast: 'yönetmen okur, yerel AI modeller, sen izlersin',
  atelier: 'Claude Code fotoğrafı okur, Blender\'da yedi katmanda kurar; her katmanı canlı izlersin',
};
function setMode(value) {
  state.mode = value;
  $$('#mode button').forEach((b) => b.setAttribute('aria-checked', String(b.dataset.value === value)));
  if (state.file) $('#go-hint').textContent = MODE_HINT[value];
}
$$('#mode button').forEach((b) => b.addEventListener('click', () => {
  if (b.disabled) return;
  sound.click();
  setMode(b.dataset.value);
}));

function renderAtelier(a) {
  const btn = $('#mode [data-value=atelier]');
  const note = $('#mode-note');
  const ready = a && a.state === 'ready';
  btn.disabled = !ready;
  note.classList.toggle('warn', !ready);
  const why = { 'no-cli': 'Claude Code kurulu değil.', 'no-blender': 'Blender 5.2 bulunamadı.',
    'not-logged-in': 'Claude Code oturumu yok: bir terminalde claude yaz, /login ile gir.' };
  note.textContent = ready
    ? 'Atölye: API anahtarı yok, Claude aboneliğinle çalışır (kullanım limitinden düşer).'
    : (a && a.state === 'checking' ? 'Atölye kontrol ediliyor…' : `Atölye kapalı — ${why[a?.detail] || a?.detail || ''}`);
  if (!ready && state.mode === 'atelier') setMode('fast');
}

async function health() {
  try {
    const h = await (await fetch('/api/health')).json();
    state.outputDir = h.outputDir || '';
    const cc = $('#chip-ai');
    cc.dataset.state = h.ai;
    const who = h.provider === 'claude' ? 'Claude' : 'Gemini';
    $('b', cc).textContent = h.ai === 'ready' ? `${who} · hazır` : h.ai === 'off' ? 'kapalı · yerel anlatım' : 'bakılıyor';
    cc.title = h.ai === 'ready' ? `Sunucu tarafında ${h.model}` : 'Anahtar yok ya da ulaşılamıyor; anlatım yerel metinlerle sürer. Tıkla: Ayarlar';
    const useAi = $('#use-ai');
    if (h.ai === 'ready' && useAi.disabled) useAi.checked = true; // a key was just added
    useAi.disabled = h.ai !== 'ready';
    if (h.ai === 'off') useAi.checked = false;
    const lc = $('#chip-local');
    lc.dataset.state = h.localVision ? 'ready' : 'off';
    $('b', lc).textContent = h.localVision ? 'hazır' : 'kapalı';
    renderAtelier(h.atelier);
    if (h.ai === 'checking' || h.atelier?.state === 'checking') setTimeout(health, 2500);
  } catch {
    setTimeout(health, 4000);
  }
}
health();

// ------------------------------------------------------------------ compose
const dz = $('#dropzone');
const input = $('#photo-input');

function settle() { // the photo "settles" like wet paint: displacement eases from strong to none
  const map = $('#settle-map');
  const t0 = performance.now();
  const run = (now) => {
    const t = Math.min(1, (now - t0) / 1400);
    map.setAttribute('scale', String(110 * Math.pow(1 - t, 3)));
    if (t < 1) requestAnimationFrame(run);
  };
  requestAnimationFrame(run);
}

function setFile(file) {
  if (!file) return;
  if (!/^image\/(jpeg|png|webp)$/.test(file.type)) {
    toast('Yalnızca JPG, PNG ya da WEBP fotoğraf.', true);
    sound.error();
    return;
  }
  state.file = file;
  const url = URL.createObjectURL(file);
  const img = $('#photo-preview');
  img.onload = () => {
    const pano = Math.abs(img.naturalWidth / img.naturalHeight - 2) < 0.05;
    $('#photo-meta').textContent = `${img.naturalWidth}×${img.naturalHeight} · ${(file.size / 1e6).toFixed(1)} MB${pano ? ' · 360° panorama' : ''}`;
  };
  img.src = url;
  $('#perc-photo').src = url;
  dz.classList.add('has-photo');
  settle();
  sound.brush();
  $('#go').disabled = false;
  $('#go-hint').textContent = MODE_HINT[state.mode];
}

input.addEventListener('change', () => setFile(input.files[0]));
['dragenter', 'dragover'].forEach((ev) => dz.addEventListener(ev, (e) => { e.preventDefault(); dz.classList.add('drag'); }));
['dragleave', 'drop'].forEach((ev) => dz.addEventListener(ev, (e) => { e.preventDefault(); dz.classList.remove('drag'); }));
dz.addEventListener('drop', (e) => setFile(e.dataTransfer.files[0]));

async function loadSamples() {
  try {
    const list = await (await fetch('/api/samples')).json();
    if (!list.length) return;
    const box = $('#samples');
    box.innerHTML = '<span>ya da bir örnek:</span>';
    list.forEach((s, i) => {
      const b = document.createElement('button');
      b.className = 'sample';
      b.type = 'button';
      b.title = s.name;
      b.style.setProperty('--r', `${(i % 2 ? 1 : -1) * (1 + (i % 3))}deg`);
      b.innerHTML = `<img src="${s.url}" alt="${escapeHtml(s.name)}" loading="lazy">`;
      b.addEventListener('click', async () => {
        sound.click();
        const blob = await (await fetch(s.url)).blob();
        setFile(new File([blob], s.name, { type: blob.type || 'image/jpeg' }));
      });
      box.appendChild(b);
    });
    wireSounds(box);
  } catch { /* samples are optional */ }
}
loadSamples();

$$('.suggest').forEach((b) => b.addEventListener('click', () => {
  sound.key();
  const ta = $('#request');
  ta.value = (ta.value.trim() ? ta.value.trim() + ' ' : '') + b.textContent + '.';
  ta.focus();
}));
$('#request').addEventListener('keydown', (e) => { if (e.key.length === 1 && Math.random() < 0.6) sound.key(); });

$$('#place button').forEach((b) => b.addEventListener('click', () => {
  $$('#place button').forEach((x) => x.setAttribute('aria-checked', String(x === b)));
  state.place = b.dataset.value;
  sound.toggle(true);
}));

const range = $('#hotspots');
const syncRange = () => {
  $('#hs-out').textContent = range.value;
  range.style.setProperty('--p', `${((range.value - range.min) / (range.max - range.min)) * 100}%`);
};
range.addEventListener('input', () => { syncRange(); sound.key(); });
syncRange();
$$('.toggle input').forEach((t) => t.addEventListener('change', () => sound.toggle(t.checked)));

// ------------------------------------------------------------------ archive
async function loadLibrary() {
  const box = $('#cards');
  try {
    const items = await (await fetch('/api/library')).json();
    if (!items.length) { box.innerHTML = '<div class="cards-empty">Henüz sahne yok. İlk tuvali sen boya.</div>'; return; }
    box.innerHTML = '';
    items.forEach((it, i) => {
      const card = document.createElement('button');
      card.className = 'card';
      card.type = 'button';
      card.style.setProperty('--r', `${((i * 37) % 5) - 2}deg`);
      card.style.setProperty('--d', `${i * 0.05}s`);
      const medium = it.kind === 'medium-poly';
      card.innerHTML = `
        <span class="badge ${medium ? '' : 'low'}">${medium ? 'USTA İŞİ · MEDIUM-POLY' : 'LOW-POLY'}</span>
        <div class="card-img">${it.thumb ? `<img src="${it.thumb}" alt="" loading="lazy">` : `<div class="ph">${escapeHtml(it.title.slice(0, 1))}<small>METİNDEN</small></div>`}</div>
        <div class="card-body"><div class="card-title">${escapeHtml(it.title)}</div>
        <div class="card-meta">${it.hotspots} hotspot · ${it.zones} alan · ${it.mb} MB</div></div>`;
      card.addEventListener('click', () => openArchived(it));
      box.appendChild(card);
    });
    wireSounds(box);
  } catch {
    box.innerHTML = '<div class="cards-empty">Arşiv okunamadı.</div>';
  }
}
loadLibrary();

// ------------------------------------------------------------------ screens
function curtain(midway) {
  const c = document.createElement('div');
  c.className = 'curtain';
  c.innerHTML = '<i style="top:0"></i><i style="top:25%"></i><i style="top:50%"></i><i style="top:75%"></i>';
  document.body.appendChild(c);
  requestAnimationFrame(() => c.classList.add('run'));
  sound.brush();
  setTimeout(midway, 620);
  setTimeout(() => c.remove(), 1500);
}

function show(screen) {
  document.body.dataset.screen = screen;
  $('#screen-compose').hidden = screen !== 'compose';
  $('#screen-forge').hidden = screen !== 'forge';
  window.scrollTo(0, 0);
  if (screen === 'forge') {
    if (!forge) {
      forge = new Forge($('#gl'), $('#pins'), {
        onPin: (h, i) => selectHotspot(i),
        onHover: () => sound.hover(),
        onDetail: () => sound.pluck(Math.floor(Math.random() * 8)),
        onPinShown: (i) => sound.pin(i),
      });
      window.__forge = forge; // handy for inspecting the scene from the browser console
    }
    forge.onResize();
  }
}

function buildTracker() {
  const ol = $('#tracker');
  const all = [{ key: 'perception', num: '0', name: 'GÖZ' }, ...STAGES];
  ol.innerHTML = '<span class="fill"></span>' + all.map((s) =>
    `<li class="step" data-key="${s.key}" style="--c:${VOICE[s.key].c}"><span class="dot">${s.num}</span><span class="nm">${s.name}</span></li>`).join('');
}

function setTrackerIndex(idx) { // idx: 0 = perception, 1..7 = stages, 8 = all done
  const steps = $$('#tracker .step');
  steps.forEach((s, i) => {
    s.classList.toggle('done', i < idx);
    s.classList.toggle('active', i === idx);
  });
  const pct = Math.min(1, idx / (steps.length - 1));
  $('#tracker .fill').style.width = `${pct * 88}%`;
}

function resetForge() {
  buildTracker();
  setTrackerIndex(0);
  $('#voice-log').innerHTML = '';
  $('#dossier').innerHTML = '';
  $('#tab-dossier').disabled = true;
  selectTab('voices');
  $('#perception').classList.remove('gone');
  $('#perception').hidden = false;
  $('#perc-found').innerHTML = '';
  $('#perception').classList.remove('atelier');
  $('#perc-shot').classList.remove('on');
  $('#perc-shot').removeAttribute('src');
  $('#perc-bar').style.width = '0%';
  $('#perc-pct').textContent = '0%';
  $('#zone-card').hidden = true;
  $('#t-replay').disabled = true;
  $('#t-home').disabled = true;
  $('#t-skip').disabled = false;
  state.result = null;
  state.project = null;
  if (forge) forge.clear();
}

function selectTab(name) {
  $$('.side-tabs button').forEach((b) => b.setAttribute('aria-selected', String(b.dataset.tab === name)));
  $('#tab-voices').hidden = name !== 'voices';
  $('#tab-dossierpane').hidden = name !== 'dossier';
}
$$('.side-tabs button').forEach((b) => b.addEventListener('click', () => { if (!b.disabled) { sound.click(); selectTab(b.dataset.tab); } }));

// ------------------------------------------------------------------ narration
const typing = { queue: Promise.resolve() };

function logSys(tag, text) {
  const d = document.createElement('div');
  d.className = 'entry sys';
  d.innerHTML = `<span class="tag">[${escapeHtml(tag)}]</span>${escapeHtml(text)}`;
  appendLog(d);
}

function logError(text) {
  const d = document.createElement('div');
  d.className = 'entry err';
  d.textContent = text;
  appendLog(d);
}

function appendLog(el) {
  const log = $('#voice-log');
  log.appendChild(el);
  const tab = $('#tab-voices');
  tab.scrollTo({ top: tab.scrollHeight, behavior: 'smooth' });
}

function speak(key, text, roman, budgetMs = 3800) {
  const v = VOICE[key];
  const d = document.createElement('div');
  d.className = 'entry voice typing';
  d.style.setProperty('--c', v.c);
  d.innerHTML = `<span class="who">${v.name}</span><span class="check">[${roman === '0' ? 'İLK BAKIŞ' : `AŞAMA ${roman}/VII`}]</span><span class="txt"></span>`;
  appendLog(d);
  const span = $('.txt', d);
  const chars = [...text];
  const per = Math.max(9, Math.min(28, budgetMs / Math.max(1, chars.length)));
  let i = 0;
  return new Promise((resolve) => {
    const tick = () => {
      span.textContent += chars[i++] || '';
      if (i % 4 === 0) sound.key();
      if (i < chars.length) setTimeout(tick, per);
      else { d.classList.remove('typing'); resolve(); }
    };
    tick();
  });
}

// ------------------------------------------------------------------ job flow
$('#go').addEventListener('click', start);

async function start() {
  if (!state.file) return;
  sound.carriage();
  const form = new FormData();
  form.append('photo', state.file);
  form.append('request_text', $('#request').value);
  form.append('title', $('#title').value);
  form.append('outdoor', state.place);
  form.append('max_hotspots', range.value);
  form.append('walking', $('#walking').checked);
  form.append('use_ai', $('#use-ai').checked && !$('#use-ai').disabled);
  form.append('mode', state.mode);
  $('#go').disabled = true;
  let jobId;
  try {
    const r = await fetch('/api/jobs', { method: 'POST', body: form });
    const data = await r.json();
    if (!r.ok) throw new Error(data.error || r.statusText);
    jobId = data.jobId;
  } catch (e) {
    $('#go').disabled = false;
    toast(`Gönderilemedi: ${e.message}`, true);
    sound.error();
    return;
  }
  state.source = 'job';
  state.voices = { ...LOCAL_VOICES };
  curtain(() => {
    show('forge');
    resetForge();
    sound.startDrone();
    follow(jobId);
  });
}

function follow(jobId) {
  state.job = jobId;
  state.startedAt = performance.now();
  clearInterval(state.timer);
  state.real = 0;
  state.shown = 0;
  state.timer = setInterval(() => {
    const s = Math.floor((performance.now() - state.startedAt) / 1000);
    $('#perc-time').textContent = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
    // between server events the bar creeps a little, never more than 7 points past the real value
    state.shown = Math.max(state.real, Math.min(state.real + 0.07, state.shown + 0.0015));
    setBar(state.shown);
  }, 500);
  const es = new EventSource(`/api/jobs/${jobId}/events`);
  state.es = es;
  es.onmessage = (m) => handle(JSON.parse(m.data));
  es.addEventListener('end', () => { es.close(); clearInterval(state.timer); });
  es.onerror = () => { /* EventSource reconnects by itself and resumes from Last-Event-ID */ };
}

function setBar(v) {
  const p = Math.round(Math.min(1, v) * 100);
  $('#perc-bar').style.width = `${p}%`;
  $('#perc-pct').textContent = `${p}%`;
}

function handle(ev) {
  switch (ev.type) {
    case 'queued':
      $('#perc-step').textContent = ev.position > 0 ? `Sırada ${ev.position}. — GPU bir önceki sahneyi bitiriyor` : 'Tuval hazırlanıyor';
      break;
    case 'log':
      logSys(ev.tag, ev.text);
      $('#perc-step').textContent = ev.text.replace(/\s*\(.*?\)\s*$/, '');
      if (/nesne bulundu:/.test(ev.text)) {
        const names = ev.text.split(':').slice(1).join(':').split(',').map((s) => s.replace(/\[.*?\]/g, '').trim()).filter(Boolean);
        $('#perc-found').innerHTML = names.map((n, i) => `<span style="--d:${i * 0.08}s">${escapeHtml(n)}</span>`).join('');
        names.forEach((_, i) => setTimeout(() => sound.pluck(i), i * 90));
      }
      break;
    case 'phase':
      if (ev.mode === 'atelier') {
        $('#perception').classList.add('atelier');
        $('#perc-step').textContent = 'Claude Code atölyeye giriyor';
      }
      break;
    case 'stage_shot': {
      const st = STAGES[ev.stage - 1];
      const shot = $('#perc-shot');
      const img = new Image();
      img.onload = () => {
        shot.classList.remove('on');
        void shot.offsetWidth;
        shot.src = img.src;
        shot.classList.add('on');
      };
      img.src = ev.url;
      setTrackerIndex(ev.stage);
      if (ev.voice) state.voices[st.key] = ev.voice;
      if (!ev.redo) {
        const banner = $('#stage-banner');
        banner.style.setProperty('--c', VOICE[st.key].c);
        $('.num', banner).textContent = st.num;
        $('.name', banner).textContent = st.name;
        banner.classList.remove('show');
        void banner.offsetWidth;
        banner.classList.add('show');
        sound.stage(ev.stage);
        speak(st.key, ev.voice || LOCAL_VOICES[st.key], st.num, 5200);
      } else {
        logSys('BLENDER', `Katman ${st.num} düzeltildi ve yeniden çizildi.`);
      }
      break;
    }
    case 'progress':
      state.real = ev.value;
      state.shown = Math.max(state.shown || 0, ev.value);
      setBar(state.shown);
      break;
    case 'analysis':
      state.plan = ev;
      state.voices = { ...LOCAL_VOICES, ...(ev.voices || {}) };
      if (ev.palette && ev.palette.length >= 3) {
        backdrop.setPalette(ev.palette);
        forge && forge.setPalette(ev.palette);
      }
      if (!['local', 'atelier'].includes(ev.source)) logSys('YÖNETMEN', `“${ev.title_tr}” — ${ev.summary_tr}`);
      break;
    case 'voice':
      speak('perception', ev.text, '0', 4200);
      sound.stage(0);
      break;
    case 'result':
      state.result = ev;
      reveal(ev.model_url, ev.project_url);
      break;
    case 'error':
      logError(`Sahne kurulamadı: ${ev.message}`);
      toast('Sahne kurulamadı. Ayrıntı iç ses günlüğünde.', true);
      sound.error();
      sound.stopDrone();
      $('#perc-step').textContent = 'Tuval yırtıldı — yeni bir fotoğrafla dene.';
      break;
  }
}

async function reveal(modelUrl, projectUrl) {
  try {
    const project = await (await fetch(projectUrl)).json();
    state.project = project;
    $('#perc-step').textContent = 'Sahne yükleniyor…';
    await forge.load(modelUrl, project, (p) => { $('#perc-pct').textContent = `${Math.round(p * 100)}%`; });
  } catch (e) {
    logError(`Model açılamadı: ${e.message}`);
    sound.error();
    return;
  }
  $('#perception').classList.add('gone');
  setTimeout(() => { $('#perception').hidden = true; }, 1500);
  logRule();
  playStages();
}

function logRule() {
  const d = document.createElement('div');
  d.className = 'entry rule';
  appendLog(d);
}

function playStages() {
  setTrackerIndex(1);
  $('#t-skip').disabled = false;
  $('#t-replay').disabled = true;
  sound.startDrone();
  forge.play((i, st) => {
    setTrackerIndex(i + 1);
    const banner = $('#stage-banner');
    banner.style.setProperty('--c', VOICE[st.key].c);
    $('.num', banner).textContent = st.num;
    $('.name', banner).textContent = st.name;
    banner.classList.remove('show');
    void banner.offsetWidth;
    banner.classList.add('show');
    sound.stage(i + 1);
    speak(st.key, state.voices[st.key] || LOCAL_VOICES[st.key], st.num, (st.dur / forge.speed) * 850);
  }, done);
}

function done() {
  setTrackerIndex(8);
  sound.stopDrone();
  sound.success();
  $('#t-skip').disabled = true;
  $('#t-replay').disabled = false;
  $('#t-home').disabled = false;
  renderDossier();
  $('#tab-dossier').disabled = false;
  setTimeout(() => selectTab('dossier'), 1400);
}

function renderDossier() {
  const p = state.project;
  if (!p) return;
  const hs = p.editor.hotspots || [];
  const zones = p.editor.zones || [];
  const r = state.result || {};
  const plan = state.plan;
  const director = plan && !['local', 'atelier'].includes(plan.source) ? `${plan.source === 'claude' ? 'Claude' : 'Gemini'}${plan.model ? ' (' + plan.model + ')' : ''}` : '';
  const thumbs = state.source === 'job'
    ? `<div class="thumbs"><button data-img="${r.depth_url}"><img src="${r.depth_url}" alt=""><span>${r.mode === 'atelier' ? 'BİÇİM (I)' : 'DERİNLİK'}</span></button>
       <button data-img="${r.preview_url}"><img src="${r.preview_url}" alt=""><span>${r.mode === 'atelier' ? 'KAMERA (VII)' : 'NESNE KUTULARI'}</span></button></div>` : '';
  const sceneDir = state.outputDir ? `${state.outputDir}/${p.id}` : p.id;
  $('#dossier').innerHTML = `
    <h2>${escapeHtml(p.title)}</h2>
    ${r.summary ? `<p class="summary">${escapeHtml(r.summary)}</p>` : ''}
    <div class="src">${state.source === 'job' ? (plan?.source === 'atelier' ? 'modelleyen: Claude Code + Blender 5.2 (abonelik, API yok) · medium-poly, pişirilmiş' : director ? `yönetmen: ${escapeHtml(director)} · model: yerel derinlik + Qwen2.5-VL + low-poly` : 'anlatım: yerel · model: yerel derinlik + Qwen2.5-VL + low-poly') : 'arşivden · ' + escapeHtml(p.attribution?.author || '')}</div>
    <div class="stats"><div class="stat"><b>${hs.length}</b><span>hotspot</span></div><div class="stat"><b>${zones.length}</b><span>alan</span></div><div class="stat"><b>${p.navigationMode === 'walking' ? 'YÜRÜ' : 'SEYİR'}</b><span>gezinme</span></div></div>
    ${thumbs}
    <ol class="hs-list">${hs.map((h, i) => `<li><button data-i="${i}"><span class="n">${i + 1}</span><span><span class="t">${escapeHtml(h.title)}</span><span class="d">${escapeHtml(h.description || '')}</span></span></button></li>`).join('')}</ol>
    <div class="actions">
      <a class="act primary" href="/api/projects/${p.id}/model" download>GLB MODELİ İNDİR</a>
      <a class="act" href="/api/projects/${p.id}/project.json" target="_blank" rel="noopener">PROJECT.JSON</a>
      <button class="act" id="copy-studio">STUDIO YOLU</button>
    </div>
    <div class="studio-path">${r.studio_dir ? `Workplace Studio → Saved projects: ${escapeHtml(r.studio_dir)}` : 'Workplace Studio: ' + escapeHtml(sceneDir)}</div>`;
  $$('.hs-list button').forEach((b) => b.addEventListener('click', () => selectHotspot(Number(b.dataset.i))));
  $$('.thumbs button').forEach((b) => b.addEventListener('click', () => openLightbox(b.dataset.img)));
  $('#copy-studio').addEventListener('click', async () => {
    const text = r.studio_dir || sceneDir;
    try { await navigator.clipboard.writeText(text); toast('Proje klasörü panoya kopyalandı.'); } catch { toast(text); }
    sound.click();
  });
  wireSounds($('#dossier'));
}

function selectHotspot(i) {
  const p = state.project;
  if (!p) return;
  const h = p.editor.hotspots[i];
  const zone = (p.editor.zones || []).find((z) => z.id === h.zoneId);
  sound.click();
  sound.pin(i);
  if (zone) forge.flyToZone(zone);
  $$('#pins .pin').forEach((el, k) => el.classList.toggle('selected', k === i));
  $$('.hs-list button').forEach((el) => el.classList.toggle('selected', Number(el.dataset.i) === i));
  $('#zc-num').textContent = `HOTSPOT ${i + 1} / ${p.editor.hotspots.length}`;
  $('#zc-title').textContent = h.title;
  $('#zc-desc').textContent = h.description || '';
  const card = $('#zone-card');
  card.hidden = false;
  card.style.animation = 'none';
  void card.offsetWidth;
  card.style.animation = '';
}
$('#zc-close').addEventListener('click', () => { $('#zone-card').hidden = true; $$('#pins .pin').forEach((el) => el.classList.remove('selected')); sound.click(); });

function openLightbox(src) {
  const lb = $('#lightbox');
  $('img', lb).src = src;
  lb.hidden = false;
  sound.click();
}
$('#lightbox').addEventListener('click', () => { $('#lightbox').hidden = true; });

// ------------------------------------------------------------------ archive replay
function openArchived(item) {
  sound.carriage();
  state.source = 'archive';
  state.plan = null;
  state.voices = { ...LOCAL_VOICES };
  state.result = { summary: '' };
  curtain(async () => {
    show('forge');
    resetForge();
    $('#perc-photo').src = item.thumb || '';
    $('#perc-step').textContent = `Arşivden açılıyor: ${item.title}`;
    sound.startDrone();
    speak('perception', `“${item.title}”. Bu odayı daha önce kurmuştuk; şimdi katman katman yeniden boyayalım.`, '0', 3000);
    setTimeout(() => reveal(`/api/projects/${item.id}/model`, `/api/projects/${item.id}/project.json`), 1600);
  });
}

// ------------------------------------------------------------------ tools
$('#t-brush').addEventListener('click', () => {
  const on = $('#t-brush').getAttribute('aria-pressed') !== 'true';
  $('#t-brush').setAttribute('aria-pressed', String(on));
  forge.paint.strength = on ? 1 : 0;
  sound.toggle(on);
});
$('#t-speed').addEventListener('click', () => {
  state.speeds.push(state.speeds.shift());
  forge.speed = state.speeds[0];
  $('#t-speed').textContent = `${state.speeds[0]}×`.replace('0.5', '½');
  sound.click();
});
$('#t-skip').addEventListener('click', () => { if (forge && forge.timeline) { sound.brush(); forge.skip(); } });
$('#t-replay').addEventListener('click', async () => {
  if (!state.project) return;
  sound.carriage();
  $('#zone-card').hidden = true;
  const id = state.project.id;
  logRule();
  await forge.load(`/api/projects/${id}/model`, state.project);
  playStages();
});
$('#t-home').addEventListener('click', () => { sound.click(); $('#zone-card').hidden = true; forge.flyHome(); });
$('#new-scene').addEventListener('click', () => {
  sound.click();
  if (state.es) state.es.close();
  clearInterval(state.timer);
  sound.stopDrone();
  curtain(() => {
    if (forge) forge.clear();
    show('compose');
    $('#go').disabled = !state.file;
    loadLibrary();
  });
});

document.addEventListener('keydown', (e) => {
  if (document.body.dataset.screen !== 'forge' || e.target.closest('input, textarea')) return;
  if (e.key === 'Escape') { $('#zone-card').hidden = true; $('#lightbox').hidden = true; }
  if (e.key === ' ' && forge && forge.timeline) { e.preventDefault(); forge.skip(); }
  if (/^[1-9]$/.test(e.key) && state.project && state.project.editor.hotspots[Number(e.key) - 1]) selectHotspot(Number(e.key) - 1);
});

wireSounds();

// ------------------------------------------------------------------ settings: provider, model and the user's own keys
const REASONS = {
  'no-credentials': 'Anahtar yok — site yerel anlatımla çalışıyor.',
  'invalid-key': 'Kayıtlı anahtar artık geçerli değil.',
  'no-network': 'Sağlayıcıya ulaşılamıyor (internet?).',
  'no-permission': 'Anahtarın yetkisi yetmiyor.',
  'no-model': 'Bu anahtar seçili modeli göremiyor.',
  'quota': 'Kota doldu; biraz sonra yeniden dene.',
};
const KEY_UI = {
  gemini: {
    label: 'Gemini API anahtarı', placeholder: 'AIza…', asking: 'Google’a soruluyor…',
    help: 'Anahtar almak için: aistudio.google.com/apikey → Create API key. Kaydetmeden önce Google’a ücretsiz bir deneme isteği gider (model bilgisi okunur, token harcanmaz); geçersiz anahtar kaydedilmez. Gemini 4 Carbon’un ücretsiz kotası yok: anahtarın faturalı bir projede olmalı. Kota hatası gelirse o iş Gemini 3.8 Flash ile sürer.',
  },
  claude: {
    label: 'Claude API anahtarı', placeholder: 'sk-ant-…', asking: 'Anthropic’e soruluyor…',
    help: 'Anahtar almak için: console.anthropic.com → API Keys. Kaydetmeden önce Anthropic’e ücretsiz bir deneme isteği gider; geçersiz anahtar kaydedilmez. Anahtar girmezsen ortam değişkenine ya da ant auth login oturumuna bakılır.',
  },
};
let settings = null;
let editing = 'gemini'; // the provider whose key slot is shown

function renderSettings(s) {
  settings = s;
  editing = s.provider;
  $$('#provider button').forEach((b) => b.setAttribute('aria-checked', String(b.dataset.value === s.provider)));
  $('#gemini-model').innerHTML = s.geminiModels.map((m) => `<button type="button" role="radio" data-value="${m.id}"
    aria-checked="${s.provider === 'gemini' && m.id === s.model}">${escapeHtml(m.label)}</button>`).join('');
  $('#gemini-model-field').hidden = s.provider !== 'gemini';
  const ui = KEY_UI[s.provider];
  const slot = s.keys[s.provider];
  $('#key-label').textContent = ui.label;
  $('#key-input').placeholder = ui.placeholder;
  $('#key-help').textContent = ui.help;
  $('#key-status').dataset.state = s.status;
  let text;
  if (s.status === 'ready') {
    text = (s.source === 'settings' ? `Hazır · senin anahtarın (${slot.keyHint})` : 'Hazır · sistemdeki anahtar') + ` · ${s.model}`;
    if (s.fallback) text += ` · son iş kota yüzünden ${s.fallback} ile yapıldı`;
  } else if (s.status === 'checking') {
    text = 'Bakılıyor…';
  } else {
    text = REASONS[s.reason] || `Kapalı (${s.reason})`;
  }
  $('#key-status-text').textContent = text;
  $('#key-delete').disabled = !slot.hasKey;
}

async function loadSettings() {
  try {
    const s = await (await fetch('/api/settings')).json();
    renderSettings(s);
    if (s.status === 'checking' && !$('#settings').hidden) setTimeout(loadSettings, 1500);
  } catch { /* the toast on save covers errors */ }
}

async function sendJson(url, body, method = 'POST') {
  const init = { method };
  if (body) Object.assign(init, { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const r = await fetch(url, init);
  const data = await r.json();
  if (!r.ok) throw new Error(data.error || data.detail || r.statusText);
  return data;
}

let choosing = false;
async function choose(change) {
  if (choosing) return; // one switch at a time: the server re-probes the provider in between
  choosing = true;
  $('#settings').classList.add('busy');
  $('#key-status').dataset.state = 'checking';
  $('#key-status-text').textContent = 'Yönetmen değişiyor…';
  sound.click();
  try {
    renderSettings(await sendJson('/api/settings/choice', { provider: settings?.provider || 'gemini', ...change }));
    health();
  } catch (e) {
    toast(e.message, true);
    loadSettings();
  } finally {
    choosing = false;
    $('#settings').classList.remove('busy');
  }
}

$$('#provider button').forEach((b) => b.addEventListener('click', () => {
  if (b.dataset.value !== settings?.provider) choose({ provider: b.dataset.value });
}));
$('#gemini-model').addEventListener('click', (e) => {
  const b = e.target.closest('button');
  if (b && b.dataset.value !== settings?.model) choose({ provider: 'gemini', geminiModel: b.dataset.value });
});

function openSettings() {
  sound.brush();
  $('#settings').hidden = false;
  loadSettings();
  setTimeout(() => $('#key-input').focus(), 300);
}

function closeSettings() {
  $('#settings').hidden = true;
  $('#key-input').value = '';
  $('#key-input').type = 'password';
  $('#key-eye').setAttribute('aria-pressed', 'false');
  $('#key-eye').textContent = 'GÖSTER';
  sound.click();
}

$('#settings-btn').addEventListener('click', openSettings);
$$('#settings [data-close]').forEach((el) => el.addEventListener('click', closeSettings));
document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !$('#settings').hidden) closeSettings(); });

$('#key-eye').addEventListener('click', () => {
  const input = $('#key-input');
  const show = input.type === 'password';
  input.type = show ? 'text' : 'password';
  $('#key-eye').setAttribute('aria-pressed', String(show));
  $('#key-eye').textContent = show ? 'GİZLE' : 'GÖSTER';
  sound.toggle(show);
});

$('#key-input').addEventListener('keydown', (e) => {
  if (e.key === 'Enter') $('#key-save').click();
  else if (e.key.length === 1 && Math.random() < 0.5) sound.key();
});

$('#key-save').addEventListener('click', async () => {
  const key = $('#key-input').value.trim();
  if (!key) { toast('Önce anahtarı yapıştır.', true); return; }
  const btn = $('#key-save');
  btn.disabled = true;
  btn.textContent = 'DENENİYOR…';
  $('#key-status').dataset.state = 'checking';
  $('#key-status-text').textContent = KEY_UI[editing].asking;
  sound.click();
  try {
    const data = await sendJson('/api/settings/key', { provider: editing, key });
    $('#key-input').value = '';
    renderSettings(data);
    toast('Anahtar kaydedildi; yönetmen hazır.');
    sound.success();
    health();
  } catch (e) {
    toast(e.message, true);
    sound.error();
    loadSettings();
  } finally {
    btn.disabled = false;
    btn.textContent = 'KAYDET VE DENE';
  }
});

$('#key-delete').addEventListener('click', async () => {
  const name = editing === 'claude' ? 'Claude' : 'Gemini';
  if (!confirm(`Kayıtlı ${name} anahtarı bu bilgisayardan silinsin mi? Sonra yeniden girmen gerekir.`)) return;
  sound.click();
  try {
    renderSettings(await sendJson(`/api/settings/key?provider=${editing}`, null, 'DELETE'));
    toast('Anahtar silindi.');
    health();
  } catch (e) {
    toast(e.message, true);
  }
});

// the director chip opens the settings too: that is where the key lives
$('#chip-ai').style.cursor = 'pointer';
$('#chip-ai').addEventListener('click', openSettings);
