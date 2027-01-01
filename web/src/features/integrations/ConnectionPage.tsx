import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { CompareGroup } from './CompareGroup';
import { ConnectionState } from './ConnectionState';
import { FailedCount } from './FailedCount';
import { IntegrationTabs } from './IntegrationTabs';
import { ReplaceKeyDialog } from './ReplaceKeyDialog';
import { SecretDialog } from './SecretDialog';
import { SyncGroup } from './SyncGroup';
import { WebhookGroup } from './WebhookGroup';
import { kindsOf, useCloseConnection, useConnection, type ConnectorItem } from './integrations';
import { useSiteNames } from './useSiteNames';

function Details({ connection }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const dates = useDates();
  const { siteNames, error } = useSiteNames();
  const { id, sourceSystem, facilityIds, scopes, createdAt } = connection;
  return (
    <SettingsGroup title={t('integrations.details')} help={t('integrations.fixed')}>
      <ProblemBanner error={error} />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.state')}><ConnectionState connection={connection} /></MetadataListItem>
        <MetadataListItem label={t('integrations.system')}>{sourceSystem}</MetadataListItem>
        <MetadataListItem label={t('integrations.sites')}>{siteNames(facilityIds, facilityIds.length)}</MetadataListItem>
        <MetadataListItem label={t('integrations.scopes')}>
          <VStack gap={1}>{scopes.map((scope) => <Text key={scope}>{t(`integrations.scope.${scope}`)}</Text>)}</VStack>
        </MetadataListItem>
        <MetadataListItem label={t('integrations.created')}>{dates.dateTime(createdAt)}</MetadataListItem>
        <MetadataListItem label={t('integrations.failed')}><FailedCount connectionId={id} /></MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

function KeyGroup({ connection }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const [isReplacing, setIsReplacing] = useState(false);
  /** The new key. It lives here only as long as its dialog is open. */
  const [key, setKey] = useState<string | null>(null);
  useFocusAfter(isReplacing || key !== null);
  return (
    <SettingsGroup title={t('integrations.secret.key')} help={t('integrations.keyHelp')}>
      <HStack><Button label={t('integrations.replaceKey')} onClick={() => setIsReplacing(true)} /></HStack>
      {isReplacing && (
        <ReplaceKeyDialog
          connection={connection}
          onReplaced={(issued) => {
            setIsReplacing(false);
            setKey(issued.key);
          }}
          onClose={() => setIsReplacing(false)}
        />
      )}
      {key !== null && (
        <SecretDialog
          title={t('integrations.secret.keyTitle')}
          label={t('integrations.secret.key')}
          secret={key}
          onClose={() => setKey(null)}
        />
      )}
    </SettingsGroup>
  );
}

function CloseGroup({ connection }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const close = useCloseConnection();
  return (
    <SettingsGroup title={t('integrations.end')} help={t('integrations.endHelp')}>
      <VStack gap={2} hAlign="start">
        <ConfirmButton
          label={t('integrations.close')}
          question={t('integrations.closeQuestion')}
          subject={connection.id}
          onConfirm={() => close(connection)}
        />
      </VStack>
    </SettingsGroup>
  );
}

/** One outside system: what it may do, its key, its messages, its records, and the end of the connection. */
export default function ConnectionPage() {
  const { t } = useTranslation();
  const { connectorId = '' } = useParams();
  const { data: connection, error } = useConnection(connectorId);
  const isClosed = connection?.status === 'Revoked';
  // Without the right to send anything there is nothing to fetch and to compare.
  const isSending = connection?.status === 'Active' && kindsOf(connection.scopes).length > 0;
  // Closing takes its own button away.
  useFocusAfter(connection !== undefined && !isClosed);
  return (
    <Page title={connection?.name ?? t('integrations.connection')}>
      <IntegrationTabs current="connections" />
      <ProblemBanner error={error} />
      {!connection && !error && <Spinner label={t('common.loading')} />}
      {connection && (
        <DetailColumns facts={<Details connection={connection} />}>
          {isClosed && <Banner status="info" container="card" title={t('integrations.closed')} />}
          {!isClosed && <KeyGroup connection={connection} />}
          {!isClosed && <WebhookGroup connection={connection} />}
          {isSending && <SyncGroup connectionId={connection.id} />}
          {isSending && <CompareGroup connection={connection} />}
          {!isClosed && <CloseGroup connection={connection} />}
        </DetailColumns>
      )}
    </Page>
  );
}
