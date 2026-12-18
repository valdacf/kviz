// Admin / TV app entry (03-architektura.md §10.2, 02-design.md §4).
import { createHub } from '../shared/hub.js';
import { el } from '../shared/ui.js';
import * as sound from './sound.js';
import { createBar } from './bar.js';
import { qIndex, errorText } from './util.js';
import { createLogin } from './screens/login.js';
import { createDashboard } from './screens/dashboard.js';
import { createLobby } from './screens/lobby.js';
import { createRound } from './screens/round.js';
import { createScores } from './screens/scores.js';
import { createFinal } from './screens/final.js';

const TOKEN_KEY = 'kviz.adminToken';
const SKIP_PHASES = ['question', 'answering', 'reveal', 'scores'];
const SKIP_MAX_MS = 700;
const SKIP_MIN_MS = 350;
const IDLE_MS = 3000;

const app = document.getElementById('app');
const banner = document.getElementById('conn-banner');
const toasts = document.getElementById('toasts');

let token = localStorage.getItem(TOKEN_KEY);
let lastState = null;
let view = null; // { key, screen, phase, q }
let stageEl = null;
let stageBody = null;
let bar = null;
let skipLock = null;

// ---------- helpers ----------

function toast(text) {
  const t = el('div', { class: 'toast', text });
  toasts.append(t);
  setTimeout(() => t.classList.add('is-out'), 3200);
  setTimeout(() => t.remove(), 3600);
}

function setBody(screen, phase) {
  document.body.dataset.screen = screen;
  document.body.dataset.phase = phase ?? '';
}

function clearView() {
  view?.screen?.destroy?.();
  view = null;
  stageEl = null;
  stageBody = null;
  bar?.destroy();
  bar = null;
}

// Hub calls never throw: a rejected invoke (e.g. during reconnect) counts as a failed result.
async function invoke(method, ...args) {
  let res;
  try {
    res = await hub.invoke(method, ...args);
  } catch (err) {
    console.warn(`[admin] ${method} failed`, err);
    res = { ok: false, error: 'offline' };
  }
  if (!res?.ok) {
    if (res?.error === 'unauthorized') logout(errorText('unauthorized'));
    else toast(errorText(res?.error));
  }
  return res ?? { ok: false, error: 'offline' };
}

// ---------- auth ----------

function logout(error) {
  token = null;
  localStorage.removeItem(TOKEN_KEY);
  showLogin(error);
}

async function login(value) {
  sound.unlock();
  let res;
  try {
    res = await fetch('/api/admin/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ token: value }),
    });
  } catch {
    return 'Server neodpovídá. Zkus to znovu.';
  }
  if (res.status === 401) return 'Špatný token. Zkus to bez piva.';
  if (res.status === 429) return 'Moc pokusů. Počkej minutu a zkus to znovu.';
  if (res.status === 413) return 'Token je moc dlouhý.';
  if (!res.ok) return `Server vrátil chybu ${res.status}.`;
  token = value;
  localStorage.setItem(TOKEN_KEY, value);
  showWaiting();
  await hub.reattach();
  return true;
}

async function fetchQuizzes() {
  try {
    const res = await fetch('/api/quizzes', { headers: { Authorization: `Bearer ${token}` } });
    if (res.status === 401) {
      logout('Špatný token. Zkus to bez piva.');
      return null;
    }
    if (!res.ok) throw new Error(String(res.status));
    return (await res.json()).quizzes ?? [];
  } catch {
    toast('Kvízy se nepodařilo načíst. Obnov stránku.');
    return null;
  }
}

// ---------- screens ----------

function mountPage(key, screen, screenName, phase) {
  clearView();
  app.replaceChildren(screen.el);
  view = { key, screen };
  setBody(screenName, phase);
}

function showLogin(error) {
  mountPage('login', createLogin({ error, onLogin: login }), 'login', '');
}

function showWaiting() {
  mountPage('waiting', { el: el('main', { class: 'waiting', text: 'Připojuju se…' }) }, '', '');
}

function ensureStage() {
  if (stageEl) return;
  clearView();
  bar = createBar({
    onCancel: () => invoke('AdminCloseSession'),
    onSkip: requestSkip,
    onFinish: () => invoke('AdminFinishNow'),
    onFullscreen: toggleFullscreen,
  });
  stageBody = el('div', { class: 'stage__body' });
  stageEl = el('div', { class: 'stage' }, bar.el, stageBody);
  app.replaceChildren(el('div', { class: 'tv' }, stageEl));
}

function createGameScreen(state) {
  switch (state.phase) {
    case 'lobby': return createLobby(state, { invoke });
    case 'question':
    case 'answering':
    case 'reveal': return createRound(state);
    case 'scores': return createScores(state);
    case 'finished': return createFinal(state, { onHome: () => invoke('AdminCloseSession') });
    default: return { el: el('div'), update() {} };
  }
}

function render(state) {
  if (state.phase === 'none') {
    if (view?.key !== 'dashboard') {
      mountPage('dashboard', createDashboard({ fetchQuizzes, onStart: (slug) => invoke('AdminCreateSession', slug), onLogout: () => logout() }), 'dashboard', 'none');
    }
    setBody('dashboard', 'none');
    return;
  }

  ensureStage();
  const key = `${state.phase}:${qIndex(state)}`;
  bar.update(state);
  if (view?.key !== key) {
    view?.screen?.destroy?.();
    const screen = createGameScreen(state);
    stageBody.replaceChildren(screen.el);
    view = { key, screen };
  } else {
    view.screen.update?.(state);
  }
  stageEl.dataset.phase = state.phase;
  setBody('game', state.phase);
}

function onState(state) {
  if (!token) return;
  lastState = state;
  render(state);
}

// ---------- skip debounce (03 §10.2) ----------

function canSkip() {
  if (!skipLock) return true;
  const age = performance.now() - skipLock.t0;
  if (age >= SKIP_MAX_MS) return true;
  const changed = lastState && (lastState.phase !== skipLock.phase || qIndex(lastState) !== skipLock.q);
  return changed && age >= SKIP_MIN_MS;
}

function requestSkip() {
  if (!lastState || !SKIP_PHASES.includes(lastState.phase) || !canSkip()) return;
  skipLock = { t0: performance.now(), phase: lastState.phase, q: qIndex(lastState) };
  invoke('AdminSkip');
}

// ---------- chrome: fullscreen, keys, idle, banner ----------

function toggleFullscreen() {
  if (document.fullscreenElement) document.exitFullscreen?.().catch(() => {});
  else document.documentElement.requestFullscreen?.().catch(() => {});
}

function inField(e) {
  const t = e.target;
  return t instanceof HTMLInputElement || t instanceof HTMLTextAreaElement;
}

document.addEventListener('keydown', (e) => {
  sound.unlock();
  if (inField(e) || e.ctrlKey || e.metaKey || e.altKey) return;
  if (e.code === 'Space') {
    if (document.body.dataset.screen !== 'game') return;
    e.preventDefault();
    if (!e.repeat) requestSkip();
  } else if (e.code === 'KeyF' && !e.repeat) {
    toggleFullscreen();
  } else if (e.code === 'KeyM' && !e.repeat) {
    sound.unlock();
    sound.toggleMute();
  }
});
// A focused button would also fire a click on Space keyup.
document.addEventListener('keyup', (e) => {
  if (e.code === 'Space' && document.body.dataset.screen === 'game' && !inField(e)) e.preventDefault();
});

document.addEventListener('pointerdown', () => sound.unlock(), { capture: true });

let idleTimer = null;
function wake() {
  document.body.classList.remove('is-idle');
  clearTimeout(idleTimer);
  idleTimer = setTimeout(() => document.body.classList.add('is-idle'), IDLE_MS);
}
document.addEventListener('mousemove', wake);
document.addEventListener('pointerdown', wake);
wake();

function onStatus(status) {
  banner.hidden = status !== 'reconnecting';
}

function frame() {
  if (lastState && view?.screen?.tick && document.body.dataset.screen === 'game') view.screen.tick(lastState);
  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);

// ---------- start ----------

const hub = createHub({
  attach: async (call) => {
    if (!token) return;
    let res;
    try {
      res = await call('AdminAttach', token);
    } catch (err) {
      console.warn('[admin] AdminAttach failed', err);
      return;
    }
    if (!res?.ok && res?.error === 'unauthorized') logout('Špatný token. Zkus to bez piva.');
  },
  onState,
  onStatus,
});

if (token) {
  showWaiting();
  hub.start();
} else {
  showLogin();
}
