import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { FileInput } from '@astryxdesign/core/FileInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { DayInput } from '../assets/DayInput';
import { isAnswer, type Answer, type FieldState } from './answers';
import { isOfType, type Field, type FieldOf } from './definition';

interface Props<F extends Field = Field> {
  field: F;
  state: FieldState;
  answer: Answer | undefined;
  /** Whether a missing answer is already named. */
  isChecked: boolean;
  onAnswer: (answer: Answer | null) => void;
}

const HIGHEST_LATITUDE = 90;
const HIGHEST_LONGITUDE = 180;

interface Common { label: string; description?: string; isRequired: boolean; status?: { type: 'error' | 'warning'; message: string } }

/** A place counts as an answer when both of its numbers are there. */
function PlaceField({ field, answer, onAnswer, common }: Props & { common: Common }) {
  const { t } = useTranslation();
  const start = isAnswer(answer, 'place') ? answer : null;
  const [place, setPlace] = useState<{ latitude: number | null; longitude: number | null }>({ latitude: start?.latitude ?? null, longitude: start?.longitude ?? null });
  const put = (next: typeof place) => {
    setPlace(next);
    const { latitude, longitude } = next;
    onAnswer(latitude === null || longitude === null ? null : { type: 'place', fieldId: field.id, latitude, longitude });
  };
  const { label, description, ...input } = common;
  return (
    <VStack gap={2} role="group" aria-label={label}>
      <Text type="label">{label}</Text>
      {description && <Text type="supporting" color="secondary">{description}</Text>}
      <NumberInput
        {...input} label={t('procedures.latitude')} min={-HIGHEST_LATITUDE} max={HIGHEST_LATITUDE} hasClear
        value={place.latitude} onChange={(latitude) => put({ ...place, latitude })}
      />
      <NumberInput
        {...input} label={t('procedures.longitude')} min={-HIGHEST_LONGITUDE} max={HIGHEST_LONGITUDE} hasClear
        value={place.longitude} onChange={(longitude) => put({ ...place, longitude })}
      />
    </VStack>
  );
}

/** A file of the preview stays on the device. The server gets only its kind and its size. */
function FileField({ field, onAnswer, common }: Props<FieldOf<'photo'> | FieldOf<'signature'> | FieldOf<'sound'> | FieldOf<'file'>> & { common: Common }) {
  const [file, setFile] = useState<File | null>(null);
  const choose = (next: File | null) => {
    setFile(next);
    onAnswer(next && { type: 'file', fieldId: field.id, fileId: crypto.randomUUID(), contentType: next.type, bytes: next.size });
  };
  return (
    <FileInput
      {...common}
      mode="input"
      accept={field.contentTypes.join(',')}
      value={file}
      onChange={(next) => choose(Array.isArray(next) ? next[0] ?? null : next)}
    />
  );
}

/** One question of the form. Whether it is shown, required or wrong comes from the server alone. */
export function AnswerField({ field, state, answer, isChecked, onAnswer }: Props) {
  const { t } = useTranslation();
  const statusOf = (): Common['status'] => {
    if (state.fault && (state.fault !== 'Missing' || isChecked)) {
      return { type: 'error', message: t(`procedures.answerFaults.${state.fault}`) };
    }

    return state.isOutsideExpected ? { type: 'warning', message: t('procedures.outsideExpected') } : undefined;
  };
  const status = statusOf();
  const description = field.instructions ?? '';
  const common: Common = {
    label: field.itemCode ? `${field.itemCode} ${field.label}` : field.label,
    isRequired: state.isRequired,
    ...(description && { description }),
    ...(status && { status }),
  };
  const fieldId = field.id;
  if (isOfType(field, 'number', 'score')) {
    return (
      <NumberInput
        {...common}
        value={isAnswer(answer, 'number') ? answer.value : null}
        hasClear
        {...(isOfType(field, 'number') ? field.unit && { units: field.unit } : { isIntegerOnly: true })}
        onChange={(value) => onAnswer(value === null ? null : { type: 'number', fieldId, value })}
      />
    );
  }

  if (isOfType(field, 'checkbox')) {
    return (
      <CheckboxInput
        {...common}
        value={isAnswer(answer, 'boolean') && answer.value}
        onChange={(value) => onAnswer({ type: 'boolean', fieldId, value })}
      />
    );
  }

  if (isOfType(field, 'yesNo')) {
    const given = isAnswer(answer, 'boolean') ? answer.value : null;
    return (
      <RadioList {...common} value={given === null ? '' : String(given)} onChange={(value) => onAnswer({ type: 'boolean', fieldId, value: value === 'true' })}>
        <RadioListItem label={t('common.yes')} value="true" />
        <RadioListItem label={t('common.no')} value="false" />
      </RadioList>
    );
  }

  if (isOfType(field, 'singleChoice')) {
    return (
      <RadioList {...common} value={isAnswer(answer, 'choice') ? answer.optionIds[0] ?? '' : ''} onChange={(id) => onAnswer({ type: 'choice', fieldId, optionIds: [id] })}>
        {field.options.map(({ id, label }) => <RadioListItem key={id} label={label} value={id} />)}
      </RadioList>
    );
  }

  if (isOfType(field, 'multipleChoice')) {
    return (
      <CheckboxList
        {...common}
        value={isAnswer(answer, 'choice') ? answer.optionIds : []}
        onChange={(optionIds) => onAnswer(optionIds.length > 0 ? { type: 'choice', fieldId, optionIds } : null)}
      >
        {field.options.map(({ id, label }) => <CheckboxListItem key={id} label={label} value={id} />)}
      </CheckboxList>
    );
  }

  if (isOfType(field, 'date')) {
    const { label, description: help, ...input } = common;
    return (
      <DayInput
        label={label}
        {...(help && { description: help })}
        input={{
          ...input,
          status: status?.type === 'error' ? { type: 'error', message: status.message } : undefined,
          value: isAnswer(answer, 'date') ? answer.value : '',
          onChange: (value) => onAnswer(value ? { type: 'date', fieldId, value } : null),
        }}
      />
    );
  }

  if (isOfType(field, 'place')) {
    return <PlaceField field={field} state={state} answer={answer} isChecked={isChecked} onAnswer={onAnswer} common={common} />;
  }

  if (isOfType(field, 'photo', 'signature', 'sound', 'file')) {
    return <FileField field={field} state={state} answer={answer} isChecked={isChecked} onAnswer={onAnswer} common={common} />;
  }

  if (isOfType(field, 'picture')) {
    return <Text>{common.label}</Text>;
  }

  return (
    <TextInput
      {...common}
      value={isAnswer(answer, 'text') ? answer.value : ''}
      onChange={(value) => onAnswer(value ? { type: 'text', fieldId, value } : null)}
    />
  );
}
