import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { SecretDialog } from './SecretDialog';
import { WebhookDialog } from './WebhookDialog';
import { messagesOfAddress, useChangeWebhook, useRefreshIntegrations, type ConnectorItem } from './integrations';

const WRITTEN = { overflowWrap: 'anywhere' } as const;

/** The messages that go out to the system. The address is plain text, because nothing is to be opened there. */
export function WebhookGroup({ connection }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const change = useChangeWebhook();
  const refresh = useRefreshIntegrations();
  const [isChanging, setIsChanging] = useState(false);
  /** The new secret. It lives here only as long as its dialog is open. */
  const [secret, setSecret] = useState<string | null>(null);
  const { id, version, webhookAddress, webhookEvents, status } = connection;
  const test = useMutation({
    mutationFn: async () => {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/test', { params: { path: { orgId } }, body: { connectorId: id } }));
    },
    onSettled: () => refresh(),
  });
  const stop = async () => {
    try {
      await change(id, { version, address: null, events: [], newSecret: false });
    } finally {
      await refresh();
    }
  };
  useFocusAfter(isChanging || secret !== null);
  // Stopping takes its own button away.
  useFocusAfter(webhookAddress !== null);
  return (
    <SettingsGroup title={t('integrations.webhook.title')} help={t('integrations.webhook.help')}>
      {webhookAddress === null ? <Text>{t('integrations.webhook.none')}</Text> : (
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('integrations.webhook.address')}><Text style={WRITTEN}>{webhookAddress}</Text></MetadataListItem>
          <MetadataListItem label={t('integrations.webhook.events')}>
            <VStack gap={1}>{webhookEvents.map((event) => <Text key={event}>{t(`integrations.events.${event}`)}</Text>)}</VStack>
          </MetadataListItem>
        </MetadataList>
      )}
      <ProblemBanner error={test.error} />
      {test.isSuccess && <Done text={t('integrations.webhook.tested')} />}
      {webhookAddress !== null && <Link href={messagesOfAddress(id)}>{t('integrations.outbox.showAll')}</Link>}
      <HStack gap={2} wrap="wrap">
        <Button
          label={t(webhookAddress === null ? 'integrations.webhook.set' : 'integrations.webhook.change')}
          onClick={() => setIsChanging(true)}
        />
        {webhookAddress !== null && status === 'Active' && (
          <Button label={t('integrations.webhook.test')} isLoading={test.isPending} onClick={() => test.mutate()} />
        )}
      </HStack>
      {webhookAddress !== null && (
        <VStack gap={2} hAlign="start">
          <ConfirmButton label={t('integrations.webhook.stop')} question={t('integrations.webhook.stopQuestion')} subject={id} onConfirm={stop} />
        </VStack>
      )}
      {isChanging && (
        <WebhookDialog
          connection={connection}
          onSaved={(made) => {
            setIsChanging(false);
            setSecret(made);
          }}
          onClose={() => setIsChanging(false)}
        />
      )}
      {secret !== null && (
        <SecretDialog
          title={t('integrations.secret.webhookTitle')}
          label={t('integrations.secret.webhook')}
          secret={secret}
          onClose={() => setSecret(null)}
        />
      )}
    </SettingsGroup>
  );
}
