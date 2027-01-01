import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { ROUND_COLORS, ROUND_STATES } from '../inspections/rounds';
import { SiteFilter } from '../reports/SiteFilter';
import { PATROL_ROUTES_ADDRESS } from './patrolRoutes';
import { patrolAddress, usePatrols, type PatrolItem } from './patrols';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
const MINE = 'mine';
const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** The patrols of the routes, the newest first. */
export default function PatrolsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const address = useAddressFilter();
  const shown = address.text('show') === MINE ? MINE : null;
  const state = oneOf(ROUND_STATES, address.text('status'));
  const route = address.id('route');
  const { data, error } = usePatrols({ mine: shown === MINE, state, site: address.id('site'), route, page: address.page });
  const routeName = data?.items.find(({ round }) => round.programId === route)?.round.programName;
  return (
    <Page title={t('patrols.title')} actions={<Link href={PATROL_ROUTES_ADDRESS}>{t('patrolRoutes.title')}</Link>}>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('cleaningRounds.show')}
              value={shown}
              placeholder={t('patrols.all')}
              options={[{ value: MINE, label: t('patrols.mine') }]}
              onChange={(value) => address.change('show', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={state}
              placeholder={t('cleaningRounds.anyState')}
              options={ROUND_STATES.map((value) => ({ value, label: t(`inspectionRounds.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
            {route && <Token label={routeName ?? t('patrolRoutes.one')} onRemove={() => address.change('route', null)} />}
          </>
        )}
        none={t('patrols.none')}
        error={error}
        data={data}
      >
        <RecordTable<PatrolItem & Record<string, unknown>>
          aria-label={t('patrols.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'round', header: t('patrolRoutes.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, round, shift }) => (
                <VStack gap={0}>
                  <Link href={patrolAddress(id)}>{round.programName}</Link>
                  <Text type="supporting" color="secondary">{[round.facilityName, shift].join(' · ')}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ round }) => <HStack><Badge variant={ROUND_COLORS[round.state]} label={t(`inspectionRounds.states.${round.state}`)} /></HStack>,
            },
            {
              key: 'startsAt', header: t('inspectionRounds.from'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ round }) => <Text>{dateTimeIn(round.timeZone, round.startsAt)}</Text>,
            },
            {
              key: 'visited', header: t('patrolRoutes.points'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ visited, missed, round }) => (
                <VStack gap={0}>
                  <Text>{t('patrols.visited', { visited, all: round.checkpoints })}</Text>
                  {missed > 0 && <HStack><Badge variant="warning" label={t('patrols.missedPoints', { count: missed })} /></HStack>}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
