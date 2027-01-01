import { Selector } from '@astryxdesign/core/Selector';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import type { AttributeItem } from '../categories/categories';
import { DayInput } from './DayInput';
import { swapSeparators } from './numbers';

interface Props {
  attribute: AttributeItem;
  input: ReturnType<Form<string>['field']>;
  /** Tells whether a date holds a text that is no day. */
  onEntryErrorChange: (error: object | null) => void;
}

/** One value of an asset, with the input that fits its kind. */
export function AttributeField({ attribute: { type, label, unit, options }, input, onEntryErrorChange }: Props) {
  const { t, i18n } = useTranslation();
  const name = unit ? `${label} (${unit})` : label;
  if (type === 'Date') {
    return <DayInput label={name} input={input} onEntryErrorChange={onEntryErrorChange} />;
  }

  if (type === 'Boolean' || type === 'Choice') {
    const choices = type === 'Choice'
      ? options.map((option) => ({ value: option, label: option }))
      : [{ value: 'true', label: t('common.yes') }, { value: 'false', label: t('common.no') }];
    return (
      <Selector
        {...input}
        label={name}
        value={input.value || null}
        placeholder={t('common.choose')}
        options={choices}
        onChange={(value) => input.onChange(value ?? '')}
        hasClear
      />
    );
  }

  if (type === 'Number') {
    const { status } = input;
    // The server only says that the value does not fit. For a number that means that it is none.
    const isNoNumber = status !== undefined && input.value.trim() !== '';
    return (
      <TextInput
        {...input}
        label={name}
        inputMode="decimal"
        value={swapSeparators(input.value, i18n.language)}
        onChange={(typed) => input.onChange(swapSeparators(typed, i18n.language))}
        {...(isNoNumber && { status: { ...status, message: t('fieldError.number') } })}
      />
    );
  }

  return <TextInput {...input} label={name} />;
}
