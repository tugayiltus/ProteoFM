import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFirstDay, type FirstDay } from '../../shell/usePreferences';
import { useSignedIn } from '../../shell/useSignedIn';
import { dayOf } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { MonthBoard, WeekBoard } from './Board';
import { PeriodCounts } from './PeriodCounts';
import { PeriodTable } from './PeriodTable';
import { addDays, addMonths, firstOfMonth, firstOfWeek, lastOfMonth } from './days';
import { FieldProblems } from './labels';
import { PERIOD_STATUSES, PLANS_ADDRESS, todayIn, useBoard, usePeriodCounts, usePeriods, type PeriodFilter } from './maintenance';

const VIEWS = ['week', 'month', 'list'] as const;
type View = (typeof VIEWS)[number];
const WEEK = 7;

/** The days that a board shows. The list has the days of the month, unless the person chose others. */
function rangeOf(view: View, day: string, start: FirstDay): { from: string; to: string } {
  if (view === 'week') {
    const from = firstOfWeek(day, start);
    return { from, to: addDays(from, WEEK - 1) };
  }

  const [first, last] = [firstOfMonth(day), lastOfMonth(day)];
  return view === 'month' ? { from: firstOfWeek(first, start), to: addDays(firstOfWeek(last, start), WEEK - 1) } : { from: first, to: last };
}

function Boards({ view, day, filter }: { view: 'week' | 'month'; day: string; filter: PeriodFilter }) {
  const { t } = useTranslation();
  const { data, error } = useBoard(filter);
  const isTooMuch = data !== undefined && data.items.length < data.total;
  return (
    <>
      <ProblemBanner error={error} />
      <FieldProblems error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {isTooMuch && <Banner status="warning" title={t('maintenance.tooMuch', { count: data.total })} />}
      {data?.total === 0 && <EmptyState title={t('maintenance.noPeriods')} />}
      {data && !isTooMuch && data.total > 0 && view === 'week' && <WeekBoard periods={data.items} from={filter.from} />}
      {data && !isTooMuch && data.total > 0 && view === 'month' && <MonthBoard periods={data.items} from={day} />}
    </>
  );
}

function List({ address, filter, range }: {
  address: ReturnType<typeof useAddressFilter>; filter: PeriodFilter; range: ReturnType<typeof rangeOf>;
}) {
  const { t } = useTranslation();
  const { data, error } = usePeriods(filter, address.page);
  // The first day never lies after the last one: the other end moves along.
  const change = (name: 'from' | 'to', next: string) => {
    const day = next || range[name];
    address.changeAll({
      from: name === 'to' && day < filter.from ? day : filter.from,
      to: name === 'from' && day > filter.to ? day : filter.to,
      [name]: next || null,
    });
  };
  const input = (name: 'from' | 'to') => (
    { value: filter[name], onChange: (next: string) => change(name, next), isRequired: false }
  );
  return (
    <>
      <FieldProblems error={error} />
      <ListFrame
        address={address}
        filters={(
          <>
            <DayInput label={t('maintenance.from')} input={input('from')} />
            <DayInput label={t('maintenance.to')} input={input('to')} />
          </>
        )}
        none={t('maintenance.noPeriods')}
        error={error}
        data={data}
      >
        <PeriodTable periods={data?.items ?? []} />
      </ListFrame>
    </>
  );
}

/** The periods of all plans as a week, as a month and as a list. The address keeps what is shown. */
export default function CalendarPage() {
  const { t, i18n } = useTranslation();
  const { timeZone, day: write } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [today] = useState(() => todayIn(timeZone));
  const view = oneOf(VIEWS, address.text('view')) ?? 'week';
  const day = dayOf(address.text('day')) ?? today;
  const firstDay = useFirstDay();
  const range = rangeOf(view, day, firstDay);
  const chosen = view === 'list' ? { from: dayOf(address.text('from')), to: dayOf(address.text('to')) } : null;
  const site = address.id('site');
  const asset = address.id('asset');
  const category = address.id('category');
  const status = oneOf(PERIOD_STATUSES, address.text('status'));
  const filter: PeriodFilter = {
    from: chosen?.from ?? range.from, to: chosen?.to ?? range.to, site, asset, plan: null, category, status,
  };
  // The numbers show all categories and states, also while the board shows only some of them.
  const counts = usePeriodCounts({ ...filter, category: null, status: null });
  const { data: tree, error: treeError } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ManageWorkOrders', id));
  const found = [...new Map((counts.data ?? []).map((one) => [one.category.id, one.category])).values()];
  // Other days can have no period of the chosen category. It still filters, so it must stay in the choice.
  const [kept, setKept] = useState<(typeof found)[number] | null>(null);
  const present = found.find(({ id }) => id === category);
  if (present && (present.id !== kept?.id || present.name !== kept.name)) {
    setKept(present);
  }

  const missing = { id: category ?? '', name: kept?.id === category ? kept.name : t('maintenance.chosenCategory') };
  const categories = category && !present ? [...found, missing] : found;
  // Another time shows other days, so days that the person chose for the list do not stay.
  const go = (next: string | null) => address.changeAll({ day: next, from: null, to: null });
  // Steps and views start from what is shown. The list can show days that the day in the address does not belong to.
  const start = chosen?.from ?? chosen?.to ? filter.from : day;
  const step = (count: number) => go(view === 'week' ? addDays(start, count * WEEK) : addMonths(start, count));
  const month = new Intl.DateTimeFormat(i18n.language, { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(firstOfMonth(day)));
  return (
    <Page title={t('maintenance.calendar')} actions={<Link href={PLANS_ADDRESS}>{t('maintenance.plans')}</Link>}>
      <VStack gap={6}>
        <VStack gap={3}>
          <HStack gap={3} wrap="wrap" vAlign="center">
            <SegmentedControl
              label={t('maintenance.view')}
              value={view}
              onChange={(next) => address.changeAll({ view: next, day: start, from: null, to: null })}
            >
              {VIEWS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`maintenance.views.${one}`)} />)}
            </SegmentedControl>
            <HStack gap={2} wrap="wrap">
              <Button label={t('maintenance.earlier')} onClick={() => step(-1)} />
              <Button label={t('maintenance.today')} onClick={() => go(null)} />
              <Button label={t('maintenance.later')} onClick={() => step(1)} />
            </HStack>
          </HStack>
          <HStack gap={3} wrap="wrap" vAlign="end">
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map((item) => namedOption(t, item))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
            <Selector
              label={t('locations.state')}
              value={status}
              placeholder={t('maintenance.anyState')}
              options={PERIOD_STATUSES.map((value) => ({ value, label: t(`maintenance.status.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <Selector
              label={t('categories.category')}
              value={category}
              placeholder={t('approvals.anyCategory')}
              options={categories.map(({ id, name }) => ({ value: id, label: name }))}
              onChange={(value) => address.change('category', value)}
              hasClear
            />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
          </HStack>
        </VStack>
        <Heading level={3} accessibilityLevel={2}>
          {view === 'month' ? month : t('maintenance.range', { from: write(filter.from), to: write(filter.to) })}
        </Heading>
        {view === 'list' ? <List address={address} filter={filter} range={range} /> : <Boards view={view} day={day} filter={filter} />}
        <ProblemBanner error={counts.error ?? treeError} />
        {counts.data && counts.data.length > 0 && (
          <PeriodCounts
            counts={counts.data}
            linkTo={(id, state) => address.linkWith({ view: 'list', day, from: filter.from, to: filter.to, category: id, status: state })}
          />
        )}
      </VStack>
    </Page>
  );
}
