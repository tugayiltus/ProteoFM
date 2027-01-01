import { Button } from '@astryxdesign/core/Button';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TableSelectionToolbar } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { ListSearch } from '../../shell/ListSearch';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useAllTeams } from '../teams/teams';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { Board } from './Board';
import { BulkAssignDialog } from './BulkAssignDialog';
import { BulkCancelDialog } from './BulkCancelDialog';
import { BulkOutcome } from './BulkOutcome';
import { CountedBy } from './CountedBy';
import { MoreFilters } from './MoreFilters';
import { SavedFilters } from './SavedFilters';
import { WeekStrip } from './WeekStrip';
import { WorkOrderTable } from './WorkOrderTable';
import { useBulk } from './useBulk';
import { useStatusName } from './useStatusName';
import { useWorkFilter, useWorkOrders, type WorkFilter } from './workFilter';
import { newWorkOrderAddress, SHOWN, WORK_STATUSES } from './workOrders';

interface Props { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }

const VIEWS = ['list', 'board'] as const;

/** The filters that a person needs every day. The list and the board share them. */
function DailyFilters({ address, filter }: Props) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const account = useSignedIn();
  const { data: tree } = useLocationTree();
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams } = useAllTeams(canSeeTeams);
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ViewWorkOrders', id));
  const day = (name: 'dueFrom' | 'dueUntil') => (
    { value: filter[name] ?? '', onChange: (next: string) => address.change(name, next), isRequired: false }
  );
  return (
    <>
      <Selector
        label={t('workOrders.show')}
        value={filter.shown}
        placeholder={t('workOrders.everything')}
        options={SHOWN.map((value) => ({ value, label: t(`workOrders.${value}`) }))}
        onChange={(value) => address.change('show', value)}
        hasClear
      />
      <Selector
        label={t('requests.status')}
        value={filter.status}
        placeholder={t('workOrders.anyStatus')}
        options={WORK_STATUSES.map((value) => ({ value, label: statusName(value) }))}
        onChange={(value) => address.change('status', value)}
        hasClear
      />
      <Selector
        label={t('requestCategories.priority')}
        value={filter.priority}
        placeholder={t('workOrders.anyPriority')}
        options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
        onChange={(value) => address.change('priority', value)}
        hasClear
      />
      <Selector
        label={t('members.site')}
        value={filter.site}
        placeholder={t('members.anySite')}
        options={sites.map((item) => namedOption(t, item))}
        onChange={(value) => address.change('site', value)}
        hasClear
        hasSearch
      />
      {canSeeTeams && (
        <Selector
          label={t('approvals.team')}
          value={filter.team}
          placeholder={t('workOrders.anyTeam')}
          options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
          onChange={(value) => address.change('team', value)}
          hasClear
          hasSearch
        />
      )}
      <DayInput label={t('workOrders.dueFrom')} input={day('dueFrom')} />
      <DayInput label={t('workOrders.dueUntil')} input={day('dueUntil')} />
    </>
  );
}

/** The work in pages, the newest first. */
function WorkList({ address, filter }: Props) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const account = useSignedIn();
  const { data, error } = useWorkOrders(filter, timeZone, address.page);
  const canPlan = isAllowedSomewhere(account, 'ManageWorkOrders');
  const bulk = useBulk(data?.items ?? [], ({ facilityId }) => isAllowedIn(account, 'ManageWorkOrders', facilityId));
  const isOneSite = new Set(bulk.chosen.map(({ facilityId }) => facilityId)).size === 1;
  return (
    <>
      {bulk.outcome && <BulkOutcome outcome={bulk.outcome} />}
      <ListFrame
        address={address}
        searchLabel={t('approvals.search')}
        filters={<DailyFilters address={address} filter={filter} />}
        none={t('workOrders.none')}
        // Whoever does not plan follows their own requests in the portal, so the empty list leads there.
        noneActions={filter.shown === 'MyRequests' && isAllowedSomewhere(account, 'CreateRequests')
          && <Button label={t('nav.requests')} href="/portal/requests" />}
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
    </>
  );
}

/** The work that the person may see, as a list or as a board. The address keeps what is chosen. */
export default function WorkOrdersPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { address, filter: chosen } = useWorkFilter();
  const filter = { ...chosen, search: useDebounced(chosen.search) };
  const view = oneOf(VIEWS, address.text('view')) ?? 'list';
  const props = { address, filter };
  // The filters show nothing to choose when their lists cannot be read.
  const { error: treeError } = useLocationTree();
  const { error: teamsError } = useAllTeams(isAllowedSomewhere(account, 'ViewTeams'));
  return (
    <Page
      title={t('workOrders.title')}
      actions={isAllowedSomewhere(account, 'ManageWorkOrders') && (
        <Button label={t('workOrders.new')} variant="primary" href={newWorkOrderAddress()} />
      )}
    >
      <WeekStrip {...props} />
      <SavedFilters {...props} />
      <HStack>
        <SegmentedControl label={t('workBoard.view')} value={view} onChange={(next) => address.change('view', next === 'list' ? null : next)}>
          {VIEWS.map((value) => <SegmentedControlItem key={value} value={value} label={t(`workBoard.${value}`)} />)}
        </SegmentedControl>
      </HStack>
      <CountedBy {...props} />
      <MoreFilters {...props} />
      <ProblemBanner error={treeError ?? teamsError} />
      {/* A kept filter brings its own search text, so the search field starts again with it. */}
      {view === 'list' ? <WorkList key={address.id('saved')} {...props} /> : (
        <VStack key={address.id('saved')} gap={3}>
          <ListSearch label={t('approvals.search')} value={address.search} onChange={(text) => address.change('search', text)} />
          <HStack gap={3} wrap="wrap" vAlign="end"><DailyFilters {...props} /></HStack>
          <Board {...props} />
        </VStack>
      )}
    </Page>
  );
}
