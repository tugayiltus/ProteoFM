import { Badge } from '@astryxdesign/core/Badge';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { inSite } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { StatusSign } from '../assets/AssetSigns';
import { assetAddress } from '../assets/assets';
import { FigureCard } from '../reports/FigureCard';
import type { Period } from '../reports/period';
import type { WorkOverview } from '../reports/reports';
import { useAmounts } from '../reports/useAmounts';
import { usePeriodText } from '../reports/usePeriodText';
import { typeName } from '../workCatalog/workCatalog';
import { countedWorkAddress, STAGES, type WorkStage } from '../workOrders/workOrders';
import { FiguresTable } from './FiguresTable';

const FIGURE_WIDTH = 200;
const FIGURES_IN_A_ROW = 4;
const ASSET_WIDTH = 160;
const FACT_WIDTH = 130;
const ALL_TIME: Period = { today: false, from: null, to: null };
const TODAY: Period = { today: true, from: null, to: null };
const COUNTS = { New: 'new', Read: 'read', Started: 'started', Completed: 'completed' } as const satisfies Record<WorkStage, keyof WorkOverview['today']>;
const WARNING_COLORS = { None: 'neutral', Watch: 'warning', Alert: 'error' } as const;
const TARGET_TEXTS = { NoData: 'targetNoData', Reached: 'targetReached', Missed: 'targetMissed' } as const;

interface Props { overview: WorkOverview; site: string | null; period: Period }

function Section({ title, help, children }: { title: string; help?: string; children: ReactNode }) {
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{title}</Heading>
      {help && <Text type="supporting" color="secondary">{help}</Text>}
      {children}
    </VStack>
  );
}

/** The day of the person: what is theirs, what is urgent, and how far the work is. Each figure opens exactly its records. */
export function DailySections({ overview, site, period }: Props) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const { day } = useDates();
  const periodText = usePeriodText();
  const { groups, highPriority, veryHighPriority, waitingForApproval, repairTarget, departments, types, completedSince } = overview;
  const periodName = periodText(period) ?? t('dashboard.allTime');
  const open = { period: ALL_TIME, site, measure: 'Open' } as const;
  const spans = [
    { name: t('period.today'), span: TODAY, counts: overview.today },
    { name: t('dashboard.allTime'), span: ALL_TIME, counts: overview.allTime },
    // The chosen days stand beside the two others only when they are something else.
    ...(period.today ? [] : [{ name: periodName, span: period, counts: overview.period }]),
  ];
  return (
    <>
      <Section title={t('dashboard.mine')} help={t('dashboard.mineHelp')}>
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
          {groups.map(({ group, open: value }) => group && (
            <FigureCard key={group} name={t(`workOrders.${group}`)} value={count(value)} href={countedWorkAddress({ ...open, show: group })} />
          ))}
        </Grid>
      </Section>
      <Section title={t('dashboard.attention')}>
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
          <FigureCard
            name={t('dashboard.veryHighPriority')}
            value={count(veryHighPriority)}
            href={countedWorkAddress({ ...open, priority: 'VeryHigh' })}
          />
          <FigureCard name={t('dashboard.highPriority')} value={count(highPriority)} href={countedWorkAddress({ ...open, priority: 'High' })} />
          {waitingForApproval !== null && (
            <FigureCard name={t('dashboard.toDecide')} value={count(waitingForApproval)} href={inSite('/operations/approvals', site)} />
          )}
          {repairTarget && <TargetCard target={repairTarget} />}
        </Grid>
      </Section>
      <Section title={t('dashboard.stages')} help={t('dashboard.stagesHelp')}>
        <FiguresTable
          label={t('dashboard.stages')}
          nameHeader={t('workStage.title')}
          headers={spans.map(({ name }) => name)}
          rows={STAGES.map((stage) => ({
            id: stage,
            name: t(`workStage.${stage}`),
            figures: spans.map(({ span, counts }) => ({ count: counts[COUNTS[stage]], href: countedWorkAddress({ period: span, site, stage }) })),
          }))}
        />
      </Section>
      {departments.length > 0 && (
        <Section title={t('dashboard.departments')} help={periodName}>
          <FiguresTable
            label={t('dashboard.departments')}
            nameHeader={t('departments.department')}
            headers={STAGES.map((stage) => t(`workStage.${stage}`))}
            rows={departments.map(({ id, name, stages }) => ({
              id,
              name,
              figures: STAGES.map((stage) => (
                { count: stages[COUNTS[stage]], href: countedWorkAddress({ period, site, stage, department: id }) }
              )),
            }))}
          />
        </Section>
      )}
      {types.length > 0 && (
        <Section title={t('dashboard.types')} help={t('dashboard.typesHelp', { day: day(completedSince) })}>
          <FiguresTable
            label={t('dashboard.types')}
            nameHeader={t('approvals.workType')}
            headers={[t('dashboard.waiting'), t('workStage.Completed')]}
            rows={types.map(({ workType, waiting, completed }) => ({
              id: workType.id,
              name: typeName(t, workType),
              figures: [
                { count: waiting, href: countedWorkAddress({ period: ALL_TIME, site, stage: 'New', type: workType.id }) },
                {
                  count: completed,
                  href: countedWorkAddress({ period: ALL_TIME, site, measure: 'CompletedLastSevenDays', type: workType.id }),
                },
              ],
            }))}
          />
        </Section>
      )}
    </>
  );
}

/** What repairs took beside what was promised for them. Without a promise there is no success and no failure. */
function TargetCard({ target: { actualHours, targetHours, count, state } }: { target: NonNullable<WorkOverview['repairTarget']> }) {
  const { t } = useTranslation();
  const { hours } = useAmounts();
  const target = targetHours === null ? '–' : hours(targetHours);
  return (
    <FigureCard
      name={t('dashboard.targetTitle')}
      value={actualHours === null ? '–' : hours(actualHours)}
      note={t(`dashboard.${TARGET_TEXTS[state]}`, { target, count })}
    />
  );
}

/** The critical assets with the level of their warning in words, and the last fault of each. */
export function WarningSection({ assets }: { assets: WorkOverview['criticalAssets'] }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  if (assets.length === 0) {
    return null;
  }

  return (
    <Section title={t('dashboard.warnings')} help={t('dashboard.warningsHelp')}>
      <Table<WorkOverview['criticalAssets'][number] & Record<string, unknown>>
        aria-label={t('dashboard.warnings')}
        idKey="id"
        data={assets.map((asset) => ({ ...asset }))}
        columns={[
          {
            key: 'name', header: t('requests.asset'), width: proportional(2, { minWidth: ASSET_WIDTH }),
            renderCell: ({ id, name }) => <Link href={assetAddress(id)}>{name}</Link>,
          },
          {
            key: 'warning', header: t('dashboard.warning'), width: proportional(1, { minWidth: FACT_WIDTH }),
            renderCell: ({ warning }) => <Badge variant={WARNING_COLORS[warning]} label={t(`dashboard.warning${warning}`)} />,
          },
          {
            key: 'status', header: t('assets.operatingStatus'), width: proportional(1, { minWidth: FACT_WIDTH }),
            renderCell: ({ operatingStatus }) => <StatusSign status={operatingStatus} />,
          },
          {
            key: 'fault', header: t('dashboard.lastFault'), width: proportional(1, { minWidth: FACT_WIDTH }),
            renderCell: ({ lastFaultAt }) => <Text>{lastFaultAt ? dateTime(lastFaultAt) : t('dashboard.noFault')}</Text>,
          },
        ]}
      />
    </Section>
  );
}
