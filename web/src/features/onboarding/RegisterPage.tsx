import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useRegistrationStatus } from './onboarding';

function AddressForm() {
  const { t, i18n } = useTranslation();
  const form = useForm({
    initial: { email: '' },
    required: ['email'],
    submit: ({ email }) => unwrap(api.POST('/api/v1/registration', { body: { email: email.trim(), locale: i18n.language } })),
  });
  useFocusAfter(form.isPending);
  if (form.isDone) {
    return (
      <VStack gap={4} hAlign="stretch">
        <Done text={t('onboarding.mailSent')} />
        <Text>{form.values.email.trim()}</Text>
        <Button label={t('signIn.change')} variant="ghost" onClick={form.reset} />
      </VStack>
    );
  }

  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <TextInput
          {...form.field('email')}
          label={t('field.email')}
          description={t('onboarding.emailHelp')}
          type="email"
          autoComplete="email"
          size="lg"
        />
        <Button label={t('onboarding.sendMail')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

/** The first step of a person without an organization: the email address. Nothing else is possible before it is confirmed. */
export default function RegisterPage() {
  const { t } = useTranslation();
  const { data, error } = useRegistrationStatus();
  return (
    <PublicPage title={t('onboarding.registerTitle')} intro={t('onboarding.registerIntro')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (data.isOpen ? <AddressForm /> : <Banner status="info" container="card" title={t('onboarding.closed')} />)}
      <Link href="/sign-in">{t('forgot.backToSignIn')}</Link>
    </PublicPage>
  );
}
