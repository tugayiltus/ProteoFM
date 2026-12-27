import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { isAnswer, type Answer } from '../procedures/answers';
import { isOfType, type Field } from '../procedures/definition';
import { readOptions, readOriginal, type ReadPart } from '../procedures/readPart';

/** Writes an answer in words, for a person who reads it. A file is shown beside its question, so it has no words. */
export function useAnswerText() {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
  return (field: Field, answer: Answer, read: ReadPart = readOriginal): string => {
    const number = (value: number) => new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 20 }).format(value);
    if (isAnswer(answer, 'notApplicable')) {
      return t('inspections.notApplicableBecause', { reason: answer.reason });
    }

    if (isAnswer(answer, 'boolean')) {
      return t(answer.value ? 'common.yes' : 'common.no');
    }

    if (isAnswer(answer, 'number')) {
      const unit = isOfType(field, 'number') && field.unit ? ` ${field.unit}` : '';
      return `${number(answer.value)}${unit}`;
    }

    if (isAnswer(answer, 'choice')) {
      return readOptions(field, read).filter(({ id }) => answer.optionIds.includes(id)).map(({ text }) => text).join(', ');
    }

    if (isAnswer(answer, 'date')) {
      return day(answer.value);
    }

    if (isAnswer(answer, 'place')) {
      const { latitude, longitude, accuracyMeters = null } = answer;
      const place = t('inspections.placeIs', { latitude: number(latitude), longitude: number(longitude) });
      return accuracyMeters === null ? place : `${place} ${t('inspections.accuracy', { meters: number(Math.round(accuracyMeters)) })}`;
    }

    return isAnswer(answer, 'text') ? answer.value : '';
  };
}
