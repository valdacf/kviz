// Question reading, answering and reveal (02-design.md §4.5–§4.7).
import { el, avatarEl, shapeEl } from '../../shared/ui.js';
import { remainingMs, progress } from '../../shared/clock.js';
import * as sound from '../sound.js';
import { createFuse, questionSizeClass, answerSizeClass, plural, zFor } from '../util.js';
import { secondaryTexts, answerColorClass, answerCount } from '../../shared/lang.js';

const RING_C = 2 * Math.PI * 45;
const SVG_NS = 'http://www.w3.org/2000/svg';

function mediaEl(url) {
  if (!url) return null;
  const img = el('img', { attrs: { src: url, alt: '' } });
  const box = el('div', { class: 'card round__media' }, img);
  img.addEventListener('error', () => box.remove());
  return box;
}

// A bilingual quiz shows the other language under the primary text, smaller.
function questionText(state, q, sizeOverride) {
  const others = secondaryTexts(state, q).map((t) => t.text);
  const longest = [q.text, ...others].reduce((a, b) => (b.length > a.length ? b : a));
  return el('h1', {
    class: ['round__q', sizeOverride ?? questionSizeClass(longest)],
    dataset: { testid: 'question-text' },
  }, el('span', { text: q.text }), others.map((t) => el('span', { class: 'qtext-2', text: t })));
}

function answerTextEl(state, q, i) {
  const text = q.answers?.[i] ?? '';
  const others = secondaryTexts(state, q).map((t) => t.answers?.[i]).filter((t) => t && t !== text);
  if (q.kind === 'yesno') return el('span', { class: 'ans-text', text: [text, ...others].join(' / ') });
  return el('span', { class: ['ans-text', answerSizeClass([text, ...others].join(' ')), others.length && 'is-bi'] },
    el('span', { text }), others.map((t) => el('span', { class: 'ans-text-2', text: t })));
}

function createTimer() {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('viewBox', '0 0 100 100');
  const mk = (cls) => {
    const c = document.createElementNS(SVG_NS, 'circle');
    c.setAttribute('cx', '50');
    c.setAttribute('cy', '50');
    c.setAttribute('r', '45');
    c.setAttribute('class', cls);
    return c;
  };
  const ring = mk('timer__ring');
  ring.style.strokeDasharray = String(RING_C);
  svg.append(mk('timer__track'), ring);
  const num = el('span', { class: 'timer__num', dataset: { testid: 'timer' } });
  const root = el('div', { class: 'timer' }, svg, num);
  let lastSec = null;
  return {
    el: root,
    tick(state) {
      const sec = Math.ceil(remainingMs(state.deadline) / 1000);
      ring.style.strokeDashoffset = String(RING_C * progress(state.phaseStartedAt, state.deadline));
      if (sec === lastSec) return;
      const first = lastSec === null;
      lastSec = sec;
      num.textContent = String(sec);
      num.classList.toggle('is-3', sec >= 100);
      const urgent = sec <= 5;
      root.classList.toggle('is-urgent', urgent);
      if (urgent && sec > 0 && !first) {
        root.classList.remove('is-pulse');
        void root.offsetWidth;
        root.classList.add('is-pulse');
        sound.play('tick');
      }
    },
  };
}

const STRIP_FULL = 16;
const PICKS_SHOWN = 8;

// Strip of all players: who already answered (answering only, never what they chose).
// Above STRIP_FULL players it turns into small avatars without badges, unanswered ones faded.
function createAnsweredStrip() {
  const count = el('span', { class: 'strip__count' });
  const list = el('div', { class: 'strip__list' });
  const root = el('div', { class: 'strip' }, count, list);
  const items = new Map();
  return {
    el: root,
    update(players) {
      const ids = new Set(players.map((p) => p.id));
      for (const id of [...items.keys()]) if (!ids.has(id)) items.delete(id);
      const children = players.map((p) => {
        let it = items.get(p.id);
        if (!it) {
          const badge = el('span', { class: 'strip__badge' });
          it = { node: el('span', { class: 'strip__item' }, avatarEl(p), badge), badge, answered: null };
          items.set(p.id, it);
        }
        it.node.querySelector('.avatar').replaceWith(avatarEl(p));
        if (it.answered !== p.answered) {
          if (it.answered === false && p.answered) {
            it.node.classList.remove('is-hop');
            void it.node.offsetWidth;
            it.node.classList.add('is-hop');
          }
          it.answered = p.answered;
          it.badge.textContent = p.answered ? '✓' : '…';
          it.node.classList.toggle('is-answered', p.answered);
        }
        return it.node;
      });
      if (children.some((c, i) => list.children[i] !== c) || list.children.length !== children.length) {
        list.replaceChildren(...children);
      }
      root.classList.toggle('strip--many', players.length > STRIP_FULL);
      const done = players.filter((p) => p.answered).length;
      count.textContent = `Odpovězeno ${done}/${players.length}`;
    },
  };
}

function revealText(round) {
  const total = round.length;
  const hits = round.filter((r) => r.correct).length;
  if (total > 0 && hits === total) return 'Všichni správně. Podezřelé.';
  if (hits === 0) return 'Nikdo. To se nestydíte?';
  const verb = plural(hits, 'Trefil se', 'Trefili se', 'Trefilo se');
  return `${verb} ${hits} ${zFor(total)} ${total}.`;
}

export function createRound(state) {
  const phase = state.phase;
  const q = state.question;
  const root = el('div', { class: ['screen', 'round', `round--${phase}`] });

  if (phase === 'question') {
    const fuse = createFuse('round__fuse');
    const media = mediaEl(q.imageUrl);
    const head = el('div', { class: ['round__stage', media && 'has-media'] }, questionText(state, q), media);
    const n = answerCount(q);
    const closed = el('div', { class: ['round__closed', n === 2 && 'round__closed--2'] },
      Array.from({ length: n }, (_, i) => el('div', { class: `ans ${answerColorClass(q, i)} round__closedtile` },
        shapeEl(i), el('span', { text: '???' }))));
    root.append(fuse.el, head, closed);
    return { el: root, tick: (s) => fuse.tick(s), update() {} };
  }

  const revealing = phase === 'reveal';
  const answers = q.answers ?? [];
  const textSize = q.text.length > 150 ? 'qtext--s' : 'qtext--m';
  const timer = revealing ? null : createTimer();
  const head = el('div', { class: 'round__head' }, questionText(state, q, textSize), mediaEl(q.imageUrl), timer?.el);

  const byChoice = [[], [], [], []];
  if (revealing && state.round) {
    const players = new Map(state.players.map((p) => [p.id, p]));
    for (const r of state.round) {
      const p = players.get(r.playerId);
      if (p && r.choice != null && byChoice[r.choice]) byChoice[r.choice].push(p);
    }
  }

  const tiles = el('div', { class: ['round__tiles', answers.length === 2 && 'round__tiles--2'] }, answers.map((text, i) => {
    const correct = revealing && q.correctIndex === i;
    const children = [
      shapeEl(i),
      answerTextEl(state, q, i),
    ];
    if (revealing) {
      const n = q.answerCounts?.[i] ?? byChoice[i].length;
      children.push(el('span', { class: 'tile__picks' },
        el('span', { class: 'tile__avatars' }, byChoice[i].slice(0, PICKS_SHOWN).map((p) => avatarEl(p))),
        byChoice[i].length > PICKS_SHOWN && el('span', { class: 'tile__more tabular', text: `+${byChoice[i].length - PICKS_SHOWN}` }),
        el('span', { class: 'tile__count tabular', text: n })));
      if (correct) children.push(el('span', { class: 'sticker sticker--r tile__sticker caps', text: 'SPRÁVNĚ' }));
    }
    const tile = el('div', {
      class: ['ans', answerColorClass(q, i), 'round__tile', revealing && (correct ? 'is-correct' : 'is-dim'), !revealing && 'is-flip'],
      dataset: { testid: 'answer-tile', index: i, correct: revealing ? String(correct) : undefined },
    }, ...children);
    tile.style.animationDelay = `${i * 60}ms`;
    return tile;
  }));

  const strip = revealing ? null : createAnsweredStrip();
  const foot = revealing
    ? el('div', { class: 'strip strip--reveal' }, el('span', { class: 'strip__count', text: revealText(state.round ?? []) }))
    : strip.el;

  root.append(head, tiles, foot);
  sound.play(revealing ? 'reveal' : 'go');

  const update = (s) => strip?.update(s.players);
  update(state);
  return { el: root, tick: (s) => timer?.tick(s), update };
}
