import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { MIN_PASSWORD_LENGTH } from '../../shell/passwordPolicy';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { readAccountLink, signInTo, type AccountLink } from './accountLink';

function NewPasswordForm({ link }: { link: AccountLink }) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { newPassword: '' },
    required: ['newPassword'],
    submit: ({ newPassword }) => unwrap(api.POST('/api/v1/auth/password/reset', { body: { ...link, newPassword } })),
  });
  useFocusAfter(form.isPending);
  if (form.isDone) {
    return (
      <>
        <Done text={t('reset.done')} />
        <Link href={signInTo(link.organization)}>{t('forgot.backToSignIn')}</Link>
      </>
    );
  }

  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <TextInput
          {...form.field('newPassword')}
          label={t('field.newPassword')}
          description={t('field.newPasswordHelp', { count: MIN_PASSWORD_LENGTH })}
          type="password"
          autoComplete="new-password"
          size="lg"
        />
        <Button label={t('reset.submit')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        <Link href="/forgot-password">{t('reset.newLink')}</Link>
      </VStack>
    </form>
  );
}

export default function ResetPasswordPage() {
  const { t } = useTranslation();
  const link = readAccountLink(useLocation().hash);
  return (
    <PublicPage title={t('reset.title')}>
      {link
        ? <NewPasswordForm key={link.token} link={link} />
        : (
          <>
            <Banner status="warning" container="card" title={t('reset.linkMissing')} />
            <Link href="/forgot-password">{t('reset.newLink')}</Link>
          </>
        )}
    </PublicPage>
  );
}
