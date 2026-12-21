// Player screens. Every builder returns { root, update(state, ctx) }; the shell in main.js
// rebuilds a screen only when its key changes and calls update() for every state.
import { el, formatPoints, avatarEl, AVATARS, shapeEl } from '/js/shared/ui.js';
import { remainingMs, progress } from '/js/shared/clock.js';
import { confetti } from '/js/shared/confetti.js';
import { localized, answerColorClass } from '/js/shared/lang.js';
import { T } from './texts.js';

const pick = (arr) => arr[Math.floor(Math.random() * arr.length)];

export function pointsWord(n) {
  return T().points(n);
}

// requestAnimationFrame loop shared by the countdowns; cleared on every screen change.
const tickers = new Set();
let rafId = 0;
function loop() {
  for (const t of tickers) t();
  rafId = tickers.size ? requestAnimationFrame(loop) : 0;
}
export function addTicker(fn) {
  tickers.add(fn);
  fn();
  if (!rafId) rafId = requestAnimationFrame(loop);
}
export function clearTickers() {
  tickers.clear();
}

function logo() {
  return el('div', { class: 'logo sticker sticker--l', text: 'K V Í Z' });
}

function fuse() {
  const bar = el('i');
  return { root: el('div', { class: 'fuse' }, bar), bar };
}

function me(state) {
  return state.players.find((p) => p.id === state.me.id) ?? null;
}

function colorTile(question, index, lang) {
  return el('div', { class: `ans ${answerColorClass(question, index)} tile` },
    shapeEl(index),
    el('span', { class: 'ans-text', text: localized(question, lang).answers?.[index] ?? '' }));
}

// ---- non-game screens ----

export function buildLoading() {
  return { root: el('div', { class: 'center' }, logo()), update() {} };
}

export function buildInvalid() {
  return {
    root: el('div', { class: 'center', dataset: { testid: 'invalid' } },
      logo(),
      el('p', { class: 'lead', text: T().invalid }),
      el('a', { class: 'btn btn--primary big-btn', text: T().otherCode, attrs: { href: '/' } })),
    update() {},
  };
}

export function buildEnded() {
  return {
    root: el('div', { class: 'center', dataset: { testid: 'ended' } },
      el('div', { class: 'sticker sticker--r big-sticker', text: T().ended }),
      el('p', { class: 'lead', text: T().endedText }),
      el('a', { class: 'btn btn--primary big-btn', text: T().otherCode, attrs: { href: '/' } })),
    update() {},
  };
}

export function buildJoin(ctx) {
  const title = el('p', { class: 'quiz-title', dataset: { testid: 'join-quiz' } });
  const input = el('input', {
    class: 'input',
    dataset: { testid: 'join-nickname' },
    attrs: {
      type: 'text', maxlength: 16, autofocus: true, autocomplete: 'off', autocapitalize: 'words',
      spellcheck: 'false', enterkeyhint: 'go', 'aria-label': T().nickname,
    },
  });
  input.value = ctx.nickname ?? '';
  const error = el('p', { class: 'join-error', dataset: { testid: 'join-error' } });
  error.hidden = true;
  const submit = el('button', {
    class: 'btn btn--primary big-btn', dataset: { testid: 'join-submit' }, text: T().joinGo,
    attrs: { type: 'submit' },
  });
  const form = el('form', { class: 'join', on: { submit: (e) => { e.preventDefault(); ctx.onJoin(input.value); } } },
    logo(), title,
    el('label', { class: 'lead', text: T().joinAsk, attrs: { for: 'nick' } }),
    error, input, submit);
  input.id = 'nick';
  return {
    root: form,
    update(_s, c) {
      title.textContent = c.quizTitle ?? '';
      title.hidden = !c.quizTitle;
      error.textContent = c.joinError ?? '';
      error.hidden = !c.joinError;
      submit.disabled = !!c.joinDisabled || !!c.joining;
      input.disabled = !!c.joinDisabled;
    },
  };
}

// ---- game screens ----

const MAX_CHIPS = 12;

export function buildLobby() {
  const nick = el('h1', { class: 'lobby-nick', dataset: { testid: 'lobby-me' } });
  const avatar = el('div', { class: 'lobby-avatar' });
  const others = el('div', { class: 'others' });
  const othersBox = el('div', { class: 'others-box' }, el('p', { class: 'small', text: T().othersPlay }), others);
  const root = el('div', { class: 'center lobby' },
    avatar, nick,
    el('p', { class: 'lead' }, T().inGame, el('br'), T().watchTv),
    othersBox,
    el('p', { class: 'waiting', text: T().waiting }, el('span', { class: 'dots' }, el('i'), el('i'), el('i'))));
  return {
    root,
    update(state) {
      nick.textContent = state.me.nickname;
      avatar.replaceChildren(avatarEl({ avatar: state.me.avatar }, 'avatar--xl'));
      const rest = state.players.filter((p) => p.id !== state.me.id);
      const more = rest.length - MAX_CHIPS;
      others.replaceChildren(
        ...rest.slice(0, MAX_CHIPS).map((p) => el('span', { class: ['sticker sticker--white player-chip', !p.connected && 'is-off'] },
          AVATARS[p.avatar % AVATARS.length], ' ', el('span', { text: p.nickname }))),
        ...(more > 0 ? [el('span', { class: 'sticker player-chip player-chip--more', text: T().more(more) })] : []));
      othersBox.hidden = rest.length === 0;
    },
  };
}

function questionSizeClass(text) {
  if (text.length > 120) return 'q-text--s';
  return text.length > 70 ? 'q-text--m' : '';
}

export function buildQuestion() {
  const label = el('span', { class: 'sticker sticker--l', dataset: { testid: 'question-label' } });
  const f = fuse();
  const text = el('p', { class: 'q-text', dataset: { testid: 'question-text' } });
  const img = el('img', { class: 'q-img', attrs: { alt: '' } });
  const imgWrap = el('div', { class: 'q-img-wrap' }, img);
  const cur = { state: null };
  const root = el('div', { class: 'scr-read' },
    el('div', { class: 'read-head' }, label), f.root, text, imgWrap,
    el('p', { class: 'hint', text: T().thumb }));
  addTicker(() => {
    const s = cur.state;
    if (!s) return;
    f.bar.style.transform = `scaleX(${1 - progress(s.phaseStartedAt, s.deadline)})`;
  });
  return {
    root,
    update(state, c) {
      cur.state = state;
      const q = state.question;
      const t = localized(q, c?.lang);
      label.textContent = T().question(q.index + 1, state.quiz.questionCount);
      text.textContent = t.text;
      text.className = `q-text ${questionSizeClass(t.text)}`;
      imgWrap.hidden = !q.imageUrl;
      if (q.imageUrl && img.getAttribute('src') !== q.imageUrl) img.src = q.imageUrl;
    },
  };
}

export function buildAnswering(ctx) {
  const f = fuse();
  const count = el('span', { class: 'count tabular' });
  const timer = el('div', { class: 'ans-timer' }, f.root, count);
  const top = el('div', { class: 'ans-top' });
  const buttons = [0, 1, 2, 3].map((i) => {
    const text = el('span', { class: 'ans-text' });
    const b = el('button', {
      class: `ans ans--${i + 1} answer-btn`, dataset: { testid: 'answer-btn', index: i },
      attrs: { type: 'button' },
    }, shapeEl(i), text);
    b.addEventListener('pointerdown', (e) => { if (e.isPrimary !== false) ctx.onAnswer(i); });
    b.addEventListener('click', () => ctx.onAnswer(i));
    return { b, text };
  });
  const grid = el('div', { class: 'ans-grid' }, buttons.map((x) => x.b));
  let colorsFor = null;
  const root = el('div', { class: 'scr-ans' }, top, el('div', { class: 'ans-grid-wrap' }, grid));

  const qText = el('p', { class: 'q-text q-text--ans', dataset: { testid: 'question-text' } });
  const sentBox = el('div', { class: 'sent-box' },
    el('span', { class: 'sticker sticker--r sent', text: T().sentSticker, dataset: { testid: 'sent' } }),
    el('p', { class: 'sent-msg' }));
  let mode = null;
  const cur = { state: null };

  addTicker(() => {
    const s = cur.state;
    if (!s) return;
    const left = remainingMs(s.deadline);
    f.bar.style.transform = `scaleX(${1 - progress(s.phaseStartedAt, s.deadline)})`;
    count.textContent = Math.ceil(left / 1000);
    root.classList.toggle('is-urgent', left <= 5000);
  });

  return {
    root,
    update(state, c) {
      cur.state = state;
      const q = state.question;
      const t = localized(q, c.lang);
      const choice = c.choice;
      const sent = choice != null;
      const nextMode = sent ? 'sent' : 'question';
      if (mode !== nextMode) {
        mode = nextMode;
        top.replaceChildren(...(sent ? [sentBox] : [qText]), timer);
      }
      if (sent) sentBox.querySelector('.sent-msg').textContent = c.sentMessage ?? '';
      else {
        qText.textContent = t.text;
        qText.className = `q-text q-text--ans ${t.text.length > 90 ? 'q-text--s' : ''}`;
      }
      const n = t.answers?.length ?? 4;
      if (colorsFor !== q.kind) {
        colorsFor = q.kind;
        grid.classList.toggle('ans-grid--2', n === 2);
        buttons.forEach(({ b }, i) => {
          b.className = `ans ${answerColorClass(q, i)} answer-btn`;
          b.hidden = i >= n;
        });
      }
      buttons.forEach(({ b, text }, i) => {
        text.textContent = t.answers?.[i] ?? '';
        b.disabled = sent;
        b.classList.toggle('is-chosen', sent && choice === i);
        b.classList.toggle('is-dim', sent && choice !== i);
      });
    },
  };
}

export function buildResult(ctx) {
  const state0 = ctx.state;
  const q = state0.question;
  const rec = state0.round?.find((r) => r.playerId === state0.me.id) ?? null;
  const message = pick(rec?.correct ? T().good : T().bad);

  if (!rec) {
    return {
      root: el('div', { class: 'center', dataset: { testid: 'joined-late' } },
        el('div', { class: 'sticker sticker--r big-sticker', text: T().quiz }),
        el('p', { class: 'lead', text: T().lateJoin })),
      update() {},
      bad: false,
    };
  }

  const correctIdx = q.correctIndex;
  const tile = correctIdx != null ? colorTile(q, correctIdx, ctx.lang) : null;
  let root;
  if (rec.correct) {
    root = el('div', { class: 'center result', dataset: { testid: 'result', correct: 'true' } },
      el('div', { class: 'sticker big-sticker pop-in', text: T().correct }),
      el('div', { class: 'points pop-in' },
        el('span', { class: 'points-num', dataset: { testid: 'result-points', value: rec.points }, text: formatPoints(rec.points) }),
        el('span', { class: 'points-word', text: pointsWord(rec.points) })),
      rec.streak >= 2 && el('div', { class: 'streak' },
        el('span', { class: 'streak-line', text: T().streakLine(rec.streak) }),
        rec.bonus > 0 && el('span', { class: 'bonus', text: T().bonus(rec.bonus) })),
      el('p', { class: 'small', text: message }),
      tile);
    confetti();
    navigator.vibrate?.([40, 60, 40]);
  } else {
    root = el('div', { class: 'center result', dataset: { testid: 'result', correct: 'false' } },
      el('div', { class: 'miss', text: rec.choice == null ? T().tooLate : T().miss }),
      el('div', { class: 'points' },
        el('span', { class: 'points-num', dataset: { testid: 'result-points', value: rec.points }, text: formatPoints(rec.points) }),
        el('span', { class: 'points-word', text: pointsWord(rec.points) })),
      ctx.streakBefore >= 2 && el('p', { class: 'small', text: T().streakLost }),
      el('p', { class: 'small', text: message }),
      el('p', { class: 'small', text: T().wasCorrect }),
      tile);
  }
  return { root, update() {}, bad: !rec.correct };
}

function rankChange(delta) {
  if (delta > 0) return T().rankUp(delta);
  if (delta < 0) return T().rankDown(-delta);
  return '';
}

export function buildScores() {
  const rank = el('span', { class: 'rank-num', dataset: { testid: 'rank' } });
  const ring = el('div', { class: 'rank-ring pop-in' }, rank, el('span', { class: 'rank-dot', text: '.' }));
  const change = el('p', { class: 'rank-change' });
  const total = el('span', { class: 'total-num', dataset: { testid: 'total' } });
  const totalWord = el('span');
  const gap = el('p', { class: 'gap' });
  const next = el('p', { class: 'next tabular' });
  const cur = { state: null };
  addTicker(() => {
    const s = cur.state;
    if (!s) return;
    const sec = Math.ceil(remainingMs(s.deadline) / 1000);
    next.textContent = T().nextIn(sec);
  });
  return {
    root: el('div', { class: 'center scores' }, ring, el('p', { class: 'small', text: T().place }), change,
      el('p', { class: 'total-line' }, total, ' ', totalWord), gap, next),
    update(state) {
      cur.state = state;
      const mine = me(state);
      const rec = state.round?.find((r) => r.playerId === state.me.id);
      const prev = rec?.previousRank ?? mine.rank;
      rank.textContent = mine.rank;
      rank.dataset.value = mine.rank;
      total.textContent = formatPoints(mine.total);
      total.dataset.total = mine.total;
      total.dataset.value = mine.total;
      totalWord.textContent = pointsWord(mine.total);
      change.textContent = rankChange(prev - mine.rank);
      change.hidden = prev === mine.rank;
      const above = state.players.filter((p) => p.total > mine.total).sort((a, b) => a.total - b.total)[0];
      if (above) {
        const diff = above.total - mine.total;
        gap.textContent = T().ahead(above.nickname, `${formatPoints(diff)} ${pointsWord(diff)}`);
      } else {
        gap.textContent = T().leading;
      }
    },
  };
}

export function buildFinal(ctx) {
  const state0 = ctx.state;
  const mine = me(state0);
  const r = mine.rank;
  let icon, head, sub;
  if (r === 1) { icon = '🏆'; head = T().won; confetti({ durationMs: 3000 }); }
  else if (r <= 3) { icon = r === 2 ? '🥈' : '🥉'; head = T().podium; }
  else { icon = null; sub = T().joined; }
  const rankEl = el('span', { class: 'final-rank', dataset: { testid: 'final-rank', rank: r, value: r }, text: r });
  if (r > 3) head = [rankEl, T().nthPlace];
  return {
    root: el('div', { class: 'center final' },
      icon && el('div', { class: 'trophy pop-in', text: icon }),
      el('div', { class: 'sticker sticker--l big-sticker pop-in' }, head),
      r <= 3 && el('p', { class: 'final-place small' }, T().rankLabel, rankEl, '.'),
      sub && el('p', { class: 'lead', text: sub }),
      el('p', { class: 'total-line' },
        el('span', { class: 'total-num', dataset: { testid: 'total', total: mine.total, value: mine.total }, text: formatPoints(mine.total) }), ` ${pointsWord(mine.total)}`),
      el('p', { class: 'small', text: T().correctOf(mine.correctCount, state0.quiz.questionCount) }),
      el('p', { class: 'small', text: T().bestStreak(mine.bestStreak) }),
      el('p', { class: 'foot', text: T().thanks })),
    update() {},
  };
}

export { formatPoints };
