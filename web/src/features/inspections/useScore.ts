import { useTranslation } from 'react-i18next';

/** All points of a form or a round. */
export const FULL_SCORE = 100;
/** The server gives the score with two places. */
const SCORE_PLACES = 2;

/** Writes a score as a share of all points, in the language of the person. */
export function useScore() {
  const { i18n } = useTranslation();
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: SCORE_PLACES });
  return (score: number) => percent.format(score / FULL_SCORE);
}
