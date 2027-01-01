import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { useRegistrationStatus } from '../onboarding/onboarding';
import type { Identity, Provider } from './SignInPage';

interface Props {
  organization: string;
  email: string;
  onFound: (identity: Identity, providers: Provider[]) => void;
}

/** Asks for the organization and the email address. The answer never tells whether the account exists. */
export function IdentityStep({ organization, email, onFound }: Props) {
  const { t } = useTranslation();
  const { data: registration } = useRegistrationStatus();
  const form = useForm({
    initial: { organization, email },
    required: ['organization', 'email'],
    submit: async (values) => {
      const identity = { organization: values.organization.trim(), email: values.email.trim() };
      const { providers } = await unwrap(api.POST('/api/v1/auth/providers/discover', { body: identity }));
      onFound(identity, providers);
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <TextInput
          {...form.field('organization')}
          label={t('field.organization')}
          description={t('field.organizationHelp')}
          autoComplete="organization"
          size="lg"
        />
        <TextInput {...form.field('email')} label={t('field.email')} type="email" autoComplete="username" size="lg" />
        <Button label={t('common.continue')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        <Link href="/forgot-password">{t('signIn.forgot')}</Link>
        <Link href="/verify-email">{t('signIn.confirmEmail')}</Link>
        <Link href="/invitations">{t('invitations.openTitle')}</Link>
        {registration?.isOpen && <Link href="/register">{t('onboarding.registerTitle')}</Link>}
      </VStack>
    </form>
  );
}
