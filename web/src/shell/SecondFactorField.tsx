import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { SecondFactor } from './secondFactorOf';
import type { Form } from './useForm';

type SecondFactorForm = Pick<Form<SecondFactor>, 'field' | 'set'>;

interface Props {
  form: SecondFactorForm;
  kind: SecondFactor;
  onKindChange: (kind: SecondFactor) => void;
  hasAutoFocus?: boolean;
}

/** The code of the authenticator app, or a recovery code instead of it. */
export function SecondFactorField({ form, kind, onKindChange, hasAutoFocus = false }: Props) {
  const { t } = useTranslation();
  const isCode = kind === 'code';
  const change = () => {
    form.set(kind, '');
    onKindChange(isCode ? 'recoveryCode' : 'code');
  };
  return (
    <>
      <TextInput
        key={kind}
        {...form.field(kind)}
        label={t(`field.${kind}`)}
        autoComplete={isCode ? 'one-time-code' : 'off'}
        inputMode={isCode ? 'numeric' : 'text'}
        hasAutoFocus={hasAutoFocus}
      />
      <HStack><Button label={t(isCode ? 'signIn.useRecovery' : 'signIn.useCode')} variant="ghost" onClick={change} /></HStack>
    </>
  );
}
