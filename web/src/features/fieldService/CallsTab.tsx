import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { FoldedFilters } from '../../shell/FoldedFilters';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { fullName } from '../departments/departments';
import { PeriodFilter } from '../reports/PeriodFilter';
import { SiteFilter } from '../reports/SiteFilter';
import { periodOf } from '../reports/period';
import { useAllTeams } from '../teams/teams';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { MEASURES, WORK_STATUSES } from '../workOrders/workOrders';
import { useAllDepartments } from '../workforce/schedule';
import { useTypeOptions } from '../workforce/useTypeOptions';
import { CallTable } from './CallTable';
import { CALL_SOURCES, useCallExport, useCalls } from './fieldService';

const CALL_RIGHTS = ['ManageWorkOrders'] as const;
/** Everything that narrows the list. The part of the page is no filter. */
const FILTERS = ['search', 'site', 'source', 'status', 'priority', 'team', 'callerDepartment', 'type', 'measure', 'today', 'from', 'to'] as const;

/** Those that a person needs less often. */
const FOLDED = ['priority', 'type', 'measure', 'team', 'callerDepartment'] as const;

/** Every call and request that the call centre looks after, with the filters in the address. */
export function CallsTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  // One right shows teams and departments.
  const canSeeTeams = isAllowedSomewhere(useSignedIn(), 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data: departments, error: departmentsError } = useAllDepartments(canSeeTeams);
  const type = address.id('type');
  const { options: types, error: typesError } = useTypeOptions(type ? [type] : []);
  const filter = {
    search: useDebounced(address.search),
    site: address.id('site'),
    source: oneOf(CALL_SOURCES, address.text('source')),
    status: oneOf(WORK_STATUSES, address.text('status')),
    priority: oneOf(PRIORITIES, address.text('priority')),
    team: address.id('team'),
    callerDepartment: address.id('callerDepartment'),
    type,
    measure: oneOf(MEASURES, address.text('measure')),
    period: periodOf(address.text),
  };
  const { data, error } = useCalls(filter, address.page);
  const file = useCallExport(filter);
  const choice = <T extends string>(name: string, label: string, any: string, value: T | null, options: { value: string; label: string }[], hasSearch = false) => (
    <Selector
      label={label}
      value={value}
      placeholder={any}
      options={options}
      onChange={(next: string | null) => address.change(name, next)}
      hasClear
      hasSearch={hasSearch}
    />
  );
  const exportAs = (format: 'Csv' | 'Xlsx', label: string) => (
    <Button
      label={label}
      onClick={() => file.mutate(format)}
      isLoading={file.isPending && file.variables === format}
      isDisabled={file.isPending || !data}
    />
  );
  return (
    <VStack gap={6}>
      <ProblemBanner error={teamsError ?? departmentsError ?? typesError} />
      <ProblemBanner error={file.error} />
      {file.data && <Done text={t('reports.saved', { name: file.data })} />}
      <HStack gap={2} wrap="wrap">
        {exportAs('Csv', t('reports.csv'))}
        {exportAs('Xlsx', t('reports.xlsx'))}
        {FILTERS.some((name) => address.text(name)) && (
          <Button
            label={t('fieldService.clearFilter')}
            onClick={() => address.changeAll(Object.fromEntries(FILTERS.map((name) => [name, null])))}
          />
        )}
      </HStack>
      <ListFrame
        address={address}
        searchLabel={t('fieldService.searchCalls')}
        filters={(
          <>
            <PeriodFilter address={address} period={filter.period} />
            <SiteFilter address={address} rights={CALL_RIGHTS} />
            {choice('source', t('fieldService.source'), t('fieldService.anySource'), filter.source, CALL_SOURCES.map((value) => ({ value, label: t(`fieldService.sources.${value}`) })))}
            {choice('status', t('requests.status'), t('workOrders.anyStatus'), filter.status, WORK_STATUSES.map((value) => ({ value, label: statusName(value) })))}
          </>
        )}
        moreFilters={(
          <FoldedFilters number={FOLDED.filter((name) => filter[name] !== null).length}>
            <HStack gap={3} wrap="wrap" vAlign="end">
              {choice('priority', t('requestCategories.priority'), t('workOrders.anyPriority'), filter.priority, PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) })))}
              {choice('type', t('approvals.workType'), t('reports.anyType'), filter.type, types, true)}
              {choice('measure', t('reports.measure'), t('reports.anyMeasure'), filter.measure, MEASURES.map((value) => ({ value, label: t(`workMeasure.${value}`) })))}
              {canSeeTeams && choice('team', t('approvals.team'), t('workOrders.anyTeam'), filter.team, (teams ?? []).map(({ id, name }) => ({ value: id, label: name })), true)}
              {canSeeTeams && choice(
                'callerDepartment', t('fieldService.callerDepartment'), t('schedule.anyDepartment'), filter.callerDepartment,
                (departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) })), true,
              )}
            </HStack>
          </FoldedFilters>
        )}
        none={t('fieldService.noCalls')}
        error={error}
        data={data}
      >
        <CallTable items={data?.items ?? []} address={address} />
      </ListFrame>
    </VStack>
  );
}
