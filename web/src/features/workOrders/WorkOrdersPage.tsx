import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { TableSelectionToolbar } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { dayOf, startOfDay } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { periodOf } from '../reports/period';
import { useAllTeams } from '../teams/teams';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { BulkAssignDialog } from './BulkAssignDialog';
import { BulkCancelDialog } from './BulkCancelDialog';
import { BulkOutcome } from './BulkOutcome';
import { CountedBy } from './CountedBy';
import { WorkOrderTable } from './WorkOrderTable';
import { useBulk } from './useBulk';
import { MEASURES, newWorkOrderAddress, SHOWN, useWorkOrders, WORK_STATUSES } from './workOrders';

/** The work that the person may see, the newest first. */
export default function WorkOrdersPage() {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const shown = oneOf(SHOWN, address.text('show'));
  const status = oneOf(WORK_STATUSES, address.text('status'));
  const priority = oneOf(PRIORITIES, address.text('priority'));
  const site = address.id('site');
  const team = address.id('team');
  const dueFrom = dayOf(address.text('dueFrom'));
  const dueUntil = dayOf(address.text('dueUntil'));
  const measure = oneOf(MEASURES, address.text('measure'));
  const type = address.id('type');
  const period = periodOf(address.text);
  const { data, error } = useWorkOrders({
    search: useDebounced(address.search),
    shown,
    status,
    priority,
    site,
    team,
    dueFrom: dueFrom && startOfDay(dueFrom, timeZone),
    // The last day belongs to the filter, and the server leaves out the end.
    dueTo: dueUntil && startOfDay(dueUntil, timeZone, 1),
    measure,
    type,
    period,
    page: address.page,
  });
  const { data: tree } = useLocationTree();
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams } = useAllTeams(canSeeTeams);
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ViewWorkOrders', id));
  const canPlan = isAllowedSomewhere(account, 'ManageWorkOrders');
  const bulk = useBulk(data?.items ?? [], ({ facilityId }) => isAllowedIn(account, 'ManageWorkOrders', facilityId));
  const isOneSite = new Set(bulk.chosen.map(({ facilityId }) => facilityId)).size === 1;
  const day = (name: 'dueFrom' | 'dueUntil', value: string | null) => (
    { value: value ?? '', onChange: (next: string) => address.change(name, next), isRequired: false }
  );
  return (
    <Page
      title={t('workOrders.title')}
      actions={canPlan && (
        <Button label={t('workOrders.new')} variant="primary" href={newWorkOrderAddress()} />
      )}
    >
      <CountedBy address={address} measure={measure} type={type} period={period} />
      {bulk.outcome && <BulkOutcome outcome={bulk.outcome} />}
      <ListFrame
        address={address}
        searchLabel={t('approvals.search')}
        filters={(
          <>
            <Selector
              label={t('workOrders.show')}
              value={shown}
              placeholder={t('workOrders.everything')}
              options={SHOWN.map((value) => ({ value, label: t(`workOrders.${value}`) }))}
              onChange={(value) => address.change('show', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={status}
              placeholder={t('workOrders.anyStatus')}
              options={WORK_STATUSES.map((value) => ({ value, label: t(`workStatus.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <Selector
              label={t('requestCategories.priority')}
              value={priority}
              placeholder={t('workOrders.anyPriority')}
              options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
              onChange={(value) => address.change('priority', value)}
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
            {canSeeTeams && (
              <Selector
                label={t('approvals.team')}
                value={team}
                placeholder={t('workOrders.anyTeam')}
                options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
                onChange={(value) => address.change('team', value)}
                hasClear
                hasSearch
              />
            )}
            <DayInput label={t('workOrders.dueFrom')} input={day('dueFrom', dueFrom)} />
            <DayInput label={t('workOrders.dueUntil')} input={day('dueUntil', dueUntil)} />
          </>
        )}
        none={t('workOrders.none')}
        error={error}
        data={data}
      >
        {bulk.selection.hasSelection && (
          <TableSelectionToolbar
            selection={bulk.selection}
            startContent={(
              <>
                {isOneSite
                  ? <Button label={t('workOrders.assign')} onClick={() => bulk.start('assign')} />
                  : <Text type="supporting">{t('workOrders.oneSite')}</Text>}
                <Button label={t('workOrders.cancel')} variant="destructive" onClick={() => bulk.start('cancel')} />
              </>
            )}
          />
        )}
        <WorkOrderTable label={t('workOrders.title')} items={data?.items ?? []} plugins={canPlan ? { selection: bulk.plugin } : {}} />
      </ListFrame>
      {bulk.open?.action === 'assign' && (
        <BulkAssignDialog chosen={bulk.open.chosen} site={bulk.open.chosen[0]?.facilityId ?? ''} onDone={bulk.finish} onClose={bulk.close} />
      )}
      {bulk.open?.action === 'cancel' && (
        <BulkCancelDialog chosen={bulk.open.chosen} onDone={bulk.finish} onClose={bulk.close} />
      )}
    </Page>
  );
}
