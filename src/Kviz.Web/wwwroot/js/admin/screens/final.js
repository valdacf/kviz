// Final podium (02-design.md §4.9).
import { el, avatarEl, formatPoints } from '../../shared/ui.js';
import { confetti } from '../../shared/confetti.js';
import * as sound from '../sound.js';
import { byRank, reducedMotion, compactCols, COMPACT_ROW } from '../util.js';

const STEP_MS = 700;
const LIST_END = 8;
const REST_ROWS = 7;

function bestBy(players, key) {
  let best = null;
  for (const p of players) if (!best || p[key] > best[key]) best = p;
  return best;
}

export function createFinal(state, { onHome }) {
  const ranked = byRank(state.players);
  const timers = [];

  const rowAttrs = (p) => ({ testid: 'final-row', playerId: p.id, rank: p.rank, total: p.total });

  // Visual order on the podium: 2nd, 1st, 3rd. Missing places are not drawn.
  const podium = el('div', { class: 'final__podium' });
  const boxes = [];
  [1, 0, 2].forEach((idx) => {
    const p = ranked[idx];
    if (!p) return;
    const box = el('div', { class: ['final__place', `final__place--${idx + 1}`], dataset: rowAttrs(p) },
      avatarEl(p, 'final__avatar'),
      el('span', { class: ['final__nick', p.nickname.length > 11 && 'is-long'], text: p.nickname }),
      el('div', { class: 'final__box' },
        el('span', { class: 'final__rank', text: `${p.rank}.` }),
        el('span', { class: 'final__pts tabular', text: formatPoints(p.total) })));
    boxes[idx] = box;
    podium.append(box);
  });

  const rest = el('ol', { class: 'final__list' }, ranked.slice(3, LIST_END).map((p) =>
    el('li', { class: 'final__row', dataset: rowAttrs(p) },
      el('span', { class: 'final__rowrank tabular', text: `${p.rank}.` }),
      avatarEl(p),
      el('span', { class: 'final__rownick', text: p.nickname }),
      el('span', { class: 'final__rowpts tabular', text: formatPoints(p.total) }))));

  const streak = bestBy(ranked, 'bestStreak');
  const correct = bestBy(ranked, 'correctCount');
  const prizes = el('div', { class: 'final__prizes' },
    streak && el('span', { class: 'sticker sticker--l final__prize', text: `Nejdelší série: ${streak.nickname} (${streak.bestStreak}×)` }),
    correct && el('span', { class: 'sticker sticker--white sticker--r final__prize', text: `Nejvíc správně: ${correct.nickname} (${correct.correctCount})` }));

  const home = el('button', {
    class: 'btn btn--primary final__home',
    text: 'Domů',
    dataset: { testid: 'final-home' },
    attrs: { type: 'button' },
    on: {
      click: async () => {
        home.disabled = true;
        await onHome();
        home.disabled = false;
      },
    },
  });

  const others = ranked.slice(LIST_END);
  const cols = compactCols(others.length, REST_ROWS);
  const tail = others.length > 0 && el('ol', { class: 'final__rest' }, others.map((p) =>
    el('li', { class: 'final__mini', dataset: rowAttrs(p) },
      el('span', { class: 'final__minirank tabular', text: `${p.rank}.` }),
      avatarEl(p),
      el('span', { class: 'final__mininick', text: p.nickname }),
      el('span', { class: 'final__minipts tabular', text: formatPoints(p.total) }))));
  if (tail) {
    tail.style.setProperty('--cols', String(cols));
    tail.style.setProperty('--rows', String(Math.ceil(others.length / cols)));
  }

  const root = el('div', { class: ['screen', 'final', tail && 'final--rest', others.length > COMPACT_ROW && 'final--many'] },
    el('div', { class: 'final__title' }, el('span', { class: 'sticker sticker--l final__sticker caps', text: 'A je to!' })),
    el('div', { class: 'final__main' }, podium, el('div', { class: 'final__side' }, rest, prizes)),
    tail,
    el('div', { class: 'final__foot' }, home));

  const celebrate = () => {
    confetti({ durationMs: 3000 });
    sound.play('fanfare');
  };

  if (reducedMotion()) {
    boxes.forEach((b) => b?.classList.add('is-up'));
    celebrate();
  } else {
    // Rise in the order 3rd -> 2nd -> 1st, then confetti.
    const order = [2, 1, 0].filter((i) => boxes[i]);
    order.forEach((i, k) => {
      timers.push(setTimeout(() => {
        boxes[i].classList.add('is-up');
        if (i === 0) timers.push(setTimeout(celebrate, 450));
      }, 300 + k * STEP_MS));
    });
  }

  return { el: root, update() {}, destroy: () => timers.forEach(clearTimeout) };
}
