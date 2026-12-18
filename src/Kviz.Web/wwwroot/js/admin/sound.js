// Synthesised TV sounds (02-design.md §2.5). No audio files.
const MUTE_KEY = 'kviz.muted';

let ctx = null;
let muted = localStorage.getItem(MUTE_KEY) === '1';
const listeners = new Set();

export function unlock() {
  try {
    if (!ctx) ctx = new (window.AudioContext || window.webkitAudioContext)();
    if (ctx.state === 'suspended') ctx.resume();
  } catch {
    ctx = null;
  }
}

export function isMuted() {
  return muted;
}

export function toggleMute() {
  muted = !muted;
  localStorage.setItem(MUTE_KEY, muted ? '1' : '0');
  listeners.forEach((fn) => fn(muted));
}

export function onMuteChange(fn) {
  listeners.add(fn);
  return () => listeners.delete(fn);
}

function tone({ freq, to, type = 'triangle', at = 0, dur = 0.15, gain = 0.25 }) {
  const t0 = ctx.currentTime + at;
  const osc = ctx.createOscillator();
  const g = ctx.createGain();
  osc.type = type;
  osc.frequency.setValueAtTime(freq, t0);
  if (to) osc.frequency.exponentialRampToValueAtTime(to, t0 + dur);
  g.gain.setValueAtTime(0.0001, t0);
  g.gain.exponentialRampToValueAtTime(gain, t0 + 0.01);
  g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);
  osc.connect(g).connect(ctx.destination);
  osc.start(t0);
  osc.stop(t0 + dur + 0.02);
}

const SOUNDS = {
  plop: () => tone({ freq: 700, to: 220, type: 'sine', dur: 0.14, gain: 0.35 }),
  go: () => {
    tone({ freq: 523, type: 'square', dur: 0.13, gain: 0.12 });
    tone({ freq: 784, type: 'square', at: 0.14, dur: 0.2, gain: 0.12 });
  },
  tick: () => tone({ freq: 1200, type: 'square', dur: 0.04, gain: 0.08 }),
  reveal: () => {
    tone({ freq: 140, to: 45, type: 'sine', dur: 0.3, gain: 0.6 });
    [523, 659, 784].forEach((f) => tone({ freq: f, type: 'triangle', at: 0.08, dur: 0.7, gain: 0.12 }));
  },
  fanfare: () => {
    [392, 523, 659].forEach((f, i) => tone({ freq: f, type: 'triangle', at: i * 0.13, dur: 0.14, gain: 0.2 }));
    [523, 659, 784, 1047].forEach((f) => tone({ freq: f, type: 'triangle', at: 0.42, dur: 0.9, gain: 0.1 }));
  },
};

export function play(name) {
  if (muted || !ctx || ctx.state !== 'running') return;
  try {
    SOUNDS[name]?.();
  } catch {
    // Audio is decoration only.
  }
}
