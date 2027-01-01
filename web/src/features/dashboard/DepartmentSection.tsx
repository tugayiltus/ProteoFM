import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { FigureCard } from '../reports/FigureCard';
import type { Period } from '../reports/period';
import { useWorkDistribution, type WorkShare } from '../reports/reports';
import { useAmounts } from '../reports/useAmounts';
import { useAllTeams } from '../teams/teams';
import { countedWorkAddress, MAIN_COLUMNS } from '../workOrders/workOrders';

const CARD_WIDTH = 220;
const COUNT_OF = {
  New: 'new', Read: 'read', Started: 'started', Paused: 'paused', Finished: 'finished', Cancelled: 'cancelled',
} as const satisfies Record<(typeof MAIN_COLUMNS)[number], keyof WorkShare['columns']>;

/** How much work of the period each department has. The people and the states of the board count the same work. */
export function DepartmentSection({ address, site, period }: { address: ReturnType<typeof useAddressFilter>; site: string | null; period: Period }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const canSeeTeams = isAllowedSomewhere(useSignedIn(), 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const team = address.id('team');
  const { data, error } = useWorkDistribution({ site, team, department: null, type: null, period });
  const states = ({ columns }: WorkShare) => MAIN_COLUMNS
    .map((column) => ({ column, value: columns[COUNT_OF[column]] }))
    .filter(({ value }) => value > 0)
    .map(({ column, value }) => t('dashboard.figure', { name: t(`workColumn.${column}`), count: count(value) }))
    .join(', ');
  return (
    <VStack gap={3}>
      <HStack gap={3} wrap="wrap" vAlign="end" hAlign="between">
        <VStack gap={1}>
          <Heading level={3} accessibilityLevel={2}>{t('dashboard.byDepartment')}</Heading>
          {data && <Text color="secondary">{t('dashboard.figure', { name: t('dashboard.allWork'), count: count(data.total) })}</Text>}
        </VStack>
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
      </HStack>
      <ProblemBanner error={error ?? teamsError} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.departments.length === 0 && <Text color="secondary">{t('dashboard.noDepartmentWork')}</Text>}
      <Grid columns={{ minWidth: CARD_WIDTH }} gap={3}>
        {data?.departments.map((share) => (
          <FigureCard
            key={share.id ?? ''}
            name={share.id ? share.name ?? '–' : t('dashboard.noDepartment')}
            value={count(share.total)}
            note={states(share)}
            // The list has no filter for work without a department.
            {...(share.id && { href: countedWorkAddress({ period, site, ...(team && { team }), department: share.id }) })}
          />
        ))}
      </Grid>
    </VStack>
  );
}
