import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { useChange, useLinkRequests, useOrgId, useRefresh } from './connections';

type LinkRequest = components['schemas']['LinkRequestView'];

function RequestForm({ request }: { request: LinkRequest }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const title = useId();
  const path = { orgId: useOrgId(), id: request.id };
  const refresh = useRefresh();
  const rejection = useChange(() => unwrap(api.POST('/api/v1/orgs/{orgId}/link-requests/{id}/reject', { params: { path } })));

  // The address that the connection reports is only shown. Nobody has checked it, so it must not choose the member.
  const form = useForm({
    initial: { email: '' },
    required: ['email'],
    submit: async ({ email }) => {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/link-requests/{id}/approve', { params: { path }, body: { email: email.trim() } }));
      await refresh();
    },
  });
  return (
    <form aria-labelledby={title} {...form.formProps}>
      <VStack gap={3}>
        <VStack gap={1}>
          <Heading level={4} accessibilityLevel={3} id={title}>
            {t('providers.requestFrom', { name: request.displayName ?? t('providers.unknownPerson'), provider: request.providerName })}
          </Heading>
          <Text type="supporting" color="secondary">{request.email ?? request.subjectId}</Text>
          <Text type="supporting" color="secondary">{t('providers.requestExpires', { date: dateTime(request.expiresAt) })}</Text>
        </VStack>
        <ProblemBanner error={form.error ?? rejection.error} />
        <TextInput {...form.field('email')} label={t('providers.memberEmail')} type="email" autoComplete="off" />
        <HStack gap={2} wrap="wrap">
          <Button label={t('providers.approve')} type="submit" variant="primary" isLoading={form.isPending} />
          <Button label={t('providers.reject')} variant="ghost" isLoading={rejection.isPending} onClick={() => rejection.mutate()} />
        </HStack>
      </VStack>
    </form>
  );
}

/** People who signed in with a connection that knows them, while no member is linked to them. */
export function LinkRequests() {
  const { t } = useTranslation();
  const { data: requests, error } = useLinkRequests();
  if (!error && !requests?.length) {
    return null;
  }

  return (
    <SettingsGroup title={t('providers.requests')} help={t('providers.requestsHelp')}>
      <ProblemBanner error={error} />
      {requests?.map((request) => <RequestForm key={request.id} request={request} />)}
    </SettingsGroup>
  );
}
