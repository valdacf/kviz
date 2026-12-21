import { el } from '../shared/ui.js';
import { progress } from '../shared/clock.js';

// Czech plural: plural(5, 'otázka', 'otázky', 'otázek') -> 'otázek'
export function plural(n, one, few, many) {
  if (n === 1) return one;
  if (n >= 2 && n <= 4) return few;
  return many;
}

// "z" or "ze" before a number as it is read aloud (ze dvou, z pěti, ze šesti, z osmi …).
export function zFor(n) {
  return [2, 3, 4, 6, 7].includes(n % 10) && !(n >= 11 && n <= 19) ? 'ze' : 'z';
}

export const reducedMotion = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

// Burning fuse bar: call tick(state) every frame.
export function createFuse(extraClass) {
  const fill = el('div', { class: 'fuse__fill' });
  const root = el('div', { class: ['fuse', extraClass] }, fill);
  return {
    el: root,
    tick(state) {
      const p = progress(state.phaseStartedAt, state.deadline);
      fill.style.transform = `scaleX(${1 - p})`;
    },
  };
}

// Text size class by length (02-design.md §2.2).
export function questionSizeClass(text) {
  const n = text?.length ?? 0;
  if (n > 150) return 'qtext--s';
  if (n > 90) return 'qtext--m';
  return 'qtext--l';
}

export function answerSizeClass(text) {
  return (text?.length ?? 0) > 35 ? 'ans-text--s' : '';
}

// Columns for a tiny "everyone else" grid: up to 8 people in one row, more fill at most maxRows.
export const COMPACT_ROW = 8;
export function compactCols(n, maxRows) {
  if (n <= COMPACT_ROW) return Math.max(1, n);
  return Math.min(COMPACT_ROW, Math.max(4, Math.ceil(n / maxRows)));
}

// Players ordered by rank, ties by join order (players come in join order).
export function byRank(players) {
  return players.map((p, i) => ({ p, i })).sort((a, b) => a.p.rank - b.p.rank || a.i - b.i).map((x) => x.p);
}

export function qIndex(state) {
  return state?.question?.index ?? -1;
}

export function errorText(code) {
  switch (code) {
    case 'no_players': return 'Bez hráčů to nepůjde.';
    case 'session_exists': return 'Jedna hra už běží. Nejdřív ji dohraj nebo zruš.';
    case 'quiz_not_found': return 'Tenhle kvíz jsem nenašel. Obnov stránku.';
    case 'no_session': return 'Žádná hra neběží.';
    case 'bad_phase': return 'Teď to nejde.';
    case 'unknown_player': return 'Tenhle hráč už tu není.';
    case 'offline': return 'Nejsem připojený k serveru, zkus to za chvilku.';
    case 'unauthorized': return 'Přihlášení vypršelo.';
    default: return `Něco se pokazilo (${code ?? 'neznámá chyba'}).`;
  }
}
