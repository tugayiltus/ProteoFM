import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { ViewLinks } from '../operationViews/ViewLinks';
import { useAllTeams } from '../teams/teams';
import { PRIORITIES, typeName, useAllWorkTypes } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { MEASURES, WORK_STATUSES } from '../workOrders/workOrders';
import { PeriodFilter } from './PeriodFilter';
import { ReportFigures } from './ReportFigures';
import { ReportTable } from './ReportTable';
import { SiteFilter } from './SiteFilter';
import { periodOf } from './period';
import { useExport, useReport } from './reports';

/** A request that waits or was rejected never was work, so no report counts it. */
const REPORT_STATUSES = WORK_STATUSES.filter((status) => status !== 'Rejected');
const REPORT_RIGHTS = ['ViewReports'] as const;

/** Counts, groups and lists the work that matches the filters, and gives the same as a file. */
export default function ReportPage() {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const account = useSignedIn();
  const address = useAddressFilter();
  const filter = {
    site: address.id('site'),
    team: address.id('team'),
    person: address.id('person'),
    type: address.id('type'),
    status: oneOf(REPORT_STATUSES, address.text('status')),
    priority: oneOf(PRIORITIES, address.text('priority')),
    measure: oneOf(MEASURES, address.text('measure')),
    period: periodOf(address.text),
  };
  const { data, error } = useReport(filter, address.page);
  const file = useExport(filter);
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data: types, error: typesError } = useAllWorkTypes(isAllowedSomewhere(account, 'ViewWorkOrders'));
  const person = data?.byPerson.find(({ id }) => id === filter.person)?.name;
  const exportAs = (format: 'Csv' | 'Xlsx', label: string) => (
    <Button
      label={label}
      onClick={() => file.mutate(format)}
      isLoading={file.isPending && file.variables === format}
      isDisabled={file.isPending || !data}
    />
  );
  return (
    <Page title={t('reports.title')} actions={<>{exportAs('Csv', t('reports.csv'))}{exportAs('Xlsx', t('reports.xlsx'))}</>}>
      <ProblemBanner error={file.error} />
      {file.data && <Done text={t('reports.saved', { name: file.data })} />}
      <ListFrame
        address={address}
        filters={(
          <>
            <PeriodFilter address={address} period={filter.period} />
            <SiteFilter address={address} rights={REPORT_RIGHTS} />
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
            <Selector
              label={t('approvals.workType')}
              value={filter.type}
              placeholder={t('reports.anyType')}
              options={(types ?? []).map((one) => ({ value: one.id, label: typeName(t, one) }))}
              onChange={(value) => address.change('type', value)}
              hasClear
              hasSearch
            />
            <Selector
              label={t('reports.measure')}
              value={filter.measure}
              placeholder={t('reports.anyMeasure')}
              options={MEASURES.map((value) => ({ value, label: t(`workMeasure.${value}`) }))}
              onChange={(value) => address.change('measure', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={filter.status}
              placeholder={t('workOrders.anyStatus')}
              options={REPORT_STATUSES.map((value) => ({ value, label: statusName(value) }))}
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
            {filter.person && (
              <Token
                label={person ? t('reports.chosenPerson', { name: person }) : t('activity.chosenPerson')}
                onRemove={() => address.change('person', null)}
              />
            )}
          </>
        )}
        none={t('workOrders.none')}
        error={error ?? teamsError ?? typesError}
        data={data?.rows}
      >
        {data && <ReportFigures report={data} linkWith={address.linkWith} />}
        {data && <ReportTable rows={data.rows.items} />}
      </ListFrame>
      <ViewLinks address={address} />
    </Page>
  );
}
