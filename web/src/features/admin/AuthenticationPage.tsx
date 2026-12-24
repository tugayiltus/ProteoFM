import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ApiError } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { ConnectionPage, NewConnectionPage } from './ConnectionPage';
import { LinkRequests } from './LinkRequests';
import { connectionAddress, NEW, useConnections, type Connection } from './connections';

const NOT_FOUND = 404;

function ConnectionTable({ connections }: { connections: Connection[] }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <Table
      data={connections}
      idKey="id"
      columns={[
        { key: 'name', header: t('providers.name') },
        { key: 'kind', header: t('providers.kind'), renderCell: ({ kind }) => t(`providers.${kind}`) },
        {
          key: 'isEnabled',
          header: t('providers.state'),
          renderCell: ({ isEnabled }) => {
            const label = t(isEnabled ? 'providers.enabled' : 'providers.disabled');
            return <><StatusDot variant={isEnabled ? 'success' : 'neutral'} label={label} /> <Text type="body">{label}</Text></>;
          },
        },
        {
          key: 'lastSuccessAt',
          header: t('providers.lastSuccess'),
          renderCell: ({ lastSuccessAt }) => (lastSuccessAt ? dateTime(lastSuccessAt) : t('common.never')),
        },
        {
          key: 'id',
          header: t('providers.settings'),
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
