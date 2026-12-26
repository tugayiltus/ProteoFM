import { useTranslation } from 'react-i18next';
import { anchorOf, spotOf, type Mark, type MarkPart } from './marks';

/** What a screen reader says about the marks. */
export function useMarkTexts() {
  const { t, i18n } = useTranslation();
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent' });
  return {
    nameOf: (mark: Mark, index: number) => t(`evidence.names.${mark.kind}`, { number: index + 1 }),
    describe: (mark: Mark) => {
      const color = t(`evidence.colors.${mark.color}`);
      return mark.kind === 'text'
        ? t('evidence.atText', { color, at: t(`evidence.spots.${spotOf(mark.at)}`), words: mark.words })
        : t('evidence.atLine', { color, from: t(`evidence.spots.${spotOf(mark.from)}`), to: t(`evidence.spots.${spotOf(mark.to)}`) });
    },
    placeOf: (mark: Mark, part: MarkPart) => {
      const { x, y } = anchorOf(mark, part);
      return t('evidence.movedTo', { across: percent.format(x), down: percent.format(y) });
    },
  };
}
