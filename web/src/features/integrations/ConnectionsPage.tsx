import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { ConnectionState } from './ConnectionState';
import { FailedCount } from './FailedCount';
import { IntegrationTabs } from './IntegrationTabs';
import { NewConnectionDialog } from './NewConnectionDialog';
import { SecretDialog } from './SecretDialog';
import { connectionAddress, useConnections, type ConnectorItem } from './integrations';
import { useSiteNames } from './useSiteNames';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 140;

type ConnectionRow = ConnectorItem & Record<string, unknown>;

/** The outside systems of the organization, with what each of them may do. */
export default function ConnectionsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useConnections(address.page);
  const { siteNames, error: sitesError } = useSiteNames();
  const [isCreating, setIsCreating] = useState(false);
  /** The key of the new connection. It lives here only as long as its dialog is open. */
  const [key, setKey] = useState<string | null>(null);
  useFocusAfter(isCreating || key !== null);
  return (
    <Page
      title={t('nav.integrations')}
      actions={<Button label={t('integrations.create')} variant="primary" onClick={() => setIsCreating(true)} />}
    >
      <IntegrationTabs current="connections" />
      <Text>{t('integrations.help')}</Text>
      <ListFrame address={address} none={t('integrations.none')} error={error ?? sitesError} data={data}>
        <RecordTable<ConnectionRow>
          aria-label={t('integrations.connections')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'name',
              header: t('integrations.connection'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ id, name }) => <Link href={connectionAddress(id)}>{name}</Link>,
            },
            {
              key: 'sourceSystem',
              header: t('integrations.system'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ sourceSystem }) => <Text>{sourceSystem}</Text>,
            },
            {
              key: 'facilityIds',
              header: t('integrations.sites'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ facilityIds }) => <Text>{siteNames(facilityIds)}</Text>,
            },
            {
              key: 'scopes',
              header: t('integrations.scopes'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ scopes }) => <Text>{scopes.map((scope) => t(`integrations.scope.${scope}`)).join(', ')}</Text>,
            },
            {
              key: 'status',
              header: t('locations.state'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <ConnectionState connection={item} />,
            },
            {
              key: 'failed',
              header: t('integrations.failed'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ id }) => <FailedCount connectionId={id} />,
            },
          ]}
        />
      </ListFrame>
      {isCreating && (
        <NewConnectionDialog
          onCreated={(issued) => {
            setIsCreating(false);
            setKey(issued.key);
          }}
          onClose={() => setIsCreating(false)}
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
    </Page>
  );
}
