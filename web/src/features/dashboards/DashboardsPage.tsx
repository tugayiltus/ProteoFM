import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { dashboardAddress, NEW_DASHBOARD_ADDRESS, useDashboards, type DashboardSummary } from './dashboards';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const TEXT_WIDTH = 200;
const NUMBER_WIDTH = 90;

/** The own dashboards and those that others share with the person. */
export default function DashboardsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useDashboards(address.page);
  const sharing = ({ isOwn, sharedWith }: DashboardSummary) => {
    if (!isOwn) {
      return t('dashboards.fromOthers');
    }

    return sharedWith ? t('dashboards.sharedWith', { right: t(`workflows.roles.permission.${sharedWith}`) }) : t('dashboards.private');
  };
  return (
    <Page title={t('dashboards.all')} actions={<Button label={t('dashboards.new')} variant="primary" href={NEW_DASHBOARD_ADDRESS} />}>
      <Text>{t('dashboards.help')}</Text>
      <ListFrame address={address} none={t('dashboards.none')} noneActions={<Button label={t('dashboards.new')} href={NEW_DASHBOARD_ADDRESS} />} error={error} data={data}>
        <RecordTable<DashboardSummary & Record<string, unknown>>
          aria-label={t('dashboards.all')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name }) => <Link href={dashboardAddress(id)}>{name}</Link>,
            },
            {
              key: 'sharing', header: t('dashboards.sharing'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <Text>{sharing(item)}</Text>,
            },
            {
              key: 'cardCount', header: t('dashboards.cards'), width: proportional(1, { minWidth: NUMBER_WIDTH }),
              renderCell: ({ cardCount }) => <Text>{cardCount}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
