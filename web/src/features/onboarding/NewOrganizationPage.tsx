import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, useNavigate, useSearchParams } from 'react-router';
import { api, ApiError, forgetToken, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useAccount } from '../../api/session';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { timeZonesWith } from '../../shell/timeZones';
import { useForm } from '../../shell/useForm';
import { signInTo } from '../auth/accountLink';
import { NEW_ORGANIZATION, onboardingKey, useOnboarding, type OnboardingState, type OpenedOrganization } from './onboarding';

type Sector = NonNullable<components['schemas']['BusinessSector']>;

const SECTORS: readonly Sector[] = [
  'Offices', 'Healthcare', 'Education', 'Hospitality', 'Retail', 'Industry', 'Housing', 'PublicSector', 'Other',
];

function Opened({ organization, text }: { organization: OpenedOrganization; text: string }) {
  const { t } = useTranslation();
  return (
    <VStack gap={4} hAlign="stretch">
      <Done text={text} />
      <Text type="body">{t('onboarding.signInHelp', { slug: organization.slug })}</Text>
      <Button
        label={t('organizations.signInTo', { name: organization.name })} href={signInTo(organization.slug)} variant="primary" size="lg"
      />
    </VStack>
  );
}

function Invitations({ invitations, onJoined }: {
  invitations: OnboardingState['invitations'];
  onJoined: (organization: OpenedOrganization) => void;
}) {
  const { t } = useTranslation();
  const accept = useMutation({
    mutationFn: async (id: string) => onJoined(
      await unwrap(api.POST('/api/v1/onboarding/invitations/{id}/accept', { params: { path: { id } } })),
    ),
  });
  return (
    <VStack gap={2} hAlign="stretch">
      <Heading level={2}>{t('onboarding.invited')}</Heading>
      <Text type="body">{t('onboarding.invitedHelp')}</Text>
      <ProblemBanner error={accept.error} />
      <List hasDividers>
        {invitations.map(({ id, organization }) => (
          <ListItem
            key={id}
            label={organization}
            endContent={(
              <Button
                label={t('onboarding.joinOne', { name: organization })}
                isLoading={accept.isPending && accept.variables === id}
                onClick={() => accept.mutate(id)}
              >
                {t('common.join')}
              </Button>
            )}
          />
        ))}
      </List>
      <Heading level={2}>{t('onboarding.openInstead')}</Heading>
    </VStack>
  );
}

function OrganizationForm({ attempt, onOpened }: { attempt: string; onOpened: (organization: OpenedOrganization) => void }) {
  const { t } = useTranslation();
  const ownZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  const form = useForm({
    initial: { name: '', sector: '', timeZone: ownZone, facilityName: '' },
    required: ['name', 'sector', 'timeZone', 'facilityName'],
    // The key stands in the address, so a second try and a loaded page are the same attempt for the server.
    submit: async ({ name, sector, timeZone, facilityName }) => onOpened(
      await unwrap(api.POST('/api/v1/onboarding/organizations', {
        body: { name: name.trim(), sector: sector as Sector, timeZone, facilityName: facilityName.trim() },
        headers: { 'Idempotency-Key': attempt },
      })),
    ),
  });
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved && !form.isDone} />
      <VStack gap={4} hAlign="stretch">
        <ProblemBanner error={form.error} />
        <TextInput {...form.field('name')} label={t('onboarding.name')} autoComplete="organization" size="lg" />
        <Selector
          {...form.field('sector')}
          label={t('onboarding.sector')}
          options={SECTORS.map((value) => ({ value, label: t(`onboarding.${value}`) }))}
        />
        <Selector
          {...form.field('timeZone')}
          label={t('field.timeZone')}
          hasSearch
          options={timeZonesWith(ownZone)}
        />
        <TextInput
          {...form.field('facilityName')} label={t('onboarding.facility')} description={t('onboarding.facilityHelp')} size="lg"
        />
        <Button label={t('onboarding.open')} type="submit" variant="primary" size="lg" isLoading={form.isPending} />
      </VStack>
    </form>
  );
}

/** Ends the registration in this browser, for a person who has no organization to sign out of. */
function EndRegistration() {
  const { t } = useTranslation();
  const client = useQueryClient();
  const navigate = useNavigate();
  const end = useMutation({
    mutationFn: async () => {
      await unwrap(api.POST('/api/v1/onboarding/end'));
      forgetToken();
      await navigate('/sign-in');
      client.clear();
    },
  });
  return (
    <>
      <ProblemBanner error={end.error} />
      <Button label={t('onboarding.end')} variant="ghost" isLoading={end.isPending} onClick={() => end.mutate()} />
    </>
  );
}

function Refusal({ error, onRetry }: { error: Error; onRetry: () => void }) {
  const { t } = useTranslation();
  const code = error instanceof ApiError ? error.code : undefined;
  // The server has cleared the key of the other person, so the next try is for the signed-in one.
  const retry = <Button label={t('common.continue')} onClick={onRetry} />;
  return (
    <>
      <ProblemBanner error={error} endContent={code === 'onboarding.other_person' ? retry : undefined} />
      {code === 'onboarding.address_required' && <Link href="/register">{t('onboarding.registerTitle')}</Link>}
      <Link href="/sign-in">{t('forgot.backToSignIn')}</Link>
    </>
  );
}

function Attempt({ attempt }: { attempt: string }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const { data: account } = useAccount();
  const { data, error, refetch } = useOnboarding(attempt);
  const [joined, setJoined] = useState<OpenedOrganization>();
  if (!data) {
    return error ? <Refusal error={error} onRetry={() => void refetch()} /> : <Spinner label={t('common.loading')} />;
  }

  if (joined) {
    return <Opened organization={joined} text={t('onboarding.joined', { name: joined.name })} />;
  }

  if (data.opened) {
    return <Opened organization={data.opened} text={t('onboarding.opened', { name: data.opened.name })} />;
  }

  return (
    <>
      <Text type="body">{t('onboarding.person', { name: data.displayName, email: data.email })}</Text>
      {data.invitations.length > 0 && <Invitations invitations={data.invitations} onJoined={setJoined} />}
      <OrganizationForm
        attempt={attempt}
        onOpened={(opened) => client.setQueryData<OnboardingState>(onboardingKey(attempt), { ...data, opened })}
      />
      {account === null && <EndRegistration />}
    </>
  );
}

/** Opens an organization for a person with a confirmed address. An invited person can join instead. */
export default function NewOrganizationPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const [fresh] = useState(() => crypto.randomUUID());
  const attempt = search.get('attempt');
  return (
    <PublicPage title={t('onboarding.newTitle')}>
      {attempt ? <Attempt key={attempt} attempt={attempt} /> : <Navigate to={`${NEW_ORGANIZATION}?attempt=${fresh}`} replace />}
    </PublicPage>
  );
}
