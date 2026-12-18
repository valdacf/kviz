// Server clock estimate (03-architektura.md §6.5).
// Each sample is serverNow - Date.now(). Network delay only makes a sample smaller,
// so the max of the recent samples is closest to the true offset and does not jitter.
const MAX_SAMPLES = 10;
let samples = [];
let offset = 0;

export function syncClock(serverNow) {
  if (typeof serverNow !== 'number') return;
  samples.push(serverNow - Date.now());
  if (samples.length > MAX_SAMPLES) samples.shift();
  offset = Math.max(...samples);
}

export function resetClock() {
  samples = [];
  offset = 0;
}

export function serverNow() {
  return Date.now() + offset;
}

export function remainingMs(deadline) {
  if (deadline == null) return 0;
  return Math.max(0, deadline - serverNow());
}

export function progress(phaseStartedAt, deadline) {
  if (phaseStartedAt == null || deadline == null || deadline <= phaseStartedAt) return 0;
  const p = (serverNow() - phaseStartedAt) / (deadline - phaseStartedAt);
  return Math.min(1, Math.max(0, p));
}
