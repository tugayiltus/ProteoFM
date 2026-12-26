import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { useForm } from '../../shell/useForm';
import { readCode } from './invitationLink';

/** An account needs an email address. The invitation goes there and is accepted like every other one. */
function AddressForm({ code }: { code: string }) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { email: '' },
    required: ['email'],
    submit: ({ email }) => unwrap(api.POST('/api/v1/invitations/address', { body: { code, email: email.trim() } })),
  });
  if (form.isDone) {
    return <Done text={t('invitations.phoneSent')} />;
  }

  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <Text type="body">{t('invitations.phoneIntro')}</Text>
        <TextInput {...form.field('email')} label={t('invitations.address')} type="email" autoComplete="email" size="lg" />
        <Button label={t('join.sendMail')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

/** What the link in a text message opens. */
export default function PhoneInvitationPage() {
  const { t } = useTranslation();
  const code = readCode(useLocation().hash);
  return (
    <PublicPage title={t('invitations.acceptTitle')}>
      {code
        ? <AddressForm key={code} code={code} />
        : <Banner status="warning" container="card" title={t('invitations.phoneLinkMissing')} />}
    </PublicPage>
  );
}
