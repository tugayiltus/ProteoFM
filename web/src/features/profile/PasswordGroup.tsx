import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, forgetToken, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SecondFactorField } from '../../shell/SecondFactorField';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { MIN_PASSWORD_LENGTH } from '../../shell/passwordPolicy';
import { secondFactorOf, type SecondFactor } from '../../shell/secondFactorOf';
import { useForm } from '../../shell/useForm';
import { securityKey, type AccountSecurity } from './security';

function PasswordForm({ hasSecondFactor }: { hasSecondFactor: boolean }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const [factor, setFactor] = useState<SecondFactor>('code');
  const form = useForm({
    initial: { currentPassword: '', newPassword: '', code: '', recoveryCode: '' },
    required: ['currentPassword', 'newPassword', ...(hasSecondFactor ? [factor] : [])],
    submit: async (values) => {
      await unwrap(api.PUT('/api/v1/profile/password', {
        body: { currentPassword: values.currentPassword, newPassword: values.newPassword, ...secondFactorOf(values) },
      }));
      forgetToken();
      form.clear();
      await client.invalidateQueries({ queryKey: securityKey });
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4}>
        <ProblemBanner error={form.error} />
        {form.isDone && <Done text={t('security.passwordChanged')} />}
        <TextInput
          {...form.field('currentPassword')}
          label={t('field.currentPassword')}
          type="password"
          autoComplete="current-password"
        />
        <TextInput
          {...form.field('newPassword')}
          label={t('field.newPassword')}
          description={t('field.newPasswordHelp', { count: MIN_PASSWORD_LENGTH })}
          type="password"
          autoComplete="new-password"
        />
        {hasSecondFactor && <SecondFactorField form={form} kind={factor} onKindChange={setFactor} />}
        <HStack><Button label={t('security.changePassword')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

export function PasswordGroup({ security }: { security: AccountSecurity }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('security.passwordTitle')} help={t('security.passwordHelp')}>
      {security.hasPassword
        ? <PasswordForm hasSecondFactor={security.mfaEnabled} />
        : <Text type="body">{t('security.noPassword')}</Text>}
    </SettingsGroup>
  );
}
