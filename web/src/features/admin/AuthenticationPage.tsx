import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ApiError } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { ConnectionPage, NewConnectionPage } from './ConnectionPage';
import { LinkRequests } from './LinkRequests';
import { connectionAddress, NEW, useConnections, type Connection } from './connections';

const NOT_FOUND = 404;

/** The narrowest columns, in pixels. */
const NAME_WIDTH = 180;
const KIND_WIDTH = 130;
const STATE_WIDTH = 130;
const TIME_WIDTH = 160;

function ConnectionTable({ connections }: { connections: Connection[] }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <RecordTable<Connection & Record<string, unknown>>
      aria-label={t('providers.title')}
      data={connections}
      idKey="id"
      columns={[
        {
          key: 'name', header: t('providers.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ name }) => <Text weight="semibold">{name}</Text>,
        },
        {
          key: 'kind', header: t('providers.kind'), width: proportional(1, { minWidth: KIND_WIDTH }),
          renderCell: ({ kind }) => <Text>{t(`providers.${kind}`)}</Text>,
        },
        {
          key: 'state',
          header: t('providers.state'),
          width: proportional(1, { minWidth: STATE_WIDTH }),
          renderCell: ({ isEnabled }) => {
            const label = t(isEnabled ? 'providers.enabled' : 'providers.disabled');
            return <HStack gap={1} vAlign="center"><StatusDot variant={isEnabled ? 'success' : 'neutral'} label={label} /><Text>{label}</Text></HStack>;
          },
        },
        {
          key: 'lastSuccessAt', header: t('providers.lastSuccess'), width: proportional(1, { minWidth: TIME_WIDTH }),
          renderCell: ({ lastSuccessAt }) => <Text>{lastSuccessAt ? dateTime(lastSuccessAt) : t('common.never')}</Text>,
        },
        {
          key: 'id', header: t('providers.settings'), width: proportional(1, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name }) => <Link href={connectionAddress(id)}>{t('providers.open', { name })}</Link>,
        },
      ]}
    />
  );
}

/** The ways in which members of the organization can sign in. One address holds the list and every connection. */
export default function AuthenticationPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const { data: connections, error } = useConnections();
  const wanted = search.get('connection');
  if (wanted === NEW) {
    return <NewConnectionPage />;
  }

  const connection = connections?.find(({ id }) => id === wanted);
  if (connection) {
    return <ConnectionPage key={connection.id} connection={connection} />;
  }

  return (
    <Page
      title={t('providers.title')}
      actions={connections && <Button label={t('providers.add')} variant="primary" href={connectionAddress(NEW)} />}
    >
      <ProblemBanner error={error} />
      {!connections && !error && <Spinner label={t('common.loading')} />}
      {connections && (
        <>
          {wanted && <ProblemBanner error={new ApiError(NOT_FOUND, 'not_found')} />}
          <Text type="body">{t('providers.intro')}</Text>
          {connections.length === 0
            ? <EmptyState title={t('providers.none')} description={t('providers.noneHelp')} headingLevel={2} />
            : <ConnectionTable connections={connections} />}
          <LinkRequests />
          <SettingsGroup title={t('providers.emergencyTitle')}><Text type="body">{t('providers.emergency')}</Text></SettingsGroup>
        </>
      )}
    </Page>
  );
}
