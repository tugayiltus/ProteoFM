import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { useAccount, useSession, type Account } from '../../api/session';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { AskButton } from './AskButton';
import { JoinFrame } from './JoinFrame';
import { signInPath } from './joinLink';

function GuestStep({ code }: { code: string }) {
  const { t, i18n } = useTranslation();
  const form = useForm({
    initial: { email: '' },
    required: ['email'],
    submit: ({ email }) => unwrap(api.POST('/api/v1/join/account', { body: { code, email: email.trim(), language: i18n.language } })),
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        {form.isDone && <Done text={t('join.mailSent')} />}
        <Text type="body">{t('join.emailIntro')}</Text>
        <TextInput {...form.field('email')} label={t('invitations.address')} type="email" autoComplete="email" size="lg" />
        <Button label={t('join.sendMail')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        <Link href={signInPath(code)}>{t('invitations.haveAccount')}</Link>
      </VStack>
    </form>
  );
}

function MemberStep({ code, account }: { code: string; account: Account }) {
  const { t } = useTranslation();
  const { signOut } = useSession();
  const [isAsked, setIsAsked] = useState(false);
  const leave = useMutation({ mutationFn: () => signOut(account) });
  if (isAsked) {
    return (
      <>
        <Done text={t('join.asked')} />
        <Link href="/">{t('common.toStart')}</Link>
      </>
    );
  }

  return (
    <VStack gap={4} hAlign="stretch">
      <Text type="body">{t('invitations.signedInAs', { email: account.user.email })}</Text>
      <AskButton code={code} onAsked={() => setIsAsked(true)} />
      <ProblemBanner error={leave.error} />
      <Button label={t('common.signOut')} variant="ghost" isLoading={leave.isPending} onClick={() => leave.mutate()} />
    </VStack>
  );
}

function Step({ code }: { code: string }) {
  const { t } = useTranslation();
  const { data: account, error, refetch, isFetching } = useAccount();
  if (error) {
    return (
      <ProblemBanner
        error={error}
        endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
      />
    );
  }

  if (account === undefined) {
    return <Spinner label={t('common.loading')} />;
  }

  return account === null ? <GuestStep code={code} /> : <MemberStep code={code} account={account} />;
}

/** What a shared link or its QR code opens. */
export default function JoinPage() {
  return <JoinFrame renderStep={(code) => <Step code={code} />} />;
}
