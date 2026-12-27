import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListSearch } from '../../shell/ListSearch';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, type useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useFirstDay } from '../../shell/usePreferences';
import { useSignedIn } from '../../shell/useSignedIn';
import { dayOf } from '../../shell/zonedTime';
import { oneOf } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useAllTeams } from '../teams/teams';
import { BulkOutcome } from '../workOrders/BulkOutcome';
import { DayBoard, MonthBoard, StatusBoard, WeekBoard } from './Boards';
import { BookingDialog } from './BookingDialog';
import { DispatchDialog, type Outcome } from './DispatchDialog';
import { HandoverDialog } from './HandoverDialog';
import { Pool } from './Pool';
import { ReleaseDialog } from './ReleaseDialog';
import { SitePicker } from './SitePicker';
import { placedAt, type OpenBooking, type Target } from './booking';
import {
  daysOf, firstTimeOn, placeBooking, POOL_KINDS, sameTimeOn, SCHEDULE_VIEWS, startAt, stepFrom, useAllDepartments, useCapacity, useToday,
  type Placed, type PoolItem, type ScheduleFilter,
} from './schedule';
import type { Held, Place, ScheduleActions } from './scheduleActions';
import { useTypeOptions } from './useTypeOptions';
import type { PlannedSite } from './workforce';

const GROUPS = ['person', 'status'] as const;

type Asked =
  | { what: 'book'; item: PoolItem; target: Target }
  | { what: 'move' | 'handover' | 'release'; booking: OpenBooking; target: Target }
  | { what: 'dispatch'; workOrderIds: string[] };

/** The open work and the board of one site. The address keeps what is shown, so every view has the same filters. */
export function SchedulePanel({ sites, site: { id: site, timeZone: siteZone }, address }: {
  sites: readonly PlannedSite[]; site: PlannedSite & { timeZone: string }; address: ReturnType<typeof useAddressFilter>;
}) {
  const { t } = useTranslation();
  const { day: write } = useDates();
  const account = useSignedIn();
  const today = useToday(siteZone);
  // One right shows teams and departments.
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data: departments, error: departmentsError } = useAllDepartments(canSeeTeams);
  const { options: types, error: typesError } = useTypeOptions();
  const view = oneOf(SCHEDULE_VIEWS, address.text('view')) ?? 'week';
  const by = oneOf(GROUPS, address.text('by')) ?? 'person';
  const kind = oneOf(POOL_KINDS, address.text('kind')) ?? 'Unassigned';
  const day = dayOf(address.text('day')) ?? today;
  const { from, days, to } = daysOf(view, day, useFirstDay());
  const filter: ScheduleFilter = { site, team: address.id('team'), department: address.id('department') };
  const workType = address.id('type');
  const { data, error } = useCapacity(filter, useDebounced(address.search), from, days, address.page);
  const [held, hold] = useState<Held | null>(null);
  const [placed, place] = useState<Placed | null>(null);
  const [asked, ask] = useState<Asked | null>(null);
  const [done, setDone] = useState<{ text: string } | { outcome: Outcome } | null>(null);
  // Planned work leaves the list and a released booking the board, and their buttons go with them.
  useFocusAfter(asked !== null);
  const timeZone = data?.timeZone ?? siteZone;
  const people = placeBooking(data?.items ?? [], placed, timeZone);
  const open = (next: Asked) => {
    setDone(null);
    ask(next);
  };
  const close = () => {
    // A cancelled drop goes back as well.
    place(null);
    ask(null);
  };
  const personOf = (id: string | undefined) => data?.items.find((person) => person.id === id);
  const plan = (item: PoolItem, at: Place) => {
    const membershipId = at.membershipId ?? item.assigneeId ?? '';
    open({ what: 'book', item, target: { membershipId, ...(at.instant ? startAt(at.instant, timeZone) : firstTimeOn(at.day, personOf(membershipId), timeZone)) } });
  };
  const actions: ScheduleActions = {
    hold,
    change: (what, booking, membershipId) => open({ what, booking, target: { membershipId, ...startAt(booking.startsAt, timeZone) } }),
    drop: (at) => {
      hold(null);
      if (held && 'item' in held) {
        plan(held.item, at);
      } else if (held) {
        const { booking } = held;
        const target = {
          membershipId: at.membershipId ?? held.membershipId,
          ...(at.instant ? startAt(at.instant, timeZone) : sameTimeOn(at.day, booking, timeZone)),
        };
        place(placedAt(booking, target, timeZone));
        open({ what: 'move', booking, target });
      }
    },
  };
  const change = (values: Record<string, string | null>) => address.changeAll(values);
  const dialog = { site, timeZone, onPlace: place, onDone: (text: string) => setDone({ text }), onClose: close };
  return (
    <VStack gap={6}>
      {done && ('text' in done ? <Done text={done.text} /> : <BulkOutcome outcome={done.outcome} />)}
      <ProblemBanner error={teamsError ?? departmentsError ?? typesError} />
      <HStack gap={3} wrap="wrap" vAlign="end">
        <SitePicker sites={sites} value={site} onChange={(next) => change({ site: next })} />
        {canSeeTeams && (
          <Selector
            label={t('approvals.team')}
            value={filter.team}
            placeholder={t('workOrders.anyTeam')}
            options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => change({ team: value })}
            hasClear
            hasSearch
          />
        )}
        {canSeeTeams && (
          <Selector
            label={t('departments.department')}
            value={filter.department}
            placeholder={t('schedule.anyDepartment')}
            options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
            onChange={(value) => change({ department: value })}
            hasClear
            hasSearch
          />
        )}
        <Selector
          label={t('approvals.workType')}
          value={workType}
          placeholder={t('procedures.anyWorkType')}
          options={types}
          onChange={(value) => change({ type: value })}
          hasClear
          hasSearch
        />
      </HStack>
      <VStack gap={3}>
        <Heading level={3} accessibilityLevel={2}>{t('schedule.pool')}</Heading>
        <Pool
          key={[filter.team, filter.department, workType, kind].join(' ')}
          filter={filter}
          workType={workType}
          kind={kind}
          onKind={(next) => change({ kind: next })}
          hold={hold}
          onPlan={(item) => plan(item, { day })}
          onPropose={(workOrderIds) => open({ what: 'dispatch', workOrderIds })}
        />
      </VStack>
      <VStack gap={3}>
        <Heading level={3} accessibilityLevel={2}>
          {view === 'day' ? write(from) : t('maintenance.range', { from: write(from), to: write(to) })}
        </Heading>
        <HStack gap={3} wrap="wrap" vAlign="center">
          <SegmentedControl label={t('maintenance.view')} value={view} onChange={(next) => change({ view: next, day })}>
            {SCHEDULE_VIEWS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`schedule.views.${one}`)} />)}
          </SegmentedControl>
          <SegmentedControl label={t('schedule.by')} value={by} onChange={(next) => change({ by: next })}>
            {GROUPS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`schedule.groups.${one}`)} />)}
          </SegmentedControl>
          <HStack gap={2} wrap="wrap">
            <Button label={t('maintenance.earlier')} onClick={() => change({ day: stepFrom(view, day, -1) })} />
            <Button label={t('maintenance.today')} onClick={() => change({ day: null })} />
            <Button label={t('maintenance.later')} onClick={() => change({ day: stepFrom(view, day, 1) })} />
          </HStack>
        </HStack>
        <ListSearch label={t('people.search')} value={address.search} onChange={(text) => address.change('search', text)} />
        <ProblemBanner error={error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data?.total === 0 && <EmptyState title={t('workforce.nobody')} />}
        {data && people.length > 0 && by === 'status' && <StatusBoard people={people} timeZone={timeZone} actions={actions} />}
        {data && people.length > 0 && by === 'person' && view === 'day' && <DayBoard people={people} day={day} timeZone={timeZone} actions={actions} />}
        {data && people.length > 0 && by === 'person' && view === 'week' && <WeekBoard people={people} day={from} timeZone={timeZone} actions={actions} />}
        {data && people.length > 0 && by === 'person' && view === 'month' && (
          <MonthBoard people={people} day={day} timeZone={timeZone} actions={actions} dayLink={(one) => address.linkWith({ view: 'day', day: one })} />
        )}
        {data && data.total > PAGE_SIZE && (
          <Pagination page={address.page} onChange={(page) => change({ page: String(page) })} totalItems={data.total} pageSize={PAGE_SIZE} />
        )}
      </VStack>
      {asked?.what === 'book' && <BookingDialog {...dialog} subject={asked} target={asked.target} />}
      {asked?.what === 'move' && <BookingDialog {...dialog} subject={asked} target={asked.target} />}
      {asked?.what === 'handover' && <HandoverDialog {...dialog} booking={asked.booking} target={asked.target} />}
      {asked?.what === 'release' && <ReleaseDialog booking={asked.booking} onDone={dialog.onDone} onClose={close} />}
      {asked?.what === 'dispatch' && (
        <DispatchDialog site={site} workOrderIds={asked.workOrderIds} onDone={(outcome) => setDone({ outcome })} onClose={close} />
      )}
    </VStack>
  );
}
