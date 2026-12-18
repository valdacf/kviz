// Login (02-design.md §4.2).
import { el } from '../../shared/ui.js';

export function createLogin({ error, onLogin }) {
  const input = el('input', {
    class: 'input login__input',
    dataset: { testid: 'login-token' },
    attrs: { type: 'password', autocomplete: 'current-password', placeholder: 'Token', 'aria-label': 'Token' },
  });
  const submit = el('button', {
    class: 'btn btn--primary login__submit',
    text: 'Pustit mě dál',
    dataset: { testid: 'login-submit' },
    attrs: { type: 'submit' },
  });
  const err = el('p', { class: 'login__error', dataset: { testid: 'login-error' } });

  function showError(text) {
    err.textContent = text;
    err.hidden = false;
    input.classList.remove('shake');
    void input.offsetWidth;
    input.classList.add('shake');
  }
  if (error) showError(error);
  else err.hidden = true;

  const form = el('form', {
    class: 'login__form',
    on: {
      submit: async (e) => {
        e.preventDefault();
        const token = input.value.trim();
        if (!token) {
          showError('Bez tokenu to nepůjde.');
          return;
        }
        submit.disabled = true;
        const res = await onLogin(token);
        submit.disabled = false;
        if (res !== true) {
          showError(res);
          input.select();
        }
      },
    },
  }, input, submit, err);

  const root = el('main', { class: 'login' },
    el('h1', { class: 'logo', text: 'KVÍZ' }),
    el('p', { class: 'login__tagline', text: '„Vstup jen pro kvízmastera“' }),
    form);

  requestAnimationFrame(() => input.focus());
  return { el: root };
}
