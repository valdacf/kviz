// End-to-end scenario: one admin browser and three phone browsers play a whole game.
// Usage: node run.mjs   (E2E_SHOTS=<dir> also saves screenshots of every phase, with longer phases)
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, '../..');
const PORT = 5087;
const BASE = `http://localhost:${PORT}`;
const TOKEN = 'e2e';
const SLUG = 'e2e-mini';
const DATA_DIR = join(HERE, 'data/kvizy');
const ARTIFACTS = join(HERE, 'artifacts');
const QUIZ = JSON.parse(readFileSync(join(DATA_DIR, SLUG, 'quiz.json'), 'utf8'));
const CORRECT = QUIZ.questions.map((q) => q.correctIndex);
const WRONG = CORRECT.map((c) => (c + 1) % 4);
const CODE_RE = /^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$/;
const TIMEOUT = 10_000;
const SHOTS = process.env.E2E_SHOTS ? resolve(process.env.E2E_SHOTS) : null;

const tid = (id) => `[data-testid="${id}"]`;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

class Fail extends Error {}
function check(cond, message) {
  if (!cond) throw new Fail(message);
}
function eq(actual, expected, message) {
  check(actual === expected, `${message}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
}

// ---------- server ----------

let server = null;
let serverLog = '';

async function healthy() {
  try {
    return (await fetch(`${BASE}/healthz`)).ok;
  } catch {
    return false;
  }
}

async function startServer() {
  if (await healthy()) throw new Fail(`port ${PORT} is already in use`);
  const env = {
    ...process.env,
    Admin__Token: TOKEN,
    Quiz__DataDir: DATA_DIR,
    Game__QuestionSeconds: SHOTS ? '3' : '1',
    Game__RevealSeconds: SHOTS ? '3' : '1',
    Game__ScoresSeconds: SHOTS ? '4' : '2',
  };
  server = spawn('dotnet', ['run', '--project', 'src/Kviz.Web', '--urls', BASE], {
    cwd: ROOT, env, detached: true, stdio: ['ignore', 'pipe', 'pipe'],
  });
  server.stdout.on('data', (d) => { serverLog += d; });
  server.stderr.on('data', (d) => { serverLog += d; });
  const exited = new Promise((r) => server.once('exit', r));
  const t0 = Date.now();
  while (Date.now() - t0 < 180_000) {
    if (await healthy()) return;
    if (server.exitCode !== null) break;
    await Promise.race([sleep(300), exited]);
  }
  throw new Fail('server did not become healthy');
}

async function stopServer() {
  if (!server || server.exitCode !== null) return;
  const exited = new Promise((r) => server.once('exit', r));
  try { process.kill(-server.pid, 'SIGTERM'); } catch { /* already gone */ }
  const done = await Promise.race([exited.then(() => true), sleep(10_000).then(() => false)]);
  if (!done) try { process.kill(-server.pid, 'SIGKILL'); } catch { /* already gone */ }
}

// ---------- browser pages, WebSocket sniffing, console ----------

const pages = new Map(); // label -> latest page
const states = new Map(); // label -> [{ s, t }]
const consoleErrors = [];
const violations = [];
let stateListeners = [];

// Chromium logs a rejected login (401, or 429 when rate-limited) itself; that response is the contract.
const expectedConsole = (msg) =>
  /^Failed to load resource: .*status of (401|429)/.test(msg.text())
  && new URL(msg.location().url || BASE).pathname === '/api/admin/login';

function onStateFrame(label, s) {
  const t = Date.now();
  if (!states.has(label)) states.set(label, []);
  states.get(label).push({ s, t });
  const where = `${label} seq ${s.seq} phase ${s.phase}`;
  if (s.phase === 'question' && s.question?.answers !== null) violations.push(`${where}: answers sent in question`);
  if (s.phase === 'question' || s.phase === 'answering') {
    if (s.question?.correctIndex !== null) violations.push(`${where}: correctIndex sent before reveal`);
    if (s.question?.answerCounts !== null) violations.push(`${where}: answerCounts sent before reveal`);
    if (s.round !== null) violations.push(`${where}: round sent before reveal`);
  }
  for (const l of stateListeners) l(label, s, t);
}

function sniff(label, page) {
  pages.set(label, page);
  page.setDefaultTimeout(TIMEOUT);
  page.on('websocket', (ws) => {
    ws.on('framereceived', ({ payload }) => {
      const text = typeof payload === 'string' ? payload : payload.toString('utf8');
      for (const part of text.split('\x1e')) {
        if (!part) continue;
        let msg;
        try { msg = JSON.parse(part); } catch { continue; }
        if (msg.type === 1 && msg.target === 'state') onStateFrame(label, msg.arguments[0]);
      }
    });
  });
  page.on('console', (msg) => {
    if (msg.type() !== 'error' || expectedConsole(msg)) return;
    consoleErrors.push(`${label}: console.error: ${msg.text()} (${msg.location().url})`);
  });
  page.on('pageerror', (err) => consoleErrors.push(`${label}: uncaught: ${err.message}`));
  return page;
}

function findState(label, pred) {
  const list = states.get(label) ?? [];
  for (let i = list.length - 1; i >= 0; i--) if (pred(list[i].s)) return list[i];
  return null;
}

// Resolves with { s, t } of the first (already received or future) state matching pred.
function waitState(label, pred, what, timeout = TIMEOUT) {
  const found = (states.get(label) ?? []).find((x) => pred(x.s));
  if (found) return Promise.resolve(found);
  return new Promise((res, rej) => {
    const listener = (l, s, t) => {
      if (l !== label || !pred(s)) return;
      clearTimeout(timer);
      stateListeners = stateListeners.filter((x) => x !== listener);
      res({ s, t });
    };
    const timer = setTimeout(() => {
      stateListeners = stateListeners.filter((x) => x !== listener);
      rej(new Fail(`timeout waiting for ${label} state: ${what}`));
    }, timeout);
    stateListeners.push(listener);
  });
}

const atPhase = (code, phase, qi) => (s) =>
  s.code === code && s.phase === phase && (qi === undefined || s.question?.index === qi);

async function body(page, screen, phase) {
  const sel = `body[data-screen="${screen}"]${phase ? `[data-phase="${phase}"]` : ''}`;
  await page.waitForSelector(sel, { state: 'attached' });
}

const count = (page, id, n) =>
  page.waitForFunction(([sel, k]) => document.querySelectorAll(sel).length === k, [tid(id), n]);

let shotNo = 0;
async function shot(name, labels = ['admin', 'A']) {
  if (!SHOTS) return;
  shotNo++;
  for (const l of labels) {
    const p = pages.get(l);
    if (p && !p.isClosed()) {
      const who = l === 'admin' ? 'admin' : `phone-${l}`;
      await p.screenshot({ path: join(SHOTS, `${String(shotNo).padStart(2, '0')}-${name}-${who}.png`) });
    }
  }
}

async function pollUntil(fn, what, timeout = TIMEOUT) {
  const t0 = Date.now();
  while (Date.now() - t0 < timeout) {
    const v = await fn();
    if (v != null) return v;
    await sleep(50);
  }
  throw new Fail(`timeout: ${what}`);
}

// ---------- player helpers ----------

async function joinAs(page, url, nick) {
  await page.goto(url);
  await body(page, 'join');
  await page.fill(tid('join-nickname'), nick);
  await page.tap(tid('join-submit'));
}

// Taps an answer and returns the client time window in which the server received it.
async function answer(label, code, qi, choice, playerId) {
  const page = pages.get(label);
  await body(page, 'game', 'answering');
  const before = Date.now();
  await page.tap(`${tid('answer-btn')}[data-index="${choice}"]`);
  const got = await waitState('admin', (s) => s.code === code && s.question?.index === qi
    && ['answering', 'reveal'].includes(s.phase) && s.players.find((p) => p.id === playerId)?.answered,
    `${label} answered question ${qi + 1}`);
  return { before, after: got.t };
}

function playerId(label, code) {
  const st = findState(label, (s) => s.code === code && s.me);
  check(st, `${label} has no player state`);
  return st.s.me.id;
}

// ---------- scoring (01-zadani.md §4) ----------

const bonusFor = (streak) => (streak <= 1 ? 0 : streak === 2 ? 50 : 100 * (streak - 2));
const pointsFor = (base, streak) => Math.floor((base * (100 + bonusFor(streak)) + 50) / 100);
function baseFor(elapsed, limit) {
  const e = Math.min(Math.max(elapsed, 0), limit);
  return Math.max(10, Math.round((100 * (limit - e)) / limit));
}

function answeringOf(code, qi) {
  const st = findState('admin', atPhase(code, 'answering', qi));
  check(st, `no answering state for question ${qi + 1}`);
  return st.s;
}
function revealOf(code, qi) {
  const st = findState('admin', atPhase(code, 'reveal', qi));
  check(st, `no reveal state for question ${qi + 1}`);
  return st.s;
}

// The server receive time lies inside the client window [before, after], so base must fit the formula there.
function checkBase(code, qi, r, timing, who) {
  const a = answeringOf(code, qi);
  const limit = a.deadline - a.phaseStartedAt;
  const hi = baseFor(timing.before - a.phaseStartedAt, limit);
  const lo = baseFor(timing.after - a.phaseStartedAt, limit);
  check(r.basePoints >= lo - 1 && r.basePoints <= hi + 1,
    `${who} q${qi + 1}: basePoints ${r.basePoints} outside [${lo}, ${hi}] for the answer time`);
}

function checkRounds(code, questionCount, finalState) {
  const prev = new Map(); // playerId -> { streak, total }
  for (let qi = 0; qi < questionCount; qi++) {
    const rv = revealOf(code, qi);
    eq(rv.question.correctIndex, CORRECT[qi], `reveal q${qi + 1} correctIndex`);
    for (const r of rv.round) {
      const p = prev.get(r.playerId) ?? { streak: 0, total: 0 };
      const who = `${r.playerId} q${qi + 1}`;
      eq(r.correct, r.choice === CORRECT[qi], `${who} correct flag`);
      if (r.correct) {
        eq(r.streak, p.streak + 1, `${who} streak`);
        eq(r.bonusPercent, bonusFor(r.streak), `${who} bonusPercent`);
        check(r.basePoints >= 10 && r.basePoints <= 100, `${who} basePoints ${r.basePoints} out of 10..100`);
        eq(r.points, pointsFor(r.basePoints, r.streak), `${who} points`);
      } else {
        eq(r.basePoints, 0, `${who} basePoints`);
        eq(r.bonusPercent, 0, `${who} bonusPercent`);
        eq(r.points, 0, `${who} points`);
        eq(r.streak, 0, `${who} streak`);
      }
      eq(r.total, p.total + r.points, `${who} total`);
      prev.set(r.playerId, { streak: r.streak, total: r.total });
    }
  }
  for (const p of finalState.players) {
    eq(p.total, prev.get(p.id)?.total ?? 0, `${p.nickname} final total = sum of round points`);
  }
}

// ---------- scenario ----------

async function scenario(browser) {
  const phone = { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true, deviceScaleFactor: 2 };
  const ctxAdmin = await browser.newContext({ viewport: { width: 1920, height: 1080 } });
  const ctxA = await browser.newContext(phone);
  const ctxB = await browser.newContext(phone);
  const ctxC = await browser.newContext(phone);
  const ctxD = await browser.newContext(phone);
  const admin = sniff('admin', await ctxAdmin.newPage());
  let A = sniff('A', await ctxA.newPage());
  const B = sniff('B', await ctxB.newPage());
  const C = sniff('C', await ctxC.newPage());
  const D = sniff('D', await ctxD.newPage());

  // 1. login, dashboard, lobby
  await admin.goto(`${BASE}/admin`);
  await body(admin, 'login');
  await shot('login', ['admin']);
  await admin.fill(tid('login-token'), 'spatny-token');
  await admin.click(tid('login-submit'));
  await admin.waitForSelector(tid('login-error'));
  await shot('login-error', ['admin']);
  await admin.fill(tid('login-token'), TOKEN);
  await admin.click(tid('login-submit'));
  await body(admin, 'dashboard');
  const card = admin.locator(`${tid('quiz-card')}[data-slug="${SLUG}"]`);
  await card.waitFor();
  eq(await card.getAttribute('data-valid'), 'true', 'quiz card valid');
  await shot('dashboard', ['admin']);
  await card.locator(tid('quiz-start')).click();
  await body(admin, 'game', 'lobby');
  const code = (await admin.textContent(tid('lobby-code'))).trim();
  check(CODE_RE.test(code), `lobby code ${code} does not match the alphabet`);
  const url = await admin.getAttribute(tid('lobby-qr'), 'data-url');
  eq(url, `${BASE}/run/${code}`, 'lobby-qr data-url');
  eq(await admin.locator(`${tid('lobby-qr')} svg`).count(), 1, 'lobby QR svg');

  // invalid code
  await D.goto(`${BASE}/run/ZZZZ2222`);
  await body(D, 'invalid');
  await shot('invalid', ['D']);

  // one session at a time: a second admin tab lands in the running session, a second create fails
  const admin2 = sniff('admin2', await ctxAdmin.newPage());
  await admin2.goto(`${BASE}/admin`);
  await body(admin2, 'game', 'lobby');
  await admin2.close();
  const dup = await admin.evaluate(async (token) => {
    const c = new signalR.HubConnectionBuilder().withUrl('/hub').build();
    await c.start();
    const attach = await c.invoke('AdminAttach', token);
    const create = await c.invoke('AdminCreateSession', 'e2e-mini');
    await c.stop();
    return { attach, create };
  }, TOKEN);
  check(dup.attach.ok && !dup.create.ok && dup.create.error === 'session_exists',
    `second session: ${JSON.stringify(dup)}`);

  // 2. players A and B join
  await joinAs(A, url, 'Alenka');
  await body(A, 'game', 'lobby');
  await joinAs(B, url, 'Bohouš');
  await body(B, 'game', 'lobby');
  await count(admin, 'lobby-player', 2);
  eq((await A.textContent(tid('lobby-me'))).trim(), 'Alenka', 'A lobby-me');

  // 3. duplicate nickname, then a free one
  await C.goto(url);
  await body(C, 'join');
  await shot('join', ['C']);
  await C.fill(tid('join-nickname'), '  alenka ');
  await C.tap(tid('join-submit'));
  await C.waitForSelector(tid('join-error'));
  await shot('join-error', ['C']);
  eq(await C.getAttribute('body', 'data-screen'), 'join', 'C stays on join');
  await C.fill(tid('join-nickname'), 'Cyril');
  await C.tap(tid('join-submit'));
  await body(C, 'game', 'lobby');
  await count(admin, 'lobby-player', 3);
  const idA = playerId('A', code);
  const idB = playerId('B', code);
  const idC = playerId('C', code);
  await shot('lobby');

  // 4. media
  eq((await fetch(`${BASE}/media/${SLUG}/quiz.json`)).status, 404, 'quiz.json over HTTP');
  eq((await fetch(`${BASE}/media/${SLUG}/pixel.png`)).status, 200, 'pixel.png over HTTP');

  // 5. question 1: A right at once, B right after ~1.5 s, C wrong -> reveal at once
  await admin.click(tid('lobby-start'));
  await waitState('admin', atPhase(code, 'question', 0), 'question 1');
  if (SHOTS) {
    await Promise.all([body(admin, 'game', 'question'), body(A, 'game', 'question')]);
    await sleep(800);
    await shot('question');
  }
  const ans0 = (await waitState('admin', atPhase(code, 'answering', 0), 'answering 1')).s;
  await body(A, 'game', 'answering');
  await shot('answering');
  const t = {};
  t.A0 = await answer('A', code, 0, CORRECT[0], idA);
  await shot('sent');
  const bDelay = ans0.phaseStartedAt + 1500 - Date.now();
  [t.B0, t.C0] = await Promise.all([
    sleep(Math.max(0, bDelay)).then(() => answer('B', code, 0, CORRECT[0], idB)),
    answer('C', code, 0, WRONG[0], idC),
  ]);
  const rv0 = (await waitState('admin', atPhase(code, 'reveal', 0), 'reveal 1')).s;
  check(rv0.phaseStartedAt < ans0.deadline - 1000,
    `reveal 1 not immediate: started ${ans0.deadline - rv0.phaseStartedAt} ms before the deadline`);
  const correctTiles = await admin.waitForFunction(() => {
    if (document.body.dataset.phase !== 'reveal') return null;
    const tiles = [...document.querySelectorAll('[data-testid="answer-tile"][data-correct="true"]')];
    return tiles.length ? tiles.map((x) => x.dataset.index) : null;
  }).then((h) => h.jsonValue());
  eq(correctTiles.length, 1, 'number of correct tiles');
  eq(correctTiles[0], String(CORRECT[0]), 'correct tile index');
  const readResult = (page) => page.waitForFunction(() => {
    const r = document.querySelector('[data-testid="result"]');
    const p = document.querySelector('[data-testid="result-points"]');
    return r && p ? { correct: r.dataset.correct, points: Number(p.dataset.value) } : null;
  }).then((h) => h.jsonValue());
  const [resA, resB, resC] = await Promise.all([readResult(A), readResult(B), readResult(C)]);
  if (SHOTS) await sleep(1000);
  await shot('reveal', ['admin', 'A', 'C']);
  eq(resA.correct, 'true', 'A result');
  eq(resB.correct, 'true', 'B result');
  eq(resC.correct, 'false', 'C result');
  check(resA.points > resB.points && resB.points > 0 && resC.points === 0,
    `result points A ${resA.points} > B ${resB.points} > C ${resC.points} = 0`);
  const r0 = new Map(rv0.round.map((r) => [r.playerId, r]));
  eq(resA.points, r0.get(idA).points, 'A result-points vs WS');
  eq(resB.points, r0.get(idB).points, 'B result-points vs WS');
  checkBase(code, 0, r0.get(idA), t.A0, 'A');
  checkBase(code, 0, r0.get(idB), t.B0, 'B');

  // 6. scores
  await waitState('admin', atPhase(code, 'scores', 0), 'scores 1');
  const sc = await admin.waitForFunction(() => {
    if (document.body.dataset.phase !== 'scores') return null;
    const round = [...document.querySelectorAll('[data-testid="scores-round-row"]')];
    const total = [...document.querySelectorAll('[data-testid="scores-total-row"]')];
    if (round.length === 0) return null;
    return {
      round: round.map((r) => ({ id: r.dataset.playerId, points: Number(r.dataset.points) })),
      total: total.map((r) => ({ id: r.dataset.playerId, rank: Number(r.dataset.rank),
        slot: Number(r.style.getPropertyValue('--slot')) })),
      fits: document.documentElement.scrollHeight <= window.innerHeight,
    };
  }).then((h) => h.jsonValue());
  const [rankA, totalA] = await A.waitForFunction(() => {
    const r = document.querySelector('[data-testid="rank"]');
    const n = document.querySelector('[data-testid="total"]');
    return r && n && r.dataset.value ? [r.dataset.value, n.dataset.value] : null;
  }).then((h) => h.jsonValue());
  if (SHOTS) await sleep(1800);
  await shot('scores');
  eq(sc.round.length, 3, 'scores-round-row count');
  eq(sc.total.length, 3, 'scores-total-row count');
  const byRank = [...sc.total].sort((a, b) => a.rank - b.rank || a.slot - b.slot).map((r) => r.id);
  eq(byRank.join(), [idA, idB, idC].join(), 'scores-total-row order by rank');
  const bySlot = [...sc.total].sort((a, b) => a.slot - b.slot).map((r) => r.id);
  eq(bySlot.join(), [idA, idB, idC].join(), 'scores-total-row visual order');
  check(sc.fits, 'admin scores screen scrolls');
  for (const r of sc.round) eq(r.points, r0.get(r.id).points, `scores-round-row ${r.id} points`);
  eq(rankA, '1', 'A rank on phone');
  eq(Number(totalA), r0.get(idA).total, 'A total on phone');

  // 7. question 2: A right, B reloads and then answers right, C silent -> reveal on timeout
  const ans1 = (await waitState('admin', atPhase(code, 'answering', 1), 'answering 2')).s;
  t.A1 = await answer('A', code, 1, CORRECT[1], idA);
  const statesBefore = (states.get('B') ?? []).length;
  await B.reload();
  await body(B, 'game', 'answering');
  eq(await B.locator(tid('join-nickname')).count(), 0, 'B join form after reload');
  check((states.get('B') ?? []).length > statesBefore, 'B got no state after reload');
  eq(findState('B', (s) => s.code === code && s.me).s.me.id, idB, 'B identity after reload');
  t.B1 = await answer('B', code, 1, CORRECT[1], idB);
  const rv1 = (await waitState('admin', atPhase(code, 'reveal', 1), 'reveal 2')).s;
  check(rv1.phaseStartedAt >= ans1.deadline - 20,
    `reveal 2 came ${ans1.deadline - rv1.phaseStartedAt} ms before the deadline although C did not answer`);
  const rvA1 = (await waitState('A', atPhase(code, 'reveal', 1), 'A reveal 2')).s;
  const a1 = rvA1.round.find((r) => r.playerId === idA);
  const c1 = rvA1.round.find((r) => r.playerId === idC);
  eq(a1.streak, 2, 'A streak in reveal 2');
  eq(a1.bonusPercent, 50, 'A bonusPercent in reveal 2');
  eq(c1.choice, null, 'C choice in reveal 2');
  eq(c1.points, 0, 'C points in reveal 2');
  checkBase(code, 1, a1, t.A1, 'A');
  checkBase(code, 1, rvA1.round.find((r) => r.playerId === idB), t.B1, 'B');
  const totalABefore = a1.total;

  // 8. question 3: A closes the page, B (wrong) and C (right) answer -> reveal without waiting for A
  const ans2 = (await waitState('admin', atPhase(code, 'answering', 2), 'answering 3')).s;
  await Promise.all([body(A, 'game', 'answering'), body(B, 'game', 'answering'), body(C, 'game', 'answering')]);
  await A.close();
  await waitState('admin', (s) => s.code === code && s.phase === 'answering'
    && s.players.find((p) => p.id === idA)?.connected === false, 'A disconnected');
  t.B2 = await answer('B', code, 2, WRONG[2], idB);
  t.C2 = await answer('C', code, 2, CORRECT[2], idC);
  const rv2 = (await waitState('admin', atPhase(code, 'reveal', 2), 'reveal 3')).s;
  check(rv2.phaseStartedAt < ans2.deadline - 1000,
    `reveal 3 not immediate: started ${ans2.deadline - rv2.phaseStartedAt} ms before the deadline`);
  checkBase(code, 2, rv2.round.find((r) => r.playerId === idC), t.C2, 'C');
  A = sniff('A', await ctxA.newPage());
  const reopenedAt = Date.now();
  await A.goto(url);
  await A.waitForFunction(() => document.body.dataset.screen === 'game'
    && ['reveal', 'scores', 'finished'].includes(document.body.dataset.phase));
  check(findState('A', (s) => s.code === code && s.me)?.t >= reopenedAt, 'A reopened without its identity');
  const phaseMatch = await pollUntil(async () => {
    const [pa, pd] = await Promise.all([A.getAttribute('body', 'data-phase'), admin.getAttribute('body', 'data-phase')]);
    return pa === pd ? pa : null;
  }, 'A phase equals admin phase');
  check(['reveal', 'scores', 'finished'].includes(phaseMatch), `A phase ${phaseMatch}`);
  const totalAfter = await A.waitForFunction(() => document.querySelector('[data-testid="total"]')?.dataset.value || null)
    .then((h) => h.jsonValue());
  eq(Number(totalAfter), totalABefore, 'A total after reopening');

  // 9. finished
  await waitState('admin', atPhase(code, 'finished'), 'finished');
  await body(admin, 'game', 'finished');
  await count(admin, 'final-row', 3);
  eq(await admin.getAttribute(`${tid('final-row')}[data-player-id="${idA}"]`, 'data-rank'), '1', 'A final rank on admin');
  await A.waitForSelector(`${tid('final-rank')}[data-rank="1"]`, { state: 'attached' });
  await Promise.all([body(B, 'game', 'finished'), body(C, 'game', 'finished')]);
  if (SHOTS) {
    await sleep(4000);
    await shot('finished', ['admin', 'A', 'C']);
    await sleep(1000);
  } else {
    await sleep(5000);
  }
  for (const [l, p] of [['admin', admin], ['A', A], ['B', B], ['C', C]]) {
    eq(await p.getAttribute('body', 'data-phase'), 'finished', `${l} phase 5 s after the end`);
  }
  checkRounds(code, QUIZ.questions.length, findState('admin', atPhase(code, 'finished')).s);

  // joining a finished game is refused
  await D.goto(url);
  await body(D, 'join');
  await D.waitForSelector(tid('join-error'));
  check(await D.isDisabled(tid('join-submit')), 'join allowed in a finished game');

  // 10. admin reload keeps the session; home closes it
  await admin.reload();
  await body(admin, 'game', 'finished');
  eq(await admin.locator(tid('login-token')).count(), 0, 'admin login form after reload');
  await admin.click(tid('final-home'));
  await body(admin, 'dashboard');
  await Promise.all([body(A, 'ended'), body(B, 'ended'), body(C, 'ended')]);
  await shot('ended');

  // 11. a new session gets a new code; kick in the lobby; cancel
  await admin.locator(`${tid('quiz-card')}[data-slug="${SLUG}"] ${tid('quiz-start')}`).click();
  await body(admin, 'game', 'lobby');
  const code2 = (await admin.textContent(tid('lobby-code'))).trim();
  check(CODE_RE.test(code2) && code2 !== code, `second code ${code2} (first ${code})`);
  await joinAs(D, `${BASE}/run/${code2}`, 'Dana');
  await body(D, 'game', 'lobby');
  await count(admin, 'lobby-player', 1);
  await admin.locator(`${tid('lobby-player')} ${tid('lobby-kick')}`).click();
  await body(D, 'join');
  await D.waitForSelector(tid('join-error'));
  await shot('kicked', ['D']);
  await count(admin, 'lobby-player', 0);
  await admin.click(tid('lobby-cancel'));
  await body(admin, 'dashboard');

  // 12. late join and "finish now"
  await admin.locator(`${tid('quiz-card')}[data-slug="${SLUG}"] ${tid('quiz-start')}`).click();
  await body(admin, 'game', 'lobby');
  const code3 = (await admin.textContent(tid('lobby-code'))).trim();
  const url3 = `${BASE}/run/${code3}`;
  // D comes through the landing page this time
  await D.goto(BASE);
  await D.fill(tid('landing-code'), code3.toLowerCase());
  await D.tap(tid('landing-submit'));
  await D.waitForURL(url3);
  await body(D, 'join');
  await D.fill(tid('join-nickname'), 'Dana');
  await D.tap(tid('join-submit'));
  await body(D, 'game', 'lobby');
  const idD = playerId('D', code3);
  await count(admin, 'lobby-player', 1);
  await admin.click(tid('lobby-start'));
  await answer('D', code3, 0, CORRECT[0], idD);
  await waitState('admin', atPhase(code3, 'reveal', 0), 'session 3 reveal 1');
  const E = sniff('E', await ctxC.newPage());
  await joinAs(E, url3, 'Emil');
  await body(E, 'game');
  const idE = playerId('E', code3);
  const late = findState('E', (s) => s.code === code3 && s.me).s.players.find((p) => p.id === idE);
  check(late && late.total === 0 && late.streak === 0, `late joiner starts at 0: ${JSON.stringify(late)}`);
  const ans31 = (await waitState('admin', atPhase(code3, 'answering', 1), 'session 3 answering 2')).s;
  await Promise.all([answer('D', code3, 1, CORRECT[1], idD), answer('E', code3, 1, CORRECT[1], idE)]);
  const rv31 = (await waitState('admin', atPhase(code3, 'reveal', 1), 'session 3 reveal 2')).s;
  check(rv31.phaseStartedAt < ans31.deadline - 1000, 'session 3 reveal 2 not immediate');
  eq(rv31.round.find((r) => r.playerId === idE)?.streak, 1, 'late joiner streak');
  eq(rv31.round.find((r) => r.playerId === idD)?.streak, 2, 'D streak');
  // "Dál" cuts the scores short; "Ukončit hru" in the next question does not count it
  const sc31 = (await waitState('admin', atPhase(code3, 'scores', 1), 'session 3 scores 2')).s;
  await admin.click(tid('game-skip'));
  const q32 = (await waitState('admin', atPhase(code3, 'question', 2), 'session 3 question 3')).s;
  check(q32.phaseStartedAt < sc31.deadline - 500, `skip did not cut the scores (${sc31.deadline - q32.phaseStartedAt} ms)`);
  await admin.click(tid('game-finish'));
  await admin.click(tid('game-finish'));
  await body(admin, 'game', 'finished');
  await count(admin, 'final-row', 2);
  const fin3 = findState('admin', atPhase(code3, 'finished')).s;
  for (const [who, id] of [['D', idD], ['E', idE]]) {
    eq(fin3.players.find((p) => p.id === id).total, rv31.round.find((r) => r.playerId === id).total, `${who} final total`);
  }
  // E's phone sleeps while the session closes, then reloads: ended (identity kept), then invalid (identity gone)
  await E.close();
  await admin.click(tid('final-home'));
  await body(admin, 'dashboard');
  await body(D, 'ended');
  const E2 = sniff('E', await ctxC.newPage());
  await E2.goto(url3);
  await body(E2, 'ended');
  await E2.reload();
  await body(E2, 'invalid');

  // wire and console checks
  check(violations.length === 0, `anti-cheat:\n  ${violations.join('\n  ')}`);
  const reveals = [...states.values()].flatMap((list) => list.filter((x) => x.s.phase === 'reveal'));
  check(reveals.some((x) => x.s.question?.correctIndex != null), 'no reveal carried correctIndex');
  for (const l of ['admin', 'A', 'B', 'C']) {
    check((states.get(l) ?? []).some((x) => x.s.phase === 'reveal'), `${l} saw no reveal`);
  }
  const all = [...states.values()].flat();
  const hidden = all.filter((x) => x.s.phase === 'question' || x.s.phase === 'answering').length;
  console.log(`checked ${all.length} state messages on ${states.size} pages (${hidden} in question/answering, ${reveals.length} reveal)`);
  check(consoleErrors.length === 0, `console:\n  ${consoleErrors.join('\n  ')}`);
}

async function saveArtifacts() {
  mkdirSync(ARTIFACTS, { recursive: true });
  for (const [label, page] of pages) {
    if (page.isClosed()) continue;
    await page.screenshot({ path: join(ARTIFACTS, `${label}.png`) }).catch(() => {});
  }
  writeFileSync(join(ARTIFACTS, 'server.log'), serverLog);
  const dump = Object.fromEntries([...states].map(([l, list]) => [l, list.map((x) => ({ t: x.t, ...x.s }))]));
  writeFileSync(join(ARTIFACTS, 'states.json'), JSON.stringify(dump, null, 1));
}

let browser = null;
let exitCode = 0;
const onSignal = async () => {
  await browser?.close().catch(() => {});
  await stopServer();
  process.exit(130);
};
process.on('SIGINT', onSignal);
process.on('SIGTERM', onSignal);

try {
  if (SHOTS) mkdirSync(SHOTS, { recursive: true });
  await startServer();
  browser = await chromium.launch();
  await scenario(browser);
  console.log('E2E OK');
} catch (err) {
  exitCode = 1;
  console.error(`E2E FAILED: ${err instanceof Fail ? err.message : err.stack}`);
  if (consoleErrors.length) console.error(`console errors:\n  ${consoleErrors.join('\n  ')}`);
  await saveArtifacts().catch((e) => console.error('artifacts failed', e));
  console.error(`artifacts: ${ARTIFACTS}`);
} finally {
  await browser?.close().catch(() => {});
  await stopServer();
}
process.exit(exitCode);
