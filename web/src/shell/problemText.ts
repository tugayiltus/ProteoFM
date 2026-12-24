import type { TFunction } from 'i18next';
import en from '../i18n/locales/en.json';

type ProblemKey = keyof typeof en.problem;

const isKnown = (key: string): key is ProblemKey => key in en.problem;

/** The sentence for a problem code of the server. */
export function problemText(t: TFunction, code: string): string {
  const key = code.replaceAll('.', '_');
  return t(`problem.${isKnown(key) ? key : 'unknown'}`);
}
