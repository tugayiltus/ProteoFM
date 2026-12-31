import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { ToggleButton } from '@astryxdesign/core/ToggleButton';
import { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, type useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { oneOf, type Entry } from '../assets/assets';
import { ViewLinks } from '../operationViews/ViewLinks';
import { PeriodFilter } from '../reports/PeriodFilter';
import { isEmpty, periodOf, type Period } from '../reports/period';
import { useWorkDistribution, type WorkDistribution } from '../reports/reports';
import { useAmounts } from '../reports/useAmounts';
import { COLUMN_WIDTH } from '../workOrders/Board';
import { WorkCard, WorkColumn as Column } from '../workOrders/WorkColumn';
import { EVERY_WORK, type WorkFilter } from '../workOrders/workFilter';
import { countedWorkAddress, MAIN_COLUMNS, type WorkColumn, type WorkOrderItem } from '../workOrders/workOrders';
import { DropZone } from './DropZone';
import { QueueFilters } from './QueueFilters';
import { WaitingSupport } from './WaitingSupport';
import { WorkAssignDialog } from './WorkAssignDialog';
import { WorkMoveDialog } from './WorkMoveDialog';

const GROUPS = ['state', 'person'] as const;
/** The work that stands in none of the six columns. Each has a counter, and pressing it shows the work. */
const BESIDE = ['Postponed', 'InReview', 'WaitingForApproval', 'Rejected'] as const;
type Beside = (typeof BESIDE)[number];
const TODAY: Period = { today: true, from: null, to: null };
/** Each column asks the server for its own work, so a large team comes in parts. */
const PEOPLE_AT_ONCE = 8;

type Open =
  | { what: 'move'; item: WorkOrderItem; target: WorkColumn | null }
  | { what: 'assign'; item: WorkOrderItem; person?: Entry | null };

const besideOf = ({ columns, rejected, waitingForApproval }: WorkDistribution): Record<Beside, number | null> => ({
  Postponed: columns.postponed, InReview: columns.inReview, WaitingForApproval: waitingForApproval, Rejected: rejected,
});

/** The work of some days, by the person who does it or by its state. Every number comes from the same answer of the server. */
export function WorkTab({ site, address }: { site: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const by = oneOf(GROUPS, address.text('by')) ?? 'state';
  const chosen = periodOf(address.text);
  const period = isEmpty(chosen) ? TODAY : chosen;
  const [team, department, type] = [address.id('team'), address.id('department'), address.id('type')];
  const also = (address.text('also') ?? '').split(',');
  const { data, error } = useWorkDistribution({ site, team, department, type, period });
  const [limit, setLimit] = useState(PEOPLE_AT_ONCE);
  const [held, hold] = useState<WorkOrderItem | null>(null);
  const [open, setOpen] = useState<Open | null>(null);
  /** The work that was changed last. Its card can stand in another column afterwards, and still gets the focus back. */
  const [changed, setChanged] = useState<string | null>(null);
  const button = useRef<HTMLButtonElement>(null);
  // The columns are read one by one: the card can stand in the new column before it leaves the old one, and leaving must not take the new button away.
  const keepButton = useCallback((next: HTMLButtonElement | null) => {
    if (next) {
      button.current = next;
    }
  }, []);
  useFocusAfter(open !== null, button);
  const show = (next: Open) => {
    setChanged(next.item.id);
    setOpen(next);
  };
  const drop = (next: (item: WorkOrderItem) => Open) => () => {
    hold(null);
    if (held) {
      show(next(held));
    }
  };
  const filter: WorkFilter = { ...EVERY_WORK, period, site, team, department, type };
  const listed = { period, site, ...(team && { team }), ...(department && { department }), ...(type && { type }) };
  const besides = data && besideOf(data);
  const shownBesides = BESIDE.filter((name) => also.includes(name) && besides?.[name] != null);
  const toggle = (name: Beside, isShown: boolean) => (
    address.change('also', BESIDE.filter((one) => (one === name ? isShown : also.includes(one))).join(',') || null)
  );
  const card = (action: Open['what'] | null, item: WorkOrderItem) => (
    <WorkCard key={item.id} item={item} {...(action && { onHold: hold })}>
      {action && (
        <Button
          ref={item.id === changed ? keepButton : undefined}
          size="sm"
          label={t(action === 'move' ? 'workBoard.moveOne' : 'workforce.assignOne', { title: item.title })}
          onClick={() => show(action === 'move' ? { what: 'move', item, target: null } : { what: 'assign', item })}
        >
          {t(action === 'move' ? 'workBoard.move' : 'workOrders.assign')}
        </Button>
      )}
    </WorkCard>
  );
  const people = data?.people ?? [];
  return (
    <VStack gap={6}>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <QueueFilters address={address} />
        <PeriodFilter address={address} period={chosen} isTodayDefault />
      </HStack>
      <ProblemBanner error={error} />
      <WaitingSupport site={site} />
      <ViewLinks address={address} site={site} />
      <HStack gap={3} wrap="wrap" vAlign="center">
        <SegmentedControl label={t('workforce.columnsBy')} value={by} onChange={(next) => address.change('by', next)}>
          {GROUPS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`workforce.groups.${one}`)} />)}
        </SegmentedControl>
        {data && <Text role="status">{t('workforce.total', { count: data.total })}</Text>}
      </HStack>
      {!data && !error && <Spinner label={t('common.loading')} />}
      {besides && (
        <VStack gap={2}>
          <Text type="supporting" color="secondary">{t('workforce.besideHelp')}</Text>
          <HStack gap={2} wrap="wrap" role="group" aria-label={t('workforce.beside')}>
            {BESIDE.map((name) => {
              const value = besides[name];
              return value !== null && (
                <ToggleButton
                  key={name}
                  label={t('dashboard.figure', { name: t(`workColumn.${name}`), count: count(value) })}
                  isPressed={shownBesides.includes(name)}
                  onPressedChange={(isPressed) => toggle(name, isPressed)}
                />
              );
            })}
          </HStack>
        </VStack>
      )}
      {data && (
        <Grid columns={{ minWidth: COLUMN_WIDTH }} gap={4} align="start">
          {by === 'state' && MAIN_COLUMNS.map((column) => (
            <DropZone key={column} onDrop={drop((item) => ({ what: 'move', item, target: column }))}>
              <Column
                name={t(`workColumn.${column}`)}
                filter={{ ...filter, column }}
                all={countedWorkAddress({ ...listed, column })}
                renderCard={(item) => card('move', item)}
              />
            </DropZone>
          ))}
          {by === 'person' && people.slice(0, limit).map(({ id, name }) => (
            <DropZone key={id ?? 'nobody'} onDrop={drop((item) => ({ what: 'assign', item, person: id ? { id, label: name ?? '–' } : null }))}>
              <Column
                name={id ? name ?? '–' : t('workOrders.Unassigned')}
                filter={{ ...filter, ...(id ? { person: id } : { shown: 'Unassigned' }) }}
                all={countedWorkAddress({ ...listed, ...(id ? { person: id } : { show: 'Unassigned' }) })}
                renderCard={(item) => card('assign', item)}
              />
            </DropZone>
          ))}
          {shownBesides.map((name) => {
            const isRequest = name === 'WaitingForApproval';
            const column = (
              <Column
                name={t(`workColumn.${name}`)}
                filter={{ ...filter, ...(isRequest ? { measure: name } : { column: name }) }}
                all={isRequest ? inSite('/operations/approvals', site) : countedWorkAddress({ ...listed, column: name })}
                // What waits for an approval or was rejected is no work that somebody could move.
                renderCard={(item) => card(isRequest || name === 'Rejected' ? null : by === 'state' ? 'move' : 'assign', item)}
              />
            );
            return by === 'state' && name === 'InReview'
              ? <DropZone key={name} onDrop={drop((item) => ({ what: 'move', item, target: name }))}>{column}</DropZone>
              : <VStack key={name}>{column}</VStack>;
          })}
        </Grid>
      )}
      {by === 'person' && people.length > limit && (
        <HStack><Button label={t('workforce.morePeople', { count: people.length - limit })} onClick={() => setLimit(limit + PEOPLE_AT_ONCE)} /></HStack>
      )}
      {open?.what === 'move' && <WorkMoveDialog item={open.item} target={open.target} onClose={() => setOpen(null)} />}
      {open?.what === 'assign' && <WorkAssignDialog {...open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
