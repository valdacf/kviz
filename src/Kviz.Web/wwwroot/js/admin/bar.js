// Persistent top bar of the TV canvas (02-design.md §4.1).
import { el } from '../shared/ui.js';
import * as sound from './sound.js';
import { plural } from './util.js';

const IN_GAME = ['question', 'answering', 'reveal', 'scores'];
const ARM_MS = 3000;

export function createBar({ onCancel, onSkip, onFinish, onFullscreen }) {
  const quiz = el('span', { class: 'bar__quiz' });
  const info = el('span', { class: 'bar__info' });
  const title = el('div', { class: 'bar__title' }, quiz, el('span', { class: 'bar__sep', text: '·' }), info);

  const btn = (text, testid, onClick, extra) =>
    el('button', {
      class: ['btn', 'btn--ghost', 'bar__btn', extra],
      text,
      dataset: testid ? { testid } : undefined,
      attrs: { type: 'button' },
      on: {
        click: (e) => {
          e.currentTarget.blur();
          onClick();
        },
      },
    });

  const cancel = btn('Zrušit', 'lobby-cancel', onCancel);
  const skip = btn('Dál ▸', 'game-skip', onSkip);
  const finish = btn('Ukončit hru', 'game-finish', () => {
    if (armed) {
      disarm();
      onFinish();
    } else {
      arm();
    }
  });
  const mute = btn('', null, () => sound.toggleMute(), 'bar__icon');
  mute.title = 'Ztlumit (M)';
  const full = btn('⛶', null, onFullscreen, 'bar__icon');
  full.title = 'Celá obrazovka (F)';

  const controls = el('div', { class: 'bar__controls' }, cancel, skip, finish, mute, full);
  const root = el('header', { class: 'bar' }, title, controls);

  let armed = false;
  let armTimer = null;
  function arm() {
    armed = true;
    finish.textContent = 'Fakt ukončit?';
    finish.classList.replace('btn--ghost', 'btn--danger');
    clearTimeout(armTimer);
    armTimer = setTimeout(disarm, ARM_MS);
  }
  function disarm() {
    armed = false;
    clearTimeout(armTimer);
    finish.textContent = 'Ukončit hru';
    finish.classList.replace('btn--danger', 'btn--ghost');
  }

  const syncMute = () => {
    mute.textContent = sound.isMuted() ? '🔇' : '🔊';
  };
  syncMute();
  const offMute = sound.onMuteChange(syncMute);

  return {
    el: root,
    destroy() {
      offMute();
      clearTimeout(armTimer);
    },
    update(state) {
      const phase = state.phase;
      const q = state.quiz;
      quiz.textContent = q?.title ?? '';
      if (phase === 'lobby') {
        info.textContent = `${q.questionCount} ${plural(q.questionCount, 'otázka', 'otázky', 'otázek')}`;
      } else if (IN_GAME.includes(phase) && state.question) {
        const prefix = phase === 'scores' ? 'Po otázce' : 'Otázka';
        info.textContent = `${prefix} ${state.question.index + 1}/${q.questionCount}`;
      } else {
        info.textContent = '';
      }
      title.hidden = phase === 'finished';
      cancel.hidden = phase !== 'lobby';
      skip.hidden = !IN_GAME.includes(phase);
      finish.hidden = !IN_GAME.includes(phase);
      if (finish.hidden) disarm();
    },
  };
}
