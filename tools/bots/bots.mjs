#!/usr/bin/env node
// Simulated quiz host and players that talk to the real hub (docs/03-architektura.md §6).
import { parseArgs } from 'node:util';
import * as signalR from '@microsoft/signalr';

const HELP = `Kvíz – boti pro ruční testování

Použití:
  node bots.mjs host    --url URL --token TOKEN --quiz SLUG [--wait-players N] [--start-after-ms M] [--no-start]
  node bots.mjs players --url URL --code KÓD [--count N] [--names A,B,C] [--min-ms 500] [--max-ms 4000]
  node bots.mjs close   --url URL --token TOKEN

host     Připojí se jako admin, zavře starou session, založí novou z kvízu SLUG,
         vypíše CODE=<kód> a URL=<adresa pro hráče>. Počká na N hráčů (default 1),
         po M ms (default 0) spustí hru a běží do konce; pak vypíše pořadí.
         S --no-start jen založí session a drží ji (Ctrl+C ukončí bota, session zůstane).
players  N hráčů (default 3) se připojí ke hře KÓD. Na každou otázku odpoví náhodnou
         volbou po náhodné prodlevě mezi --min-ms a --max-ms. Končí s koncem hry.
close    Zavře běžící session (AdminCloseSession).

Společné: --url (default http://localhost:5080), --help.`;

const DEFAULT_NAMES = ['Pepa', 'Jana', 'Kuba', 'Bára', 'Ota', 'Eva', 'Láďa', 'Iva'];
// Beyond the first eight: mixed lengths, so crowded screens get tested with long nicknames too.
const MORE_NAMES = ['Zdeněk', 'Maruška', 'Honza', 'Kristýna', 'Vojta', 'Šárka', 'Bohouš', 'Lenka',
  'Tonda', 'Magdaléna', 'Radek', 'Dáša', 'Míra', 'Petronela', 'Ivoš', 'Klára', 'Jirka', 'Hanička',
  'Standa', 'Zuzana', 'Luboš', 'Věra', 'Franta', 'Alžběta'];

function fail(message) {
  console.error(message);
  process.exit(1);
}

function parse() {
  let parsed;
  try {
    parsed = parseArgs({
      allowPositionals: true,
      options: {
        url: { type: 'string', default: 'http://localhost:5080' },
        token: { type: 'string' },
        quiz: { type: 'string' },
        code: { type: 'string' },
        count: { type: 'string', default: '3' },
        names: { type: 'string' },
        'wait-players': { type: 'string', default: '1' },
        'start-after-ms': { type: 'string', default: '0' },
        'no-start': { type: 'boolean', default: false },
        'min-ms': { type: 'string', default: '500' },
        'max-ms': { type: 'string', default: '4000' },
        help: { type: 'boolean', short: 'h', default: false },
      },
    });
  } catch (err) {
    fail(`${err.message}\n\n${HELP}`);
  }
  return { command: parsed.positionals[0], opts: parsed.values };
}

function int(opts, name) {
  const value = Number(opts[name]);
  if (!Number.isInteger(value) || value < 0) fail(`--${name} musí být nezáporné celé číslo.`);
  return value;
}

function required(opts, name) {
  if (!opts[name]) fail(`Chybí --${name}.\n\n${HELP}`);
  return opts[name];
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const randomInt = (min, max) => min + Math.floor(Math.random() * (max - min + 1));
const time = () => new Date().toISOString().slice(11, 23);

// One hub connection that drops stale snapshots (seq) and re-attaches after every reconnect.
async function connect(url, label, attach, onState) {
  const conn = new signalR.HubConnectionBuilder()
    .withUrl(new URL('/hub', url).href)
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => [0, 500, 1000, 2000][ctx.previousRetryCount] ?? 3000 })
    .configureLogging(signalR.LogLevel.Error)
    .build();
  let lastSeq = -1;
  conn.on('state', (state) => {
    if (state.seq <= lastSeq) return;
    lastSeq = state.seq;
    onState(state);
  });
  conn.onreconnecting(() => console.log(`${time()} [${label}] spojení spadlo, připojuji znovu…`));
  conn.onreconnected(async () => {
    lastSeq = -1;
    console.log(`${time()} [${label}] znovu připojeno`);
    try {
      await attach(conn);
    } catch (err) {
      console.error(`${time()} [${label}] attach po reconnectu selhal: ${err.message}`);
    }
  });
  try {
    await conn.start();
  } catch (err) {
    fail(`[${label}] nejde se připojit k ${url}: ${err.message}`);
  }
  return conn;
}

function describe(state) {
  if (!state.question) return state.phase;
  return `${state.phase} ${state.question.index + 1}/${state.quiz.questionCount}`;
}

async function adminAttach(conn, token) {
  const result = await conn.invoke('AdminAttach', token);
  if (!result.ok) fail(`AdminAttach: ${result.error} (špatný --token?)`);
}

async function host(opts) {
  const token = required(opts, 'token');
  const slug = required(opts, 'quiz');
  const waitPlayers = Math.max(1, int(opts, 'wait-players'));
  const startAfterMs = int(opts, 'start-after-ms');
  const noStart = opts['no-start'];

  let session = null; // code of the session this bot created
  let expectCode = false;
  let gotCode;
  const codeKnown = new Promise((resolve) => (gotCode = resolve));
  let lastPhase = null;
  let startRequested = false;
  let done;
  const finished = new Promise((resolve) => (done = resolve));

  const conn = await connect(opts.url, 'host', (c) => adminAttach(c, token), (state) => {
    if (!session && expectCode && state.code) {
      session = state.code;
      gotCode(state.code);
    }
    if (!session) return;
    const label = describe(state);
    if (label !== lastPhase) {
      lastPhase = label;
      console.log(`${time()} [host] ${label}` + (state.phase === 'lobby' ? ` (hráči: ${state.players.length})` : ''));
    }
    if (state.phase === 'lobby' && !noStart && !startRequested && state.players.length >= waitPlayers) {
      startRequested = true;
      start(conn, startAfterMs);
    }
    if (state.phase === 'finished') done(state);
    if (state.phase === 'none') fail(`${time()} [host] session byla zavřena zvenku.`);
  });

  await adminAttach(conn, token);
  const closed = await conn.invoke('AdminCloseSession');
  if (closed.ok) console.log(`${time()} [host] stará session zavřena`);

  // The old session is gone, so the first snapshot with a code belongs to the new one.
  expectCode = true;
  const created = await conn.invoke('AdminCreateSession', slug);
  if (!created.ok) fail(`AdminCreateSession: ${created.error}`);
  const code = await codeKnown;
  console.log(`CODE=${code}`);
  console.log(`URL=${new URL(`/run/${code}`, opts.url).href}`);
  console.log(noStart
    ? `${time()} [host] session drží (--no-start), Ctrl+C ukončí bota`
    : `${time()} [host] čekám na ${waitPlayers} hráč(e)`);

  if (noStart) {
    process.on('SIGINT', () => conn.stop().finally(() => process.exit(0)));
    return;
  }

  const final = await finished;
  console.log('POŘADÍ');
  for (const p of [...final.players].sort((a, b) => a.rank - b.rank || b.total - a.total)) {
    console.log(`${String(p.rank).padStart(2)}. ${p.nickname.padEnd(16)} ${String(p.total).padStart(6)} b  ` +
      `správně ${p.correctCount}, nejdelší série ${p.bestStreak}`);
  }
  await conn.stop();
  process.exit(0);
}

async function start(conn, delayMs) {
  if (delayMs) await sleep(delayMs);
  const result = await conn.invoke('AdminStart');
  if (!result.ok) fail(`AdminStart: ${result.error}`);
  console.log(`${time()} [host] hra spuštěna`);
}

async function players(opts) {
  const code = required(opts, 'code').trim().toUpperCase();
  const count = int(opts, 'count');
  const minMs = int(opts, 'min-ms');
  const maxMs = int(opts, 'max-ms');
  if (maxMs < minMs) fail('--max-ms musí být >= --min-ms.');
  const names = opts.names ? opts.names.split(',').map((n) => n.trim()).filter(Boolean) : [];
  if (count < 1 || count > 64) fail('--count musí být 1 až 64.');
  const pool = [...DEFAULT_NAMES, ...MORE_NAMES];
  while (names.length < count) {
    const i = names.length;
    names.push(i < pool.length ? pool[i] : `${pool[i % pool.length]} ${Math.floor(i / pool.length) + 1}`);
  }

  const results = await Promise.all(names.slice(0, count).map((name) => player(opts.url, code, name, minMs, maxMs)));
  process.exit(results.every(Boolean) ? 0 : 1);
}

// Resolves true when the game ends normally, false on any failure.
function player(url, code, name, minMs, maxMs) {
  return new Promise(async (resolve) => {
    let identity = null;
    let answeredIndex = -1;
    let lastLabel = null;
    let conn;
    const log = (msg) => console.log(`${time()} [${name}] ${msg}`);
    const finish = (ok) => {
      conn?.stop().catch(() => {});
      resolve(ok);
    };

    const attach = async (c) => {
      if (!identity) return;
      const result = await c.invoke('PlayerAttach', code, identity.playerId, identity.secret);
      if (!result.ok) {
        log(`PlayerAttach: ${result.error}`);
        finish(false);
      }
    };

    conn = await connect(url, name, attach, (state) => {
      const label = describe(state);
      if (label !== lastLabel) {
        lastLabel = label;
        log(label);
      }
      if (state.phase === 'answering' && state.question.index !== answeredIndex) {
        const index = state.question.index;
        answeredIndex = index;
        answer(index);
      }
      if (state.phase === 'reveal' && state.round) {
        const mine = state.round.find((r) => r.playerId === identity?.playerId);
        if (mine) {
          const verdict = mine.choice == null ? 'neodpověděl' : mine.correct ? 'správně' : 'špatně';
          log(`${verdict}, +${mine.points} b (základ ${mine.basePoints}, bonus ${mine.bonus}), celkem ${mine.total}, ${mine.rank}. místo`);
        }
      }
      if (state.phase === 'finished') {
        const me = state.players.find((p) => p.id === identity?.playerId);
        log(`konec: ${me?.rank}. místo, ${me?.total} b`);
        finish(true);
      }
      if (state.phase === 'none' && identity) {
        log('session zavřena');
        finish(true);
      }
    });
    conn.on('kicked', () => {
      log('vyhozen adminem');
      finish(false);
    });

    async function answer(index) {
      await sleep(randomInt(minMs, maxMs));
      const choice = randomInt(0, 3);
      try {
        const result = await conn.invoke('PlayerAnswer', index, choice);
        log(`odpověď ${choice + 1} na otázku ${index + 1}: ${result.ok ? 'ok' : result.error}`);
      } catch (err) {
        log(`odpověď selhala: ${err.message}`);
      }
    }

    const join = await conn.invoke('PlayerJoin', code, name);
    if (!join.ok) {
      log(`PlayerJoin: ${join.error}`);
      finish(false);
      return;
    }
    identity = join;
    log(`připojen jako ${join.playerId}`);
  });
}

async function close(opts) {
  const token = required(opts, 'token');
  const conn = await connect(opts.url, 'close', () => adminAttach(conn, token), () => {});
  await adminAttach(conn, token);
  const result = await conn.invoke('AdminCloseSession');
  console.log(result.ok ? 'session zavřena' : `AdminCloseSession: ${result.error}`);
  await conn.stop();
  process.exit(result.ok || result.error === 'no_session' ? 0 : 1);
}

const { command, opts } = parse();
if (opts.help || !command) {
  console.log(HELP);
  process.exit(0);
}
const commands = { host, players, close };
if (!commands[command]) fail(`Neznámý příkaz „${command}“.\n\n${HELP}`);
await commands[command](opts);
