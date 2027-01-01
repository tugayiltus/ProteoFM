import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SecondFactorField } from '../../shell/SecondFactorField';
import { secondFactorOf, type SecondFactor } from '../../shell/secondFactorOf';
import { useForm } from '../../shell/useForm';

type Credentials = components['schemas']['Credentials'];

export interface Confirmation extends Credentials { login: string; directoryPassword: string }

export interface ConfirmFormProps {
  hasSecondFactor: boolean;
  /** The name of a directory whose own user name and password are needed as well. */
  directory?: string | undefined;
  /** The name of the last button: what it does, and not only "Continue". */
  action: string;
  /** Whether that step cannot be taken back. */
  isDestructive?: boolean;
  /** Off where a warning above the form has the focus, so that it is read first. */
  hasAutoFocus?: boolean;
  onConfirm: (confirmation: Confirmation) => Promise<unknown>;
  onCancel: () => void;
}

/** Asks for the password, and the second factor if there is one, before something important changes. */
export function ConfirmForm({ hasSecondFactor, directory, action, isDestructive = false, hasAutoFocus = true, onConfirm, onCancel }: ConfirmFormProps) {
  const { t } = useTranslation();
  const title = useId();
  const [factor, setFactor] = useState<SecondFactor>('code');
  const form = useForm({
    initial: { login: '', directoryPassword: '', password: '', code: '', recoveryCode: '' },
    required: [
      ...(directory ? ['login' as const, 'directoryPassword' as const] : []),
      'password',
      ...(hasSecondFactor ? [factor] : []),
    ],
    submit: (values) => onConfirm({
      login: values.login.trim(),
      directoryPassword: values.directoryPassword,
      password: values.password,
      ...secondFactorOf(values),
    }),
  });
  return (
    <form aria-labelledby={title} {...form.formProps}>
      <VStack gap={4}>
        <Heading level={4} accessibilityLevel={3} id={title}>{t('security.confirmTitle')}</Heading>
        <ProblemBanner error={form.error} />
        {directory && (
          <>
            <TextInput {...form.field('login')} label={t('field.directoryLogin')} autoComplete="off" hasAutoFocus={hasAutoFocus} />
            <TextInput
              {...form.field('directoryPassword')}
              label={t('field.directoryPassword', { name: directory })}
              type="password"
              autoComplete="off"
            />
          </>
        )}
        <TextInput
          {...form.field('password')}
          label={t('field.password')}
          type="password"
          autoComplete="current-password"
          hasAutoFocus={hasAutoFocus && !directory}
        />
        {hasSecondFactor && <SecondFactorField form={form} kind={factor} onKindChange={setFactor} />}
        <HStack gap={2} wrap="wrap">
          <Button label={action} type="submit" variant={isDestructive ? 'destructive' : 'primary'} isLoading={form.isPending} />
          <Button label={t('common.cancel')} variant="ghost" onClick={onCancel} />
        </HStack>
      </VStack>
    </form>
  );
}
