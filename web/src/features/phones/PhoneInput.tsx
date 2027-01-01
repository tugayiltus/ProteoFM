import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { ContactButton } from './ContactButton';

type Props = ReturnType<Form<string>['field']> & {
  /** "tel" for the own number of the person, "off" for that of somebody else. */
  autoComplete: 'tel' | 'off';
  /** What else the person has to know about the number. */
  help?: string;
  hasContacts?: boolean;
  size?: 'md' | 'lg';
};

/** A phone number with its country. The server brings each usual spelling into one form. */
export function PhoneInput({ help, hasContacts = false, size = 'md', ...field }: Props) {
  const { t } = useTranslation();
  const phone = useRef<HTMLInputElement>(null);
  return (
    <>
      <TextInput
        {...field}
        ref={phone}
        label={t('phone.number')}
        description={[t('phone.numberHelp'), help].filter(Boolean).join(' ')}
        type="tel"
        size={size}
      />
      {hasContacts && <ContactButton phone={phone} onNumber={field.onChange} />}
    </>
  );
}
