// SignalR connection shared by admin and player (03-architektura.md §6.4, §6.5, §10.1).
// Needs the global `signalR` from /vendor/signalr.min.js loaded before the page module.
import { syncClock, resetClock } from './clock.js';

const HUB_URL = '/hub';

// Automatic reconnect: 0, 500, 1000, 2000 ms, then every 3000 ms forever.
const RECONNECT_DELAYS = [0, 500, 1000, 2000];
const RECONNECT_DELAY_MAX = 3000;

// Must match the server: KeepAliveInterval 5 s, ClientTimeoutInterval 15 s (Program.cs).
const SERVER_TIMEOUT_MS = 15000;
const KEEP_ALIVE_MS = 5000;

// When start() fails or the connection closes for good, retry start() every 2 s.
const START_RETRY_MS = 2000;

// Back in the foreground: attach must answer within 4 s, otherwise the socket is
// a zombie (typical after a phone sleeps) and gets replaced by a fresh connection.
const FOREGROUND_ATTACH_LIMIT_MS = 4000;

export function createHub({ attach, onState, onStatus, onKicked }) {
  let conn = null;
  let started = false;
  let everConnected = false;
  let lastSeq = -1;
  let retryTimer = null;
  let startPromise = null;

  const setStatus = (s) => onStatus?.(s);

  function build() {
    const c = new signalR.HubConnectionBuilder()
      .withUrl(HUB_URL)
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (ctx) =>
          RECONNECT_DELAYS[ctx.previousRetryCount] ?? RECONNECT_DELAY_MAX,
      })
      .configureLogging(signalR.LogLevel.Warning)
      .build();
    c.serverTimeoutInMilliseconds = SERVER_TIMEOUT_MS;
    c.keepAliveIntervalInMilliseconds = KEEP_ALIVE_MS;

    // Every handler ignores events from a connection that was already replaced.
    c.on('state', (state) => {
      if (c !== conn || !state) return;
      if (state.seq <= lastSeq) return;
      lastSeq = state.seq;
      syncClock(state.serverNow);
      onState?.(state);
    });
    c.on('kicked', () => {
      if (c === conn) onKicked?.();
    });
    c.onreconnecting(() => {
      if (c === conn) setStatus('reconnecting');
    });
    c.onreconnected(() => {
      if (c === conn) connected();
    });
    c.onclose(() => {
      if (c !== conn) return;
      setStatus(everConnected ? 'reconnecting' : 'connecting');
      scheduleStart();
    });
    return c;
  }

  // Runs after every established connection: first start, automatic reconnect, hard restart.
  function connected() {
    everConnected = true;
    // The server may have restarted, so its seq counter and clock samples are no longer comparable.
    lastSeq = -1;
    resetClock();
    setStatus('connected');
    runAttach();
  }

  async function runAttach() {
    try {
      await attach?.(invoke);
    } catch (err) {
      console.warn('[hub] attach failed', err);
    }
  }

  function scheduleStart() {
    clearTimeout(retryTimer);
    retryTimer = setTimeout(connect, START_RETRY_MS);
  }

  async function connect() {
    clearTimeout(retryTimer);
    retryTimer = null;
    const c = conn;
    if (c.state !== signalR.HubConnectionState.Disconnected) return;
    try {
      await c.start();
      if (c === conn) connected();
    } catch (err) {
      if (c !== conn) return;
      console.warn('[hub] start failed, retrying in 2 s', err);
      scheduleStart();
    }
  }

  // Drops the current connection without waiting for it (a zombie socket may never
  // finish stopping) and connects with a brand new one.
  function hardRestart() {
    const old = conn;
    conn = build();
    old?.stop().catch(() => {});
    setStatus('reconnecting');
    connect();
  }

  function start() {
    if (!startPromise) {
      started = true;
      conn = build();
      setStatus('connecting');
      startPromise = connect();
    }
    return startPromise;
  }

  function invoke(method, ...args) {
    if (!conn) return Promise.reject(new Error('hub not started'));
    return conn.invoke(method, ...args);
  }

  async function reattach() {
    if (!started) return start();
    if (conn.state === signalR.HubConnectionState.Connected) await runAttach();
  }

  async function onForeground() {
    if (!started) return;
    const c = conn;
    if (c.state === signalR.HubConnectionState.Disconnected) {
      connect();
      return;
    }
    if (c.state !== signalR.HubConnectionState.Connected) return;

    let timer;
    const timedOut = new Promise((resolve) => {
      timer = setTimeout(() => resolve(true), FOREGROUND_ATTACH_LIMIT_MS);
    });
    const answered = runAttach().then(() => false);
    const zombie = await Promise.race([answered, timedOut]);
    clearTimeout(timer);
    if (zombie && c === conn) {
      console.warn('[hub] no answer within 4 s after returning to foreground, restarting connection');
      hardRestart();
    }
  }

  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') onForeground();
  });

  return { start, invoke, reattach };
}
