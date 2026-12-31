import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { ConnectionState } from './ConnectionState';
import { useConnections, type ConnectorItem } from './integrations';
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
  const siteNames = useSiteNames();
  return (
    <Page title={t('nav.integrations')}>
      <Text>{t('integrations.help')}</Text>
      <ListFrame address={address} none={t('integrations.none')} error={error} data={data}>
        <Table<ConnectionRow>
          aria-label={t('integrations.connections')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'name',
              header: t('integrations.connection'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name }) => <Text weight="semibold">{name}</Text>,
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
          ]}
        />
      </ListFrame>
    </Page>
  );
}
