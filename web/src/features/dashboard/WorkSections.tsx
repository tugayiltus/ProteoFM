import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { CountTable } from '../reports/CountTable';
import { FigureCard } from '../reports/FigureCard';
import { RepairTimeCard } from '../reports/RepairTimeCard';
import type { Period } from '../reports/period';
import type { Dashboard } from '../reports/reports';
import { useAmounts } from '../reports/useAmounts';
import { usePeriodText } from '../reports/usePeriodText';
import { typeName } from '../workCatalog/workCatalog';
import { countedWorkAddress, MEASURES, workOrderAddress } from '../workOrders/workOrders';

const FIGURE_WIDTH = 200;
const FIGURES_IN_A_ROW = 4;
const FIGURES = {
  Open: 'open', Unassigned: 'unassigned', Overdue: 'overdue', DueToday: 'dueToday', WaitingForApproval: 'waitingForApproval',
  Completed: 'completed', Cancelled: 'cancelled',
} as const satisfies Record<(typeof MEASURES)[number], keyof NonNullable<Dashboard['summary']>>;

interface Props { dashboard: Dashboard; summary: NonNullable<Dashboard['summary']>; site: string | null; period: Period }

/** The figures about work. Each one leads to the list with the work that it has counted. */
export function WorkSections({ dashboard: { dueToday, openByWorkType, repairTime }, summary, site, period }: Props) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  const { count } = useAmounts();
  const periodText = usePeriodText();
  const dueTodayAddress = countedWorkAddress({ period, site, measure: 'DueToday' });
  return (
    <>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('dashboard.figures')}</Heading>
        <Text type="supporting" color="secondary">{t('dashboard.asOf', { period: periodText(period), time: dateTime(summary.asOf) })}</Text>
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
          {MEASURES.map((measure) => {
            // The server leaves out a figure that this person may not see. That is not zero.
            const figure = summary[FIGURES[measure]];
            return figure !== null && (
              <FigureCard
                key={measure}
                name={t(`workMeasure.${measure}`)}
                value={count(figure)}
                href={countedWorkAddress({ period, site, measure })}
              />
            );
          })}
          {repairTime && <RepairTimeCard time={repairTime} />}
        </Grid>
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('workMeasure.DueToday')}</Heading>
        {dueToday.length === 0 ? <Text>{t('dashboard.noneDueToday')}</Text> : (
          <List hasDividers aria-label={t('workMeasure.DueToday')}>
            {dueToday.map(({ id, title, number, place, dueAt, timeZone, isSample }) => (
              <ListItem
                key={id}
                label={sampleName(t, { name: title, isSample })}
                description={<Text type="supporting">{[number, placeName(place), dueAt && dateTimeIn(timeZone, dueAt)].filter(Boolean).join(' · ')}</Text>}
                href={workOrderAddress(id)}
              />
            ))}
          </List>
        )}
        {summary.dueToday > dueToday.length && <Link href={dueTodayAddress}>{t('dashboard.allDueToday')}</Link>}
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('dashboard.openByType')}</Heading>
        {openByWorkType.length === 0 ? <Text>{t('dashboard.noOpen')}</Text> : (
          <CountTable
            label={t('dashboard.openByType')}
            nameHeader={t('approvals.workType')}
            countHeader={t('workMeasure.Open')}
            rows={openByWorkType.map(({ workType, count: open }) => ({
              id: workType.id,
              name: typeName(t, workType),
              href: countedWorkAddress({ period, site, measure: 'Open', type: workType.id }),
              count: open,
            }))}
          />
        )}
      </VStack>
    </>
  );
}
