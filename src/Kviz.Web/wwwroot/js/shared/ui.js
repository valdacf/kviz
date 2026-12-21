// Odd length on purpose: with 8 colours (mod 8) every emoji/colour pair stays unique up to 8 × 25 players.
export const AVATARS = [
  '🍺', '🍷', '🍸', '🍹', '🥃', '🍾', '☕', '🧃',
  '🥂', '🍻', '🧉', '🍶', '🥤', '🧋', '🍵', '🥛',
  '🍋', '🍒', '🍓', '🍉', '🥨', '🍿', '🍕', '🌭', '🎉',
];
const AVATAR_COLORS = 8;

// props: {class, text, dataset:{}, on:{click}, attrs:{}}; text always goes through textContent.
export function el(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  const { class: cls, text, dataset, on, attrs } = props ?? {};
  if (cls) node.className = Array.isArray(cls) ? cls.filter(Boolean).join(' ') : cls;
  if (text != null) node.textContent = String(text);
  if (dataset) for (const [k, v] of Object.entries(dataset)) if (v != null) node.dataset[k] = String(v);
  if (attrs) for (const [k, v] of Object.entries(attrs)) {
    if (v === false || v == null) continue;
    node.setAttribute(k, v === true ? '' : String(v));
  }
  if (on) for (const [ev, fn] of Object.entries(on)) node.addEventListener(ev, fn);
  for (const child of children.flat()) {
    if (child == null || child === false) continue;
    node.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return node;
}

const NARROW_NBSP = '\u202F';

export function formatPoints(n) {
  const sign = n < 0 ? '-' : '';
  return sign + String(Math.abs(Math.trunc(n))).replace(/\B(?=(\d{3})+(?!\d))/g, NARROW_NBSP);
}

export function avatarEl(player, sizeClass) {
  const n = Math.max(0, player?.avatar ?? 0);
  return el('span', {
    class: ['avatar', `avatar--${n % AVATAR_COLORS}`, sizeClass, player?.connected === false && 'is-off'],
    text: AVATARS[n % AVATARS.length],
  });
}

const SHAPES = [
  ['křížek', '<path class="shape__stroke" d="M5 5 L19 19 M19 5 L5 19"/>'],
  ['kolečko', '<circle cx="12" cy="12" r="8.5"/>'],
  ['čtvereček', '<rect x="4.5" y="4.5" width="15" height="15" rx="1.5"/>'],
  ['trojúhelník', '<path d="M12 3.5 L21 19.5 H3 Z"/>'],
];

// Answer marker: a shape instead of 1–4, so numeric answers do not clash with the label.
export function shapeEl(index) {
  const [label, path] = SHAPES[index];
  const node = el('span', { class: 'num shape', attrs: { role: 'img', 'aria-label': label } });
  node.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true">${path}</svg>`;
  return node;
}
