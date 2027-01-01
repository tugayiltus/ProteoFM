import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { SiteFilter } from '../reports/SiteFilter';
import { NEW_PATROL_ROUTE_ADDRESS, patrolRouteAddress, usePatrolRoutes, type RouteItem } from './patrolRoutes';
import { PATROLS_ADDRESS } from './patrols';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** The routes by which patrols come back. */
export default function RoutesPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.id('site');
  const { data, error } = usePatrolRoutes({ site, page: address.page });
  return (
    <Page
      title={t('patrolRoutes.title')}
      actions={(
        <>
          {isAllowedSomewhere(account, 'ManageWorkOrders') && (
            <Button label={t('patrolRoutes.new')} variant="primary" href={inSite(NEW_PATROL_ROUTE_ADDRESS, site)} />
          )}
          <Link href={PATROLS_ADDRESS}>{t('patrols.title')}</Link>
        </>
      )}
    >
      <ListFrame
        address={address}
        filters={<SiteFilter address={address} rights={SITE_RIGHTS} />}
        none={t('patrolRoutes.none')}
        error={error}
        data={data}
      >
        <RecordTable<RouteItem & Record<string, unknown>>
          aria-label={t('patrolRoutes.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'program', header: t('patrolRoutes.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, program, shift }) => (
                <VStack gap={0}>
                  <Link href={patrolRouteAddress(id)}>{program.name}</Link>
                  <Text type="supporting" color="secondary">{[program.facilityName, shift].join(' · ')}</Text>
                </VStack>
              ),
            },
            {
              key: 'isActive', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ program: { isActive } }) => (
                <HStack><Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'cleaningPrograms.active' : 'cleaningPrograms.inactive')} /></HStack>
              ),
            },
            {
              key: 'every', header: t('workPage.interval'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ program: { unit, every } }) => <Text>{t(`workPage.distance${unit}`, { count: every })}</Text>,
            },
            {
              key: 'checkpoints', header: t('patrolRoutes.points'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ program }) => <Text>{program.checkpoints}</Text>,
            },
            {
              key: 'nextAt', header: t('patrolRoutes.next'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ program: { nextAt, timeZone } }) => <Text>{nextAt ? dateTimeIn(timeZone, nextAt) : '–'}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
