/** The id of the part of the page that holds a question, so that a list of open questions can lead to it. */
export const questionId = (fieldId: string) => `question-${fieldId}`;

/** Leads to a question. Its first input gets the focus, or the question itself when it has none. */
export function goToQuestion(fieldId: string) {
  const question = document.getElementById(questionId(fieldId));
  const input = question?.querySelector<HTMLElement>('input, textarea, button');
  question?.scrollIntoView({ block: 'start' });
  (input ?? question)?.focus({ preventScroll: true });
}
