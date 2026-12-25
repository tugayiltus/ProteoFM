import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { useAccount, useSession, type Account } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { MIN_PASSWORD_LENGTH } from '../../shell/passwordPolicy';
import { useForm } from '../../shell/useForm';
import { readCode, signInPath } from './invitationLink';

interface AnswerProps { code: string; onJoined: () => Promise<void> }

/** The account is made and signed in by the same request. */
function NewAccountForm({ code, onJoined }: AnswerProps) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { displayName: '', password: '' },
    required: ['displayName', 'password'],
    submit: async ({ displayName, password }) => {
      await unwrap(api.POST('/api/v1/invitations/accept', { body: { code, displayName: displayName.trim(), password } }));
      await onJoined();
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <Text type="body">{t('invitations.acceptIntro')}</Text>
        <TextInput {...form.field('displayName')} label={t('invitations.name')} autoComplete="name" size="lg" />
        <TextInput
          {...form.field('password')}
          label={t('field.password')}
          description={t('field.newPasswordHelp', { count: MIN_PASSWORD_LENGTH })}
          type="password"
          autoComplete="new-password"
          size="lg"
        />
        <Button label={t('invitations.create')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
        <Link href={signInPath(code)}>{t('invitations.haveAccount')}</Link>
      </VStack>
    </form>
  );
}

function JoinForm({ code, account, onJoined }: AnswerProps & { account: Account }) {
  const { t } = useTranslation();
  const { signOut } = useSession();
  // The code works only once. When the change of the organization fails, only that is tried again.
  const [joined, setJoined] = useState<string>();
  const join = useMutation({
    mutationFn: async () => {
      const organizationId = joined
        ?? (await unwrap(api.POST('/api/v1/invitations/accept', { body: { code, displayName: null, password: null } }))).organizationId;
      setJoined(organizationId);
      await unwrap(api.POST('/api/v1/auth/organization', { body: { organizationId } }));
      await onJoined();
    },
  });
  const leave = useMutation({ mutationFn: () => signOut(account) });
  return (
    <VStack gap={4} hAlign="stretch">
      <ProblemBanner error={join.error ?? leave.error} />
      <Text type="body">{t('invitations.signedInAs', { email: account.user.email })}</Text>
      <Button label={t('invitations.join')} variant="primary" size="lg" isLoading={join.isPending} onClick={() => join.mutate()} />
      <Button label={t('common.signOut')} variant="ghost" isLoading={leave.isPending} onClick={() => leave.mutate()} />
    </VStack>
  );
}

function Answer({ code }: { code: string }) {
  const { t } = useTranslation();
  const { enter } = useSession();
  const { data: account, error, refetch, isFetching } = useAccount();
  // The new session is read before the overview opens. The page must not offer to join once more meanwhile.
  const [isJoined, setIsJoined] = useState(false);
  const onJoined = () => {
    setIsJoined(true);
    return enter('/');
  };
  if (error) {
    return (
      <ProblemBanner
        error={error}
        endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
      />
    );
  }

  if (isJoined || account === undefined) {
    return <Spinner label={t('common.loading')} />;
  }

  return account === null
    ? <NewAccountForm code={code} onJoined={onJoined} />
    : <JoinForm code={code} account={account} onJoined={onJoined} />;
}

/** What the link of an invitation opens. */
export default function AcceptInvitationPage() {
  const { t } = useTranslation();
  const code = readCode(useLocation().hash);
  return (
    <PublicPage title={t('invitations.acceptTitle')}>
      {code
        ? <Answer key={code} code={code} />
        : (
          <>
            <Banner status="warning" container="card" title={t('invitations.linkMissing')} />
            <Link href="/invitations">{t('invitations.paste')}</Link>
          </>
        )}
    </PublicPage>
  );
}
