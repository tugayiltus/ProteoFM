import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { pixel, proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption, sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { PlanMenu, PlanRowSteps } from './PlanRowSteps';
import { Interval, Maintainer, PlanBadge } from './labels';
import { CALENDAR_ADDRESS, newPlanAddress, PLAN_STATES, planAddress, usePlans, type PlanItem } from './maintenance';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTIONS_WIDTH = 90;

/** The maintenance plans of the sites that the person plans for. */
export default function PlansPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const state = oneOf(PLAN_STATES, address.text('state'));
  const site = address.id('site');
  const asset = address.id('asset');
  const { data, error } = usePlans({ search: useDebounced(address.search), state, site, asset, page: address.page });
  const { data: tree, error: treeError } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ManageWorkOrders', id));
  return (
    <Page
      title={t('maintenance.plans')}
      actions={(
        <>
          {isAllowedSomewhere(account, 'ManageWorkOrders') && (
            <Button label={t('maintenance.new')} variant="primary" href={newPlanAddress(asset ?? undefined)} />
          )}
          <Link href={CALENDAR_ADDRESS}>{t('maintenance.calendar')}</Link>
        </>
      )}
    >
      <ListFrame
        address={address}
        searchLabel={t('maintenance.search')}
        filters={(
          <>
            <Selector
              label={t('locations.state')}
              value={state}
              placeholder={t('maintenance.anyState')}
              options={PLAN_STATES.map((value) => ({ value, label: t(`maintenance.state.${value}`) }))}
              onChange={(value) => address.change('state', value)}
              hasClear
            />
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map((item) => namedOption(t, item))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
          </>
        )}
        none={t('maintenance.none')}
        isNoneForFilters
        error={error ?? treeError}
        data={data}
      >
        <PlanRowSteps>
          {(choose) => (
            <RecordTable<PlanItem & Record<string, unknown>>
              aria-label={t('maintenance.plans')}
              idKey="id"
              data={data?.items ?? []}
              columns={[
                {
                  key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
                  renderCell: ({ id, title }) => <Link href={planAddress(id)}>{title}</Link>,
                },
                {
                  key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ state: now, hasDraft }) => (
                    <HStack gap={1} wrap="wrap">
                      <PlanBadge state={now} />
                      {hasDraft && now !== 'Draft' && <Badge variant="info" label={t('maintenance.changed')} />}
                    </HStack>
                  ),
                },
                {
                  key: 'asset', header: t('requests.asset'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ asset: one }) => (
                    <VStack gap={0}>
                      <Link href={assetAddress(one.id)}>{sampleName(t, one)}</Link>
                      <Text type="supporting" color="secondary">{one.code}</Text>
                    </VStack>
                  ),
                },
                {
                  key: 'every', header: t('workPage.interval'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ unit, every }) => <Interval unit={unit} every={every} />,
                },
                {
                  key: 'nextDueAt', header: t('maintenance.next'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ nextDueAt, timeZone }) => <Text>{nextDueAt ? dateTimeIn(timeZone, nextDueAt) : '–'}</Text>,
                },
                {
                  key: 'maintainer', header: t('maintenance.maintainer'), width: proportional(1, { minWidth: CELL_WIDTH }),
                  renderCell: ({ maintainer }) => <Maintainer of={maintainer} />,
                },
                {
                  key: 'actions', header: t('members.actions'), width: pixel(ACTIONS_WIDTH),
                  renderCell: (plan) => isAllowedIn(account, 'ManageWorkOrders', plan.facilityId) && <PlanMenu plan={plan} onChoose={choose} />,
                },
              ]}
            />
          )}
        </PlanRowSteps>
      </ListFrame>
    </Page>
  );
}
