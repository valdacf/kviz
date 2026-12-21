// Score interstitial (02-design.md §4.8). Top 8 in big rows per column; everyone from 9th place on
// gets a tiny grid underneath after the reorder. When that grid needs more than one row, the big rows shrink.
import { el, avatarEl, formatPoints } from '../../shared/ui.js';
import { createFuse, byRank, reducedMotion, compactCols, COMPACT_ROW } from '../util.js';

const T_RIGHT = 800;
const T_REORDER = 1600;
const COUNT_MS = 600;
const TOP = 8;
const REST_ROWS = 7;

function countUp(node, from, to) {
  if (from === to || reducedMotion()) {
    node.textContent = formatPoints(to);
    return;
  }
  const t0 = performance.now();
  const step = (now) => {
    const k = Math.min(1, (now - t0) / COUNT_MS);
    const eased = 1 - Math.pow(1 - k, 3);
    node.textContent = formatPoints(Math.round(from + (to - from) * eased));
    if (k < 1 && node.isConnected) requestAnimationFrame(step);
  };
  requestAnimationFrame(step);
}

export function createScores(state) {
  const fuse = createFuse('scores__fuse');
  const leftRows = el('div', { class: 'scores__rows' });
  const rightRows = el('div', { class: 'scores__rows' });
  const rest = el('div', { class: 'scores__rest', dataset: { testid: 'scores-rest' } });
  const root = el('div', { class: 'screen scores' },
    fuse.el,
    el('div', { class: 'scores__cols' },
      el('section', { class: 'scores__col' }, el('h2', { class: 'scores__head caps', text: 'Tohle kolo' }), leftRows),
      el('section', { class: 'scores__col' }, el('h2', { class: 'scores__head caps', text: 'Celkem' }), rightRows)),
    rest);

  const roundById = new Map((state.round ?? []).map((r) => [r.playerId, r]));
  const left = new Map();
  const right = new Map();
  let stage = 0; // 0 = left only, 1 = right in previous order, 2 = final order
  const timers = [];

  // Rows outside the top 8 are parked hidden in slot 8, so a climber slides up from below.
  const place = (row, slot) => {
    row.style.setProperty('--slot', String(Math.min(slot, TOP)));
    row.classList.toggle('is-out', slot >= TOP);
  };

  function leftRow(p, idx) {
    const r = roundById.get(p.id);
    const answered = r && r.choice != null;
    const pts = r?.points ?? 0;
    const pointsText = answered ? (pts > 0 ? `+${formatPoints(pts)}` : '0') : '—';
    const bonus = r?.bonus ?? 0;
    const streak = r && r.correct && r.streak >= 2
      ? el('span', { class: 'sticker sticker--r srow__streak', attrs: { title: bonus > 0 ? `+${bonus} za sérii` : null } },
          `🔥${r.streak}`, bonus > 0 && el('small', { text: `+${formatPoints(bonus)}` }))
      : null;
    const row = el('div', {
      class: ['srow', 'pop-in'],
      dataset: { testid: 'scores-round-row', playerId: p.id, points: pts },
    },
    avatarEl(p),
    el('span', { class: 'srow__nick', text: p.nickname }),
    streak,
    el('span', { class: ['srow__pts', 'tabular', (!answered || pts === 0) && 'is-zero'], text: pointsText }));
    row.style.animationDelay = `${Math.min(idx, TOP) * 60}ms`;
    row.addEventListener('animationend', () => row.classList.remove('pop-in'), { once: true });
    return row;
  }

  function rightRow(p) {
    const r = roundById.get(p.id);
    const prevTotal = r ? p.total - r.points : p.total;
    const prevRank = r ? r.previousRank : p.rank;
    const rank = el('span', { class: 'srow__rank tabular' });
    const total = el('span', { class: 'srow__total tabular', text: formatPoints(prevTotal) });
    const change = el('span', { class: 'srow__change' });
    const row = el('div', {
      class: 'srow srow--total',
      dataset: { testid: 'scores-total-row', playerId: p.id, total: p.total, rank: p.rank },
    }, rank, avatarEl(p), el('span', { class: 'srow__nick', text: p.nickname }), total, change);
    return { row, rank, total, change, prevTotal, prevRank, shownTotal: prevTotal, p };
  }

  function sortedLeft(players) {
    const inRound = players.filter((p) => roundById.has(p.id));
    const late = players.filter((p) => !roundById.has(p.id));
    const key = (p) => {
      const r = roundById.get(p.id);
      return r.points * 2 + (r.choice != null ? 1 : 0);
    };
    return [...inRound.map((p, i) => ({ p, i })).sort((a, b) => key(b.p) - key(a.p) || a.i - b.i).map((x) => x.p), ...late];
  }

  function layoutRight(players) {
    const order = stage >= 2
      ? byRank(players)
      : players.map((p, i) => ({ p, i, pr: right.get(p.id).prevRank }))
          .sort((a, b) => a.pr - b.pr || a.i - b.i).map((x) => x.p);
    order.forEach((p, slot) => {
      const it = right.get(p.id);
      place(it.row, slot);
      it.row.classList.toggle('is-first', slot === 0);
      it.rank.textContent = `${stage >= 2 ? p.rank : it.prevRank}.`;
      it.row.dataset.total = String(p.total);
      it.row.dataset.rank = String(p.rank);
      if (stage >= 2) {
        if (it.shownTotal !== p.total) {
          countUp(it.total, it.shownTotal, p.total);
          it.shownTotal = p.total;
        }
        const d = it.prevRank - p.rank;
        it.change.textContent = d > 0 ? `▲${d}` : d < 0 ? `▼${-d}` : '';
        it.change.className = ['srow__change', d > 0 && 'is-up', d < 0 && 'is-down'].filter(Boolean).join(' ');
      }
    });
  }

  function renderRest(players) {
    const others = stage >= 2 ? byRank(players).slice(TOP) : [];
    const cols = compactCols(others.length, REST_ROWS);
    rest.style.setProperty('--cols', String(cols));
    rest.style.setProperty('--rows', String(Math.ceil(others.length / cols) || 1));
    rest.classList.toggle('is-shown', others.length > 0);
    rest.replaceChildren(...others.map((p) => el('div', {
      class: 'scores__mini',
      dataset: { testid: 'scores-rest-row', playerId: p.id, rank: p.rank, total: p.total },
    },
    el('span', { class: 'scores__minirank tabular', text: `${p.rank}.` }),
    avatarEl(p),
    el('span', { class: 'scores__mininick', text: p.nickname }),
    el('span', { class: 'scores__minitotal tabular', text: formatPoints(p.total) }))));
  }

  function update(s) {
    const players = s.players;
    for (const p of players) {
      if (!left.has(p.id)) {
        const row = leftRow(p, left.size);
        left.set(p.id, row);
        leftRows.append(row);
      }
      if (!right.has(p.id)) {
        const it = rightRow(p);
        right.set(p.id, it);
        rightRows.append(it.row);
      }
      right.get(p.id).p = p;
    }
    const ids = new Set(players.map((p) => p.id));
    for (const [id, row] of left) if (!ids.has(id)) { row.remove(); left.delete(id); }
    for (const [id, it] of right) if (!ids.has(id)) { it.row.remove(); right.delete(id); }
    root.classList.toggle('scores--many', players.length > TOP + COMPACT_ROW);
    sortedLeft(players).forEach((p, slot) => place(left.get(p.id), slot));
    layoutRight(players);
    renderRest(players);
    current = s;
  }

  let current = state;
  update(state);

  function go(to) {
    stage = to;
    rightRows.classList.toggle('is-shown', stage >= 1);
    layoutRight(current.players);
    renderRest(current.players);
    if (stage === 2) {
      const best = Math.max(0, ...(current.round ?? []).map((r) => r.points));
      for (const r of current.round ?? []) {
        if (best > 0 && r.points === best) right.get(r.playerId)?.row.classList.add('is-winner');
      }
    }
  }

  if (reducedMotion()) {
    go(2);
  } else {
    timers.push(setTimeout(() => go(1), T_RIGHT));
    timers.push(setTimeout(() => go(2), T_REORDER));
  }

  return {
    el: root,
    tick: (s) => fuse.tick(s),
    update,
    destroy: () => timers.forEach(clearTimeout),
  };
}
