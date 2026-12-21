// Lobby (02-design.md §4.4).
import { el, avatarEl } from '../../shared/ui.js';
import { renderQr } from '../../shared/qr.js';
import * as sound from '../sound.js';

const MAX_PLAYERS = 64;
// The grid grows with the crowd: the smallest capacity that still fits everybody.
const CAPACITIES = [8, 16, 32, MAX_PLAYERS];

function hint(n) {
  if (n === 0) return 'Čekáme na první odvážlivce…';
  if (n === 1) return 'Jeden hráč je taky kvíz. Smutný, ale kvíz.';
  if (n >= MAX_PLAYERS) return 'Plno! Víc se nás nevejde.';
  return 'Až budete všichni, mačkej START.';
}

export function createLobby(state, { invoke }) {
  const url = `${location.origin}/run/${state.code}`;
  const shownUrl = url.replace(/^https?:\/\//, '');
  const prefix = shownUrl.slice(0, shownUrl.length - state.code.length);

  const qr = el('div', { class: 'lobby__qr', dataset: { testid: 'lobby-qr', url } });
  renderQr(qr, url);

  const code = el('span', { class: 'lobby__code', dataset: { testid: 'lobby-code' } },
    el('span', { text: state.code }));

  const left = el('section', { class: 'lobby__left' },
    el('div', { class: 'card lobby__qrcard' }, qr),
    el('p', { class: 'lobby__lead', text: 'Namiř foťák, nebo běž na:' }),
    el('div', { class: 'lobby__url', dataset: { testid: 'lobby-url' } },
      el('span', { class: 'lobby__host', text: prefix }),
      code));

  const heading = el('h2', { class: 'lobby__heading' });
  const slots = el('div', { class: 'lobby__slots' });
  const start = el('button', {
    class: 'btn btn--primary lobby__start caps',
    text: 'START',
    dataset: { testid: 'lobby-start' },
    attrs: { type: 'button' },
    on: {
      click: async () => {
        sound.unlock();
        start.disabled = true;
        await invoke('AdminStart');
        start.disabled = (current?.players.length ?? 0) === 0;
      },
    },
  });
  const hintEl = el('p', { class: 'lobby__hint' });

  const right = el('section', { class: 'lobby__right' }, heading, slots, start, hintEl);
  const root = el('div', { class: 'screen lobby' }, left, right);

  const playerEls = new Map();
  let current = null;

  function slotFor(p) {
    let slot = playerEls.get(p.id);
    if (!slot) {
      const nick = el('span', { class: ['lobby__nick', p.nickname.length > 11 && 'is-long'], text: p.nickname });
      const kick = el('button', {
        class: 'lobby__kick',
        text: '✕',
        dataset: { testid: 'lobby-kick' },
        attrs: { type: 'button', title: `Vyhodit ${p.nickname}` },
        on: {
          click: async () => {
            kick.disabled = true;
            await invoke('AdminKick', p.id);
            kick.disabled = false;
          },
        },
      });
      slot = el('div', {
        class: 'lobby__slot lobby__slot--full',
        dataset: { testid: 'lobby-player', playerId: p.id },
      }, avatarEl(p), nick, kick);
      playerEls.set(p.id, slot);
      if (current) {
        slot.classList.add('pop-in');
        slot.addEventListener('animationend', () => slot.classList.remove('pop-in'), { once: true });
        sound.play('plop');
      }
    }
    slot.querySelector('.avatar').replaceWith(avatarEl(p));
    return slot;
  }

  function update(s) {
    const players = s.players;
    const ids = new Set(players.map((p) => p.id));
    for (const id of [...playerEls.keys()]) if (!ids.has(id)) playerEls.delete(id);
    const cap = CAPACITIES.find((c) => c >= players.length) ?? MAX_PLAYERS;
    const children = players.slice(0, cap).map(slotFor);
    while (children.length < cap) {
      children.push(el('div', { class: 'lobby__slot lobby__slot--empty' }, el('span', { text: 'volno' })));
    }
    root.dataset.cap = String(cap);
    slots.replaceChildren(...children);
    heading.textContent = `Kdo hraje (${players.length}/${MAX_PLAYERS})`;
    hintEl.textContent = hint(players.length);
    start.disabled = players.length === 0;
    current = s;
  }

  update(state);
  return { el: root, update };
}
