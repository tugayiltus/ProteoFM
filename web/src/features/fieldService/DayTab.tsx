import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFilters } from '../../shell/ListFilters';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, type useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { dayOf } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { fullName } from '../departments/departments';
import { useAllTeams } from '../teams/teams';
import { SitePicker } from '../workforce/SitePicker';
import { firstTimeOn, stepFrom, useAllDepartments, useToday, type PoolItem } from '../workforce/schedule';
import { usePlannedSites, type PlannedSite } from '../workforce/workforce';
import { OpenWork } from './OpenWork';
import { PeopleOfDay } from './PeopleOfDay';
import { PlanVisitDialog } from './PlanVisitDialog';
import { VisitList } from './VisitList';
import { useFieldDay } from './fieldService';

interface Props { address: ReturnType<typeof useAddressFilter> }

/** The people, the visits and the open work of one site on one day. */
function SiteDay({ sites, site: { id: site, timeZone: siteZone }, address }: Props & {
  sites: readonly PlannedSite[]; site: PlannedSite & { timeZone: string };
}) {
  const { t } = useTranslation();
  const { day: write, dateTimeIn } = useDates();
  const today = useToday(siteZone);
  // One right shows teams and departments.
  const canSeeTeams = isAllowedSomewhere(useSignedIn(), 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data: departments, error: departmentsError } = useAllDepartments(canSeeTeams);
  const day = dayOf(address.text('day')) ?? today;
  const filter = { site, team: address.id('team'), department: address.id('department') };
  const { data, error, refetch, isFetching } = useFieldDay(filter, useDebounced(address.search), day, address.page);
  const [planned, setPlanned] = useState<PoolItem | null>(null);
  const [done, setDone] = useState<string | null>(null);
  // Planned work leaves the list, and its button goes with it.
  useFocusAfter(planned !== null);
  const timeZone = data?.timeZone ?? siteZone;
  return (
    <VStack gap={6}>
      {done && <Done text={done} />}
      <ProblemBanner error={teamsError ?? departmentsError} />
      <HStack gap={3} wrap="wrap" vAlign="end">
        <SitePicker sites={sites} value={site} onChange={(next) => address.change('site', next)} />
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
        {canSeeTeams && (
          <Selector
            label={t('departments.department')}
            value={filter.department}
            placeholder={t('schedule.anyDepartment')}
            options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
            onChange={(value) => address.change('department', value)}
            hasClear
            hasSearch
          />
        )}
        <DayInput label={t('schedule.day')} input={{ value: day, onChange: (next) => address.change('day', next || null), isRequired: false }} />
        <Button label={t('maintenance.earlier')} onClick={() => address.change('day', stepFrom('day', day, -1))} />
        <Button label={t('maintenance.today')} onClick={() => address.change('day', null)} />
        <Button label={t('maintenance.later')} onClick={() => address.change('day', stepFrom('day', day, 1))} />
      </HStack>
      <ListFilters address={address} searchLabel={t('people.search')} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <HStack gap={3} wrap="wrap" vAlign="center">
          {/* The page does not read by itself, so it says how old it is. */}
          <Text color="secondary">{t('fieldService.readAt', { time: dateTimeIn(timeZone, data.readAt) })}</Text>
          <Button label={t('fieldService.readAgain')} isLoading={isFetching} onClick={() => void refetch()} />
        </HStack>
      )}
      {data && (
        <VStack gap={3}>
          <Heading level={3} accessibilityLevel={2}>{t('fieldService.visitsOn', { day: write(day) })}</Heading>
          {data.visits.length === 0
            ? <Text color="secondary">{t('fieldService.noVisitsOn')}</Text>
            : <VisitList label={t('fieldService.visits')} visits={data.visits} timeZone={timeZone} address={address} />}
        </VStack>
      )}
      {data && (
        <VStack gap={3}>
          <Heading level={3} accessibilityLevel={2}>{t('fieldService.people')}</Heading>
          <Text color="secondary">{t('fieldService.peopleHelp')}</Text>
          {data.total === 0 && <Text color="secondary">{t('workforce.nobody')}</Text>}
          {data.people.length > 0 && <PeopleOfDay people={data.people} timeZone={timeZone} />}
          {data.total > PAGE_SIZE && (
            <Pagination label={t('checks.pages', { list: t('fieldService.people') })} page={address.page} onChange={(page) => address.change('page', String(page))} totalItems={data.total} pageSize={PAGE_SIZE} />
          )}
        </VStack>
      )}
      <OpenWork
        key={`${filter.team} ${filter.department}`}
        filter={filter}
        onPlan={(item) => {
          setDone(null);
          setPlanned(item);
        }}
      />
      {planned && (
        <PlanVisitDialog
          work={{ ...planned.work, estimateMinutes: planned.estimateMinutes }}
          site={site}
          timeZone={timeZone}
          start={firstTimeOn(day, undefined, timeZone)}
          onDone={(work) => setDone(t('fieldService.visitPlanned', { work }))}
          onClose={() => setPlanned(null)}
        />
      )}
    </VStack>
  );
}

/** The day of the technicians. It is a list, because no map service is connected. */
export function DayTab({ address }: Props) {
  const { t } = useTranslation();
  const { timeZone } = useSignedIn().organization;
  const { sites, error } = usePlannedSites();
  const site = sites?.find(({ id }) => id === address.id('site')) ?? sites?.[0];
  return (
    <>
      <ProblemBanner error={error} />
      {!sites && !error && <Spinner label={t('common.loading')} />}
      {sites?.length === 0 && <EmptyState title={t('schedule.noSite')} headingLevel={2} />}
      {sites && site && <SiteDay key={site.id} sites={sites} site={{ ...site, timeZone: site.timeZone ?? timeZone }} address={address} />}
    </>
  );
}
