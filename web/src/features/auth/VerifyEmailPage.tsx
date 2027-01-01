import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { AccountMailForm } from './AccountMailForm';
import { readAccountLink, signInTo, type AccountLink } from './accountLink';

/** Confirms only after a click: some mail systems open every link of a mail by themselves. */
function ConfirmStep({ link }: { link: AccountLink }) {
  const { t } = useTranslation();
  const confirmation = useMutation({ mutationFn: () => unwrap(api.POST('/api/v1/auth/email/confirm', { body: link })) });
  useFocusAfter(confirmation.isPending);
  if (confirmation.isSuccess) {
    return (
      <>
        <Done text={t('verify.done')} />
        <Link href={signInTo(link.organization)}>{t('forgot.backToSignIn')}</Link>
      </>
    );
  }

  return (
    <>
      <ProblemBanner error={confirmation.error} />
      <Button
        label={t('verify.submit')}
        variant="primary"
        size="lg"
        isLoading={confirmation.isPending}
        onClick={() => confirmation.mutate()}
      />
      <Link href="/verify-email">{t('verify.resend')}</Link>
    </>
  );
}

export default function VerifyEmailPage() {
  const { t } = useTranslation();
  const link = readAccountLink(useLocation().hash);
  return (
    <PublicPage title={t('verify.title')} intro={t(link ? 'verify.intro' : 'verify.resendIntro')}>
      {link
        ? <ConfirmStep key={link.token} link={link} />
        : (
          <AccountMailForm
            submitLabel={t('verify.resend')}
            onSend={(body) => unwrap(api.POST('/api/v1/auth/email/request-confirmation', { body }))}
          />
        )}
    </PublicPage>
  );
}
