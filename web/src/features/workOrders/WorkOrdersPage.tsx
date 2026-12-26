import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table, TableSelectionToolbar } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { SampleMark } from '../../shell/SampleMark';
import { namedOption, sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { dayOf, startOfDay } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { oneOf, placeName } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { periodOf } from '../reports/period';
import { useAllTeams } from '../teams/teams';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { BulkAssignDialog } from './BulkAssignDialog';
import { BulkCancelDialog } from './BulkCancelDialog';
import { BulkOutcome } from './BulkOutcome';
import { CountedBy } from './CountedBy';
import { useBulk } from './useBulk';
import { MEASURES, newWorkOrderAddress, SHOWN, STATUS_COLORS, useWorkOrders, workOrderAddress, WORK_STATUSES, type WorkOrderItem } from './workOrders';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** The work that the person may see, the newest first. */
export default function WorkOrdersPage() {
  const { t } = useTranslation();
  const { timeZone, dateTimeIn } = useDates();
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
        <Table<WorkOrderItem & Record<string, unknown>>
          aria-label={t('workOrders.title')}
          idKey="id"
          plugins={canPlan ? { selection: bulk.plugin } : {}}
          data={data?.items ?? []}
          columns={[
            {
              key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, title, number, isSample }) => (
                <VStack gap={0}>
                  <Link href={workOrderAddress(id)}>{title}</Link>
                  <Text type="supporting" color="secondary">{number}</Text>
                  {isSample && <HStack><SampleMark /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ status: state }) => <Badge variant={STATUS_COLORS[state]} label={t(`workStatus.${state}`)} />,
            },
            {
              key: 'priority', header: t('requestCategories.priority'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ priority: level }) => <Text>{t(`priority.${level}`)}</Text>,
            },
            {
              key: 'place', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ place, asset }) => (
                <VStack gap={0}>
                  <Text>{placeName(place)}</Text>
                  {asset && <Text type="supporting" color="secondary">{sampleName(t, asset)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'assigneeName', header: t('workOrders.responsible'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ assigneeName, queueName }) => <Text>{assigneeName ?? queueName ?? '–'}</Text>,
            },
            {
              key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ dueAt, timeZone: zone }) => <Text>{dueAt ? dateTimeIn(zone, dueAt) : '–'}</Text>,
            },
          ]}
        />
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
