import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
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
import { GuestPhone } from './GuestPhone';
import { JoinFrame } from './JoinFrame';

interface StepProps { code: string; onAsked: () => void }

const NO_PHONE = { phone: '', phoneCode: '' };

/** A number is only sent together with its code. */
const codeFor = ({ phone }: typeof NO_PHONE) => (phone.trim() === '' ? [] : ['phoneCode' as const]);
const phoneOf = ({ phone, phoneCode }: typeof NO_PHONE) =>
  (phone.trim() === '' ? {} : { phone: phone.trim(), phoneCode: phoneCode.trim() });

/** For a person whose account is known already, where a number can be given too. */
function KnownPersonForm({ code, onAsked }: StepProps) {
  const { t } = useTranslation();
  const form = useForm({
    initial: NO_PHONE,
    required: codeFor,
    submit: async (values) => {
      await unwrap(api.POST('/api/v1/join/request', { body: { code, displayName: null, password: null, ...phoneOf(values) } }));
      onAsked();
    },
  });
  return (
    <form {...form.formProps}>
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <GuestPhone code={code} form={form} />
        <Button label={t('join.ask')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

function NewPersonForm({ code, offersPhone, onAsked }: StepProps & { offersPhone: boolean }) {
  const { t } = useTranslation();
  const form = useForm({
    initial: { displayName: '', password: '', ...NO_PHONE },
    required: (values) => ['displayName', 'password', ...codeFor(values)],
    submit: async ({ displayName, password, ...values }) => {
      await unwrap(api.POST('/api/v1/join/request', {
        body: { code, displayName: displayName.trim(), password, language: choiceOfDevice() ?? undefined, ...phoneOf(values) },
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
        {offersPhone && <GuestPhone code={code} form={form} />}
        <Button label={t('join.ask')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

interface AskProps { code: string; hasAccount: boolean | null; offersPhone: boolean }

function Step({ code, hasAccount, offersPhone }: AskProps) {
  const { t } = useTranslation();
  const [isAsked, setIsAsked] = useState(false);
  const onAsked = () => setIsAsked(true);
  if (isAsked) {
    return (
      <>
        <Done text={t('join.asked')} />
        <Link href="/sign-in">{t('forgot.backToSignIn')}</Link>
      </>
    );
  }

  // Only the code of an email says whether there is an account. Another code proves no address.
  if (hasAccount === null) {
    return <Banner status="warning" container="card" title={t('join.linkMissing')} />;
  }

  return hasAccount
    ? (
      <VStack gap={4} hAlign="stretch">
        <Text type="body">{t('join.knownIntro')}</Text>
        {offersPhone ? <KnownPersonForm code={code} onAsked={onAsked} /> : <AskButton code={code} onAsked={onAsked} />}
      </VStack>
    )
    : <NewPersonForm code={code} offersPhone={offersPhone} onAsked={onAsked} />;
}

/** What the link in the email opens: the address is proven, now the request is sent. */
export default function JoinRequestPage() {
  return (
    <JoinFrame
      renderStep={(code, { hasAccount, offersPhone }) => <Step code={code} hasAccount={hasAccount} offersPhone={offersPhone} />}
    />
  );
}
