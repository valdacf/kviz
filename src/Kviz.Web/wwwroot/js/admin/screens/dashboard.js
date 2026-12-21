// Dashboard (02-design.md §4.3).
import { langLabel } from '../../shared/lang.js';
import { el } from '../../shared/ui.js';
import { plural } from '../util.js';

export function createDashboard({ fetchQuizzes, onStart, onLogout }) {
  const grid = el('div', { class: 'dash__grid' });
  const status = el('p', { class: 'dash__status', text: 'Načítám kvízy…' });

  const root = el('main', { class: 'dash' },
    el('header', { class: 'dash__head' },
      el('h1', { class: 'logo logo--s', text: 'KVÍZ' }),
      el('button', {
        class: 'btn btn--ghost',
        text: 'Odhlásit',
        dataset: { testid: 'logout' },
        attrs: { type: 'button' },
        on: { click: onLogout },
      })),
    el('h2', { class: 'dash__title', text: 'Co dneska hrajeme?' }),
    status,
    grid);

  function card(q, i) {
    const tilt = i % 2 === 0 ? -1 : 1;
    const body = [
      el('h3', { class: 'qcard__title', text: q.title }),
      q.description ? el('p', { class: 'qcard__desc', text: q.description }) : null,
    ];
    if (q.valid) {
      const mins = Math.max(1, Math.round((q.questionCount * 55) / 60));
      body.push(el('p', {
        class: 'qcard__meta',
        text: `${q.questionCount} ${plural(q.questionCount, 'otázka', 'otázky', 'otázek')} · ~${mins} min`
          + ((q.languages?.length ?? 1) > 1 ? ` · ${q.languages.map(langLabel).join('/')}` : ''),
      }));
      const btn = el('button', {
        class: 'btn btn--primary qcard__start',
        text: 'Spustit',
        dataset: { testid: 'quiz-start' },
        attrs: { type: 'button' },
        on: {
          click: async () => {
            btn.disabled = true;
            await onStart(q.slug);
            btn.disabled = false;
          },
        },
      });
      body.push(btn);
    } else {
      body.push(el('p', { class: 'qcard__error', text: `⚠ chyba: ${q.error ?? 'kvíz nejde načíst'}` }));
    }
    const c = el('article', {
      class: ['card', 'qcard', 'pop-in', !q.valid && 'qcard--invalid'],
      dataset: { testid: 'quiz-card', slug: q.slug, valid: String(q.valid) },
    }, ...body);
    c.style.setProperty('--tilt', `${tilt}deg`);
    c.style.setProperty('--pop-to', `${tilt}deg`);
    c.style.animationDelay = `${i * 60}ms`;
    // Drop the animation so :hover can straighten the card.
    c.addEventListener('animationend', () => c.classList.remove('pop-in'), { once: true });
    return c;
  }

  (async () => {
    const quizzes = await fetchQuizzes();
    if (!quizzes) return;
    if (quizzes.length === 0) {
      status.replaceChildren('Žádné kvízy. Nahraj nějaký do ', el('code', { text: 'data/kvizy/' }), ' a obnov stránku.');
      return;
    }
    status.hidden = true;
    grid.replaceChildren(...quizzes.map(card));
  })();

  return { el: root };
}
