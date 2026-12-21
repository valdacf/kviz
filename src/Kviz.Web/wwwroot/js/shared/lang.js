// Quiz languages (03-architektura.md §4): question.text/answers are in languages[0],
// question.translations[lang] holds the others.
const LABELS = { cs: 'CZ', en: 'EN', sk: 'SK', de: 'DE', fr: 'FR' };

export const langLabel = (lang) => LABELS[lang] ?? lang.toUpperCase();

export const quizLanguages = (state) => state?.quiz?.languages ?? ['cs'];

export function localized(q, lang) {
  const t = lang ? q.translations?.[lang] : null;
  return { text: t?.text ?? q.text, answers: t?.answers ?? q.answers };
}

// Texts in every quiz language except the primary one, in quiz order.
export function secondaryTexts(state, q) {
  return quizLanguages(state).slice(1).map((lang) => localized(q, lang));
}

// Yes/no: 0 = NO in red with a cross, 1 = YES in green with a circle.
export function answerColorClass(q, index) {
  if (q?.kind === 'yesno') return index === 0 ? 'ans--1' : 'ans--4';
  return `ans--${index + 1}`;
}

export const answerCount = (q) => (q?.kind === 'yesno' ? 2 : 4);
