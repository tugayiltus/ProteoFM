import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { SecondFactorField } from '../../shell/SecondFactorField';
import { MIN_PASSWORD_LENGTH } from '../../shell/passwordPolicy';
import { secondFactorOf, type SecondFactor } from '../../shell/secondFactorOf';
import { useForm } from '../../shell/useForm';
import { readCode } from '../invitations/invitationLink';
import { useRegistrationPreview, useStartOnboarding } from './onboarding';

function NewAccountForm({ code }: { code: string }) {
  const { t } = useTranslation();
  const start = useStartOnboarding();
  const form = useForm({
    initial: { displayName: '', password: '' },
    required: ['displayName', 'password'],
    submit: async ({ displayName, password }) => {
      await unwrap(api.POST('/api/v1/registration/confirm', {
        body: { code, displayName: displayName.trim(), password, mfaCode: null, recoveryCode: null },
      }));
      await start();
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <Text type="body">{t('join.accountIntro')}</Text>
        <TextInput {...form.field('displayName')} label={t('invitations.name')} autoComplete="name" size="lg" />
        <TextInput
          {...form.field('password')}
          label={t('field.password')}
          description={t('field.newPasswordHelp', { count: MIN_PASSWORD_LENGTH })}
          type="password"
          autoComplete="new-password"
          size="lg"
        />
        <Button label={t('common.continue')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

/** The mailbox alone does not open an account that exists. Its password and its second factor are asked for as at the sign-in. */
function KnownAccountForm({ code }: { code: string }) {
  const { t } = useTranslation();
  const start = useStartOnboarding();
  const [factor, setFactor] = useState<SecondFactor>();
  const form = useForm({
    initial: { password: '', code: '', recoveryCode: '' },
    required: ['password', ...(factor ? [factor] : [])],
    submit: async ({ password, ...values }) => {
      const second = secondFactorOf(values);
      try {
        await unwrap(api.POST('/api/v1/registration/confirm', {
          body: { code, displayName: null, password, mfaCode: second.code, recoveryCode: second.recoveryCode },
        }));
      } catch (error) {
        if (error instanceof ApiError && error.code === 'auth.mfa_required') {
          setFactor('code');
          return;
        }

        throw error;
      }

      await start();
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <Text type="body">{t(factor ? 'signIn.codeIntro' : 'onboarding.knownIntro')}</Text>
        {factor
          ? <SecondFactorField form={form} kind={factor} onKindChange={setFactor} hasAutoFocus />
          : (
            <TextInput {...form.field('password')} label={t('field.password')} type="password" autoComplete="current-password" size="lg" />
          )}
        <Button label={t('common.continue')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        <Link href="/forgot-password">{t('signIn.forgot')}</Link>
      </VStack>
    </form>
  );
}

function Confirmation({ code }: { code: string }) {
  const { t } = useTranslation();
  const { data, error } = useRegistrationPreview(code);
  if (error) {
    return (
      <>
        <ProblemBanner error={error} />
        <Link href="/register">{t('onboarding.newMail')}</Link>
      </>
    );
  }

  if (!data) {
    return <Spinner label={t('common.loading')} />;
  }

  return (
    <>
      <Text type="body">{t('onboarding.confirmed', { email: data.email })}</Text>
      {data.hasAccount ? <KnownAccountForm code={code} /> : <NewAccountForm code={code} />}
    </>
  );
}

/** What the link in the email opens: the address is proven, now the account follows. */
export default function ConfirmRegistrationPage() {
  const { t } = useTranslation();
  const code = readCode(useLocation().hash);
  return (
    <PublicPage title={t('onboarding.registerTitle')}>
      {code
        ? <Confirmation key={code} code={code} />
        : <Banner status="warning" container="card" title={t('onboarding.linkMissing')} />}
    </PublicPage>
  );
}
