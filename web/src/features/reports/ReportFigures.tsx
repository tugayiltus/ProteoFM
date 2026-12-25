import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { MEASURES } from '../workOrders/workOrders';
import { CountTable } from './CountTable';
import { FigureCard } from './FigureCard';
import { RepairTimeCard } from './RepairTimeCard';
import type { WorkOrderReport } from './reports';
import { useAmounts } from './useAmounts';

const FIGURE_WIDTH = 200;
const FIGURES_IN_A_ROW = 4;

type Measure = (typeof MEASURES)[number];

interface Props {
  report: WorkOrderReport;
  linkWith: (filters: Record<string, string | null>) => string;
}

/** The totals of the report and its two groupings. A figure narrows the report down to its work, a name in a group to that group. */
export function ReportFigures({ report: { asOf, totals, byTeam, byPerson }, linkWith }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { count, hoursOf, percent } = useAmounts();
  const { responseMet, responseEligible, resolutionMet, resolutionEligible } = totals.sla;
  // Without any target there is no share, and that is not zero percent.
  const share = (name: string, met: number, eligible: number) => (eligible === 0
    ? <FigureCard name={name} value="–" note={t('reports.noTarget')} />
    : <FigureCard name={name} value={percent(met, eligible)} note={t('reports.share', { met: count(met), eligible: count(eligible) })} />);
  const figure = (measure: Measure, value: number) => (
    <FigureCard name={t(`workMeasure.${measure}`)} value={count(value)} href={linkWith({ measure })} />
  );
  const groups = [
    { title: t('reports.byTeam'), header: t('approvals.team'), none: t('reports.noTeam'), filter: 'team', rows: byTeam },
    { title: t('reports.byPerson'), header: t('members.person'), none: t('workMeasure.Unassigned'), filter: 'person', rows: byPerson },
  ];
  return (
    <>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('dashboard.figures')}</Heading>
        <Text type="supporting" color="secondary">{t('reports.asOf', { time: dateTime(asOf) })}</Text>
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
          <FigureCard name={t('reports.total')} value={count(totals.total)} />
          {figure('Open', totals.open)}
          {figure('Overdue', totals.overdue)}
          {figure('Completed', totals.completed)}
          {figure('Cancelled', totals.cancelled)}
          <FigureCard name={t('reports.workTime')} value={hoursOf(totals.workMinutes)} />
          {share(t('reports.response'), responseMet, responseEligible)}
          {share(t('reports.resolution'), resolutionMet, resolutionEligible)}
          <RepairTimeCard time={totals.repairTime} />
        </Grid>
      </VStack>
      {groups.map(({ title, header, none, filter, rows }) => (
        <VStack key={filter} gap={2}>
          <Heading level={3} accessibilityLevel={2}>{title}</Heading>
          <CountTable
            label={title}
            nameHeader={header}
            countHeader={t('reports.total')}
            furtherHeaders={[t('workMeasure.Overdue'), t('workMeasure.Completed')]}
            rows={rows.map(({ id, name, total, overdue, completed }) => {
              // The report has no filter for work without a team or a person, so that row leads nowhere.
              const further = (measure: Measure, value: number) =>
                ({ count: value, ...(id && { href: linkWith({ [filter]: id, measure }) }) });
              return {
                id: id ?? 'none', name: name ?? none, ...(id && { href: linkWith({ [filter]: id }) }), count: total,
                further: [further('Overdue', overdue), further('Completed', completed)],
              };
            })}
          />
        </VStack>
      ))}
    </>
  );
}
