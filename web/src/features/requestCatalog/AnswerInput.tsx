import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { FileInput } from '@astryxdesign/core/FileInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { usePartErrors } from '../../shell/usePartErrors';
import { DayInput } from '../assets/DayInput';
import { LARGEST_LATITUDE, LARGEST_LONGITUDE, type Answer, type FieldState } from './answers';
import { isOfType, LONGEST, type FormField } from './form';

const NO_ANSWER: Answer = {};

interface Props {
  field: FormField;
  state: FieldState;
  answer: Answer | undefined;
  /** Whether a missing answer is already named. */
  isChecked: boolean;
  /** What the server has found at this field. */
  refusal?: string | undefined;
  onAnswer: (answer: Answer | null) => void;
  /** Tells whether a date, a number or a place holds a text that cannot be read. The answer before it stays then. */
  onEntryErrorChange?: ((error: object | null) => void) | undefined;
}

/** The input for one field. It fits the kind of the field, and its rules come from the state. */
export function AnswerInput({ field, state, answer = NO_ANSWER, isChecked, refusal, onAnswer, onEntryErrorChange }: Props) {
  const { t, i18n } = useTranslation();
  const watchPart = usePartErrors(onEntryErrorChange);
  const fault = state.fault && (state.fault !== 'Missing' || isChecked) ? t(`requestCatalog.answerFaults.${state.fault}`) : refusal;
  const status = fault ? { type: 'error' as const, message: fault } : undefined;
  const { label } = field;
  const description = field.instructions || undefined;
  const common = { label, isRequired: state.isRequired, ...(description && { description }), ...(status && { status }) };

  if (isOfType(field, 'number', 'score')) {
    const numbers = new Intl.NumberFormat(i18n.language);
    const limits = t('requestCatalog.limits', { least: numbers.format(field.minimum), most: numbers.format(field.maximum) });
    return (
      <NumberInput
        {...common}
        description={description ? `${description} ${limits}` : limits}
        value={answer.number ?? null}
        hasClear
        {...(isOfType(field, 'number') ? field.unit && { units: field.unit } : { isIntegerOnly: true })}
        {...(onEntryErrorChange && { onEntryErrorChange })}
        onChange={(number) => onAnswer(number === null ? null : { number })}
      />
    );
  }

  if (isOfType(field, 'checkbox')) {
    return <CheckboxInput {...common} value={answer.yes ?? false} onChange={(yes) => onAnswer({ yes })} />;
  }

  if (isOfType(field, 'yesNo')) {
    return (
      <RadioList {...common} value={answer.yes === undefined ? '' : String(answer.yes)} onChange={(value) => onAnswer({ yes: value === 'true' })}>
        <RadioListItem label={t('common.yes')} value="true" />
        <RadioListItem label={t('common.no')} value="false" />
      </RadioList>
    );
  }

  if (isOfType(field, 'singleChoice')) {
    return (
      <RadioList {...common} value={answer.optionIds?.[0] ?? ''} onChange={(id) => onAnswer({ optionIds: [id] })}>
        {field.options.map((option) => <RadioListItem key={option.id} label={option.label} value={option.id} />)}
      </RadioList>
    );
  }

  if (isOfType(field, 'multipleChoice')) {
    return (
      <CheckboxList
        {...common}
        {...(status && { 'data-invalid': true })}
        value={answer.optionIds ?? []}
        onChange={(optionIds) => onAnswer(optionIds.length > 0 ? { optionIds } : null)}
      >
        {field.options.map((option) => <CheckboxListItem key={option.id} label={option.label} value={option.id} />)}
      </CheckboxList>
    );
  }

  if (isOfType(field, 'date')) {
    return (
      <DayInput
        label={label}
        {...(description && { description })}
        input={{ value: answer.date ?? '', isRequired: state.isRequired, status, onChange: (date) => onAnswer(date ? { date } : null) }}
        {...(onEntryErrorChange && { onEntryErrorChange })}
      />
    );
  }

  if (isOfType(field, 'place')) {
    const place = { latitude: answer.latitude ?? null, longitude: answer.longitude ?? null };
    const input = { isRequired: state.isRequired, ...(status && { status }) };
    return (
      <VStack gap={2} role="group" aria-label={label}>
        <Text type="label">{label}</Text>
        {description && <Text type="supporting" color="secondary">{description}</Text>}
        <NumberInput
          {...input} hasClear label={t('requestCatalog.latitude')} min={-LARGEST_LATITUDE} max={LARGEST_LATITUDE}
          value={place.latitude} onChange={(latitude) => onAnswer({ ...place, latitude })} onEntryErrorChange={watchPart('latitude')}
        />
        <NumberInput
          {...input} hasClear label={t('requestCatalog.longitude')} min={-LARGEST_LONGITUDE} max={LARGEST_LONGITUDE}
          value={place.longitude} onChange={(longitude) => onAnswer({ ...place, longitude })} onEntryErrorChange={watchPart('longitude')}
        />
      </VStack>
    );
  }

  if (isOfType(field, 'photo', 'signature', 'file')) {
    return (
      <FileInput
        {...common}
        mode="input"
        accept={field.contentTypes.join(',')}
        value={answer.file ?? null}
        onChange={(next) => {
          const file = Array.isArray(next) ? next[0] : next;
          onAnswer(file ? { file } : null);
        }}
      />
    );
  }

  // The server publishes no form for a request with a sound or a picture.
  if (isOfType(field, 'sound', 'picture')) {
    return <Text>{label}</Text>;
  }

  const input = { ...common, value: answer.text ?? '' };
  const keep = (longest: number) => (text: string) => onAnswer(text ? { text: text.slice(0, longest) } : null);
  return isOfType(field, 'barcode')
    ? <TextInput {...input} onChange={keep(LONGEST.barcode)} />
    : <TextArea {...input} onChange={keep(LONGEST.text)} maxLength={LONGEST.text} />;
}
