// Landing page: enter the 8-character game code and go to /run/{CODE}.
const ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const CODE_LENGTH = 8;

const form = document.getElementById('landing-form');
const input = document.getElementById('code');
const button = document.getElementById('go');
const error = document.getElementById('err');

function clean(raw) {
  return [...raw.toUpperCase()].filter((c) => ALPHABET.includes(c)).join('').slice(0, CODE_LENGTH);
}

input.addEventListener('input', () => {
  const value = clean(input.value);
  if (value !== input.value) input.value = value;
  button.disabled = value.length !== CODE_LENGTH;
  error.hidden = true;
});

form.addEventListener('submit', (e) => {
  e.preventDefault();
  const code = clean(input.value);
  if (code.length !== CODE_LENGTH) {
    error.textContent = 'Kód má 8 znaků.';
    error.hidden = false;
    return;
  }
  location.href = `/run/${code}`;
});
