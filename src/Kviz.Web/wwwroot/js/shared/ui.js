export const AVATARS = ['🍺', '🍷', '🍸', '🍹', '🥃', '🍾', '☕', '🧃'];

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
  const i = ((player?.avatar ?? 0) % AVATARS.length + AVATARS.length) % AVATARS.length;
  return el('span', {
    class: ['avatar', `avatar--${i}`, sizeClass, player?.connected === false && 'is-off'],
    text: AVATARS[i],
  });
}
