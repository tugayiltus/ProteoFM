import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { choiceOfDevice } from '../../i18n';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { MIN_PASSWORD_LENGTH } from '../../shell/passwordPolicy';
import { useForm } from '../../shell/useForm';
import { AskButton } from './AskButton';
import { JoinFrame } from './JoinFrame';

interface StepProps { code: string; onAsked: () => void }

function NewPersonForm({ code, onAsked }: StepProps) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { displayName: '', password: '' },
    required: ['displayName', 'password'],
    submit: async ({ displayName, password }) => {
      await unwrap(api.POST('/api/v1/join/request', {
        body: { code, displayName: displayName.trim(), password, language: choiceOfDevice() ?? undefined },
      }));
      onAsked();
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
        <Button label={t('join.ask')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

function Step({ code, hasAccount }: { code: string; hasAccount: boolean | null }) {
  const { t } = useTranslation();
  const [isAsked, setIsAsked] = useState(false);
  const onAsked = () => setIsAsked(true);
  if (isAsked) {
    return <Done text={t('join.asked')} />;
  }

  // Only the code of an email says whether there is an account. Another code proves no address.
  if (hasAccount === null) {
    return <Banner status="warning" container="card" title={t('join.linkMissing')} />;
  }

  return hasAccount
    ? (
      <VStack gap={4} hAlign="stretch">
        <Text type="body">{t('join.knownIntro')}</Text>
        <AskButton code={code} onAsked={onAsked} />
      </VStack>
    )
    : <NewPersonForm code={code} onAsked={onAsked} />;
}

/** What the link in the email opens: the address is proven, now the request is sent. */
export default function JoinRequestPage() {
  return <JoinFrame renderStep={(code, { hasAccount }) => <Step code={code} hasAccount={hasAccount} />} />;
}
