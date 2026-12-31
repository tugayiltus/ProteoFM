import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { FileInput } from '@astryxdesign/core/FileInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { usePartErrors } from '../../shell/usePartErrors';
import { DayInput } from '../assets/DayInput';
import { FormTexts } from './FormTexts';
import { isAnswer, type Answer, type FieldState } from './answers';
import { isOfType, type Field, type FieldOf } from './definition';
import { readInstructions, readLabel, readOptions, type ReadPart } from './readPart';
import { limited, LONGEST } from './textLimits';

/** What stands in the inputs of a place or a file. The form keeps it, because it is more than the answer and a hidden field comes back with it. */
export interface Entry { latitude?: number | null; longitude?: number | null; file?: File | null }

interface Props<F extends Field = Field> {
  field: F;
  state: FieldState;
  answer: Answer | undefined;
  /** Whether a missing answer is already named. */
  isChecked: boolean;
  entry: Entry;
  /** The texts of the question as the person reads them. An answer never holds one of them. */
  read: ReadPart;
  onAnswer: (answer: Answer | null) => void;
  onEntry: (entry: Entry) => void;
  /** Tells whether a date, a number or a place holds a text that cannot be read. The answer before it stays then. */
  onEntryErrorChange?: (error: object | null) => void;
}

const HIGHEST_LATITUDE = 90;
const HIGHEST_LONGITUDE = 180;

interface Common { label: string; description?: string; isRequired: boolean; status?: { type: 'error' | 'warning'; message: string } }

/** A place counts as an answer when both of its numbers are there. */
function PlaceField({ field, entry, onAnswer, onEntry, onEntryErrorChange, common }: Props & { common: Common }) {
  const { t } = useTranslation();
  const watchPart = usePartErrors(onEntryErrorChange);
  const place = { latitude: entry.latitude ?? null, longitude: entry.longitude ?? null };
  const put = (next: typeof place) => {
    onEntry(next);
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
        value={place.latitude} onChange={(latitude) => put({ ...place, latitude })} onEntryErrorChange={watchPart('latitude')}
      />
      <NumberInput
        {...input} label={t('procedures.longitude')} min={-HIGHEST_LONGITUDE} max={HIGHEST_LONGITUDE} hasClear
        value={place.longitude} onChange={(longitude) => put({ ...place, longitude })} onEntryErrorChange={watchPart('longitude')}
      />
    </VStack>
  );
}

/** A file of the preview stays on the device. The server gets only its kind and its size. */
function FileField({ field, entry, onAnswer, onEntry, common }: Props<FieldOf<'photo'> | FieldOf<'signature'> | FieldOf<'sound'> | FieldOf<'file'>> & { common: Common }) {
  const choose = (next: File | null) => {
    onEntry({ file: next });
    onAnswer(next && { type: 'file', fieldId: field.id, fileId: crypto.randomUUID(), contentType: next.type, bytes: next.size });
  };
  return (
    <FileInput
      {...common}
      mode="input"
      accept={field.contentTypes.join(',')}
      value={entry.file ?? null}
      onChange={(next) => choose(Array.isArray(next) ? next[0] ?? null : next)}
    />
  );
}


/** One question of the form. Whether it is shown, required or wrong comes from the server alone. */
export function AnswerField(props: Props) {
  const { field, read } = props;
  const instructions = readInstructions(field, read);
  // The frame is always there: one that came with a translation would draw the inputs anew and lose what is half typed.
  return <FormTexts texts={[readLabel(field, read), ...(instructions ? [instructions] : [])]}><Question {...props} /></FormTexts>;
}

function Question(props: Props) {
  const { field, state, answer, isChecked, read, onAnswer, onEntryErrorChange } = props;
  const { t } = useTranslation();
  const statusOf = (): Common['status'] => {
    if (state.fault && (state.fault !== 'Missing' || isChecked)) {
      return { type: 'error', message: t(`procedures.answerFaults.${state.fault}`) };
    }

    return state.isOutsideExpected ? { type: 'warning', message: t('procedures.outsideExpected') } : undefined;
  };
  const status = statusOf();
  const description = readInstructions(field, read)?.text ?? '';
  const common: Common = {
    label: readLabel(field, read).text,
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
        {...(onEntryErrorChange && { onEntryErrorChange })}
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
        {readOptions(field, read).map(({ id, text, lang }) => <RadioListItem key={id} label={<span lang={lang}>{text}</span>} value={id} />)}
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
        {readOptions(field, read).map(({ id, text, lang }) => <CheckboxListItem key={id} label={<span lang={lang}>{text}</span>} value={id} />)}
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
        {...(onEntryErrorChange && { onEntryErrorChange })}
      />
    );
  }

  if (isOfType(field, 'place')) {
    return <PlaceField {...props} common={common} />;
  }

  if (isOfType(field, 'photo', 'signature', 'sound', 'file')) {
    return <FileField {...props} field={field} common={common} />;
  }

  if (isOfType(field, 'picture')) {
    return (
      <VStack gap={1}>
        <Text type="label">{common.label}</Text>
        {description && <Text type="supporting" color="secondary">{description}</Text>}
      </VStack>
    );
  }

  return (
    <TextInput
      {...common}
      {...limited({
        value: isAnswer(answer, 'text') ? answer.value : '',
        onChange: (value) => onAnswer(value ? { type: 'text', fieldId, value } : null),
      }, isOfType(field, 'barcode') ? LONGEST.barcode : LONGEST.textAnswer)}
    />
  );
}
