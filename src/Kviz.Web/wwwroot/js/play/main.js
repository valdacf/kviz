// Player app: identity + connection flow, state -> screen rendering (03-architektura.md §6.4, §10.2).
import { createHub } from '/js/shared/hub.js';
import { el, formatPoints, avatarEl } from '/js/shared/ui.js';
import * as S from './screens.js';
import { quizLanguages, langLabel } from '/js/shared/lang.js';
import { T, setUiLang, uiLang } from './texts.js';

const CODE = decodeURIComponent(location.pathname.split('/').filter(Boolean).pop() ?? '').trim().toUpperCase();
const PLAYER_KEY = 'kviz.player';
const NICK_KEY = 'kviz.nickname';
const LANG_KEY = 'kviz.lang';

const body = document.body;
const screenEl = document.getElementById('screen');
const topbarEl = document.getElementById('topbar');
const bannerEl = document.getElementById('conn-banner');

let memIdentity = null; // fallback when storage is blocked or full
function loadIdentity() {
  try {
    const v = JSON.parse(localStorage.getItem(PLAYER_KEY));
    if (v && v.playerId && v.secret) return v;
  } catch { /* fall back to memory */ }
  return memIdentity;
}
function saveIdentity(v) {
  memIdentity = v;
  try { localStorage.setItem(PLAYER_KEY, JSON.stringify(v)); localStorage.setItem(NICK_KEY, v.nickname); } catch { /* storage blocked */ }
}
function clearIdentity() {
  memIdentity = null;
  try { localStorage.removeItem(PLAYER_KEY); } catch { /* storage blocked */ }
}
function lastNickname() {
  try { return localStorage.getItem(NICK_KEY) ?? ''; } catch { return ''; }
}

// ---- language: client-side only, the server sends every quiz language ----
let chosenLang = (() => { try { return localStorage.getItem(LANG_KEY); } catch { return null; } })();
const langSwitchEl = el('div', { class: 'lang-switch', dataset: { testid: 'lang-switch' } });

// Quiz languages: from the state once joined, from PlayerPeek on the join screen.
let peekLanguages = null;
const knownLanguages = () => (lastState?.me ? quizLanguages(lastState) : peekLanguages ?? ['cs']);

function currentLang() {
  const langs = knownLanguages();
  if (chosenLang && langs.includes(chosenLang)) return chosenLang;
  const browser = (navigator.language ?? '').slice(0, 2).toLowerCase();
  return langs.includes(browser) ? browser : langs[0];
}

function setLang(lang) {
  chosenLang = lang;
  try { localStorage.setItem(LANG_KEY, lang); } catch { /* storage blocked */ }
  if (lastState?.me) render();
  else if (screenKey?.startsWith('join')) showJoin();
}

// The screen key carries the UI language, so a switch rebuilds the screen in the new language.
function applyUiLang() {
  const lang = setUiLang(currentLang());
  document.documentElement.lang = lang;
  document.querySelector('.rotate-overlay .sticker').textContent = T().rotate;
  return lang;
}

// Bilingual quizzes only: inside the topbar during the game, floating on the join screen and in the lobby.
function placeLangSwitch() {
  const langs = knownLanguages();
  const lang = currentLang();
  if (langs.length < 2) { langSwitchEl.remove(); return; }
  if (langSwitchEl.dataset.langs !== langs.join(',')) {
    langSwitchEl.dataset.langs = langs.join(',');
    langSwitchEl.replaceChildren(...langs.map((l) => el('button', {
      text: langLabel(l), dataset: { lang: l }, attrs: { type: 'button' }, on: { click: () => setLang(l) },
    })));
  }
  for (const b of langSwitchEl.children) b.classList.toggle('is-on', b.dataset.lang === lang);
  if (topbarEl.hidden) {
    langSwitchEl.classList.add('lang-switch--float');
    if (langSwitchEl.parentElement !== body) body.append(langSwitchEl);
  } else {
    langSwitchEl.classList.remove('lang-switch--float');
    const pts = topbarEl.querySelector('.pts');
    if (langSwitchEl.nextSibling !== pts) topbarEl.insertBefore(langSwitchEl, pts);
  }
}

// ---- shell state ----
const ui = { quizTitle: null, joinError: '', joinDisabled: false, joining: false };
let lastState = null;
let hadPlayer = false;
let pending = null;            // { qi, choice } – local choice until PlayerAnswer returns
let streakBefore = 0;
const sentMessages = new Map(); // question index -> index into T().sent, chosen once
let screenKey = null;
let current = null;

function mount(baseKey, build) {
  const key = `${baseKey}@${applyUiLang()}`;
  if (screenKey !== key) {
    S.clearTickers();
    screenKey = key;
    screenEl.replaceChildren();
    current = build();
    screenEl.append(current.root);
  }
  return current;
}

function setScreen(name, phase = '') {
  langSwitchEl.remove();
  body.dataset.screen = name;
  body.dataset.phase = phase;
  body.classList.toggle('is-bad', false);
  topbarEl.hidden = true;
  body.classList.toggle('has-topbar', false);
}

// ---- non-game screens ----
function showJoin() {
  setScreen('join');
  const typed = screenEl.querySelector('[data-testid="join-nickname"]')?.value;
  const scr = mount('join', () => S.buildJoin({ nickname: typed ?? lastNickname(), onJoin: join }));
  scr.update(null, { ...ui, joinError: joinErrorText(ui.joinError) });
  placeLangSwitch();
}
function joinErrorText(code) {
  if (!code) return '';
  if (code === 'kicked') return T().kicked;
  if (code === 'conn_lost') return T().connLost;
  return T().joinErrors[code] ?? T().joinFailed;
}
function showInvalid() {
  releaseWakeLock();
  setScreen('invalid');
  mount('invalid', S.buildInvalid);
}
function showEnded() {
  releaseWakeLock();
  clearIdentity();
  hadPlayer = false;
  pending = null;
  setScreen('ended', 'none');
  mount('ended', S.buildEnded);
}

// ---- connection flow ----
async function attach(invoke) {
  if (screenKey === 'ended') return;
  const id = loadIdentity();
  if (id && id.code === CODE) {
    const r = await invoke('PlayerAttach', CODE, id.playerId, id.secret);
    if (r.ok) return;
    // A stored identity for this code means we played here, so the session was closed (e.g. while the phone slept).
    if (r.error === 'bad_code') { showEnded(); return; }
    if (r.error !== 'unknown_player') return;
    clearIdentity();
    hadPlayer = false;
    lastState = null;
    pending = null;
  }
  const p = await invoke('PlayerPeek', CODE);
  if (p.ok) {
    ui.quizTitle = p.quizTitle;
    peekLanguages = p.languages ?? null;
    ui.joinDisabled = false;
  } else if (p.error === 'bad_code') {
    showInvalid();
    return;
  } else if (p.error === 'game_over') {
    ui.joinError = 'game_over';
    ui.joinDisabled = true;
  }
  if (!hadPlayer) showJoin();
}

async function join(nickname) {
  if (ui.joining) return;
  ui.joining = true;
  ui.joinError = '';
  document.activeElement?.blur();
  showJoin();
  let r;
  try {
    r = await hub.invoke('PlayerJoin', CODE, nickname);
  } catch {
    ui.joining = false;
    ui.joinError = 'conn_lost';
    showJoin();
    return;
  }
  ui.joining = false;
  if (r.ok) {
    saveIdentity({ code: CODE, playerId: r.playerId, secret: r.secret, nickname: nickname.trim() });
    ui.joinError = '';
    return; // the state message switches to the game screen
  }
  if (r.error === 'bad_code') { showInvalid(); return; }
  if (r.error === 'game_over') ui.joinDisabled = true;
  ui.joinError = r.error ?? 'failed';
  showJoin();
}

function onKicked() {
  clearIdentity();
  hadPlayer = false;
  lastState = null;
  pending = null;
  ui.joinError = 'kicked';
  ui.joinDisabled = false;
  showJoin();
  hub.reattach().catch(() => {}); // refreshes the quiz title through PlayerPeek
}

function onState(state) {
  lastState = state;
  render();
}

// ---- connection banner ----
let bannerLost = false;
let bannerTimer = 0;
let connectingTimer = 0;
function showBanner(text, lost) {
  clearTimeout(bannerTimer);
  bannerEl.textContent = text;
  bannerEl.classList.toggle('is-ok', !lost);
  bannerEl.hidden = false;
}
function onStatus(status) {
  clearTimeout(connectingTimer);
  if (status === 'reconnecting') {
    bannerLost = true;
    showBanner(T().searching, true);
  } else if (status === 'connecting') {
    connectingTimer = setTimeout(() => { bannerLost = true; showBanner(T().searching, true); }, 3000);
  } else if (status === 'connected' && bannerLost) {
    bannerLost = false;
    showBanner(T().back, false);
    bannerTimer = setTimeout(() => { bannerEl.hidden = true; }, 1000);
  }
}

// ---- answering ----
function effectiveChoice(state) {
  if (state.me.choice != null) return state.me.choice;
  if (pending && pending.qi === state.question?.index) return pending.choice;
  return null;
}

function answer(choice) {
  const s = lastState;
  if (!s || s.phase !== 'answering' || !s.me || !s.question) return;
  const qi = s.question.index;
  if (effectiveChoice(s) != null) return;
  const mine = { qi, choice };
  pending = mine;
  if (!sentMessages.has(qi)) sentMessages.set(qi, Math.floor(Math.random() * T().sent.length));
  navigator.vibrate?.(30);
  render();
  const unlock = () => { if (pending === mine) { pending = null; render(); } };
  hub.invoke('PlayerAnswer', qi, choice).then((r) => {
    if (!r.ok && r.error !== 'already_answered') unlock();
  }, unlock);
}

function saveStreak(qi, v) {
  try { sessionStorage.setItem(`kviz.streak.${CODE}.${qi}`, String(v)); } catch { /* storage blocked */ }
}
function loadStreak(qi) {
  try {
    const v = sessionStorage.getItem(`kviz.streak.${CODE}.${qi}`);
    return v == null ? null : Number(v);
  } catch { return null; }
}

// ---- rendering ----
function updateTopbar(state, mine) {
  const first = topbarEl.hidden || !topbarEl.firstChild;
  topbarEl.hidden = false;
  body.classList.add('has-topbar');
  if (first || topbarEl.dataset.avatar !== String(state.me.avatar) || topbarEl.dataset.nick !== state.me.nickname) {
    topbarEl.dataset.avatar = state.me.avatar;
    topbarEl.dataset.nick = state.me.nickname;
    topbarEl.replaceChildren(
      el('span', { class: 'who' }, avatarEl({ avatar: state.me.avatar }), el('span', { class: 'who-nick', text: state.me.nickname })),
      el('span', { class: 'pts tabular', dataset: { testid: 'topbar-total' } }));
  }
  topbarEl.querySelector('.pts').textContent = `${formatPoints(mine?.total ?? 0)} ${T().pointsShort}`;
}

function render() {
  const s = lastState;
  if (!s) return;
  if (!s.me) {
    langSwitchEl.remove();
    if (s.phase === 'none' && hadPlayer) showEnded();
    return;
  }
  applyUiLang();
  const lang = currentLang();
  hadPlayer = true;
  requestWakeLock();
  if (pending && (s.phase !== 'answering' || s.question?.index !== pending.qi)) pending = null;

  body.dataset.screen = 'game';
  body.dataset.phase = s.phase;
  const mine = s.players.find((p) => p.id === s.me.id) ?? null;
  const qkey = s.question ? `${s.phase}:${s.question.index}` : s.phase;
  let bad = false;

  if (s.phase === 'lobby') {
    topbarEl.hidden = true;
    body.classList.remove('has-topbar');
    mount('lobby', S.buildLobby).update(s);
  } else {
    updateTopbar(s, mine);
    if (s.phase === 'question') {
      streakBefore = mine?.streak ?? 0;
      saveStreak(s.question.index, streakBefore);
      mount(qkey, S.buildQuestion).update(s, { lang });
    } else if (s.phase === 'answering') {
      streakBefore = mine?.streak ?? 0;
      saveStreak(s.question.index, streakBefore);
      const scr = mount(qkey, () => S.buildAnswering({ onAnswer: answer }));
      const choice = effectiveChoice(s);
      scr.update(s, { lang, choice, sentMessage: choice != null ? T().sent[sentMessages.get(s.question.index) ?? 0] : null });
    } else if (s.phase === 'reveal') {
      bad = mount(qkey, () => S.buildResult({ state: s, lang, streakBefore: loadStreak(s.question.index) ?? streakBefore })).bad;
    } else if (s.phase === 'scores') {
      mount(qkey, S.buildScores).update(s);
    } else if (s.phase === 'finished') {
      mount(qkey, () => S.buildFinal({ state: s }));
    }
  }
  body.classList.toggle('is-bad', bad);
  placeLangSwitch();
}

// ---- wake lock ----
let wakeLock = null;
let wakeRequesting = false;
async function requestWakeLock() {
  if (wakeLock || wakeRequesting || document.visibilityState !== 'visible' || !navigator.wakeLock) return;
  wakeRequesting = true;
  try {
    const lock = await navigator.wakeLock.request('screen');
    lock.addEventListener('release', () => { if (wakeLock === lock) wakeLock = null; });
    wakeLock = lock;
    if (!hadPlayer) releaseWakeLock();
  } catch { wakeLock = null; }
  wakeRequesting = false;
}
function releaseWakeLock() {
  wakeLock?.release().catch(() => {});
  wakeLock = null;
}
document.addEventListener('visibilitychange', () => {
  if (document.visibilityState === 'visible' && hadPlayer) requestWakeLock();
});

// ---- start ----
setScreen('');
mount('loading', S.buildLoading);
const hub = createHub({ attach, onState, onStatus, onKicked });
hub.start();
