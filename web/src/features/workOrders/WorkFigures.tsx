import { Grid } from '@astryxdesign/core/Grid';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { FigureCard } from '../reports/FigureCard';
import { useAmounts } from '../reports/useAmounts';
import type { WorkFilter } from './workFilter';
import { countedWorkAddress, workOrderRoot } from './workOrders';

/** The narrowest figure, in pixels. On a phone two of them stand beside each other. */
const FIGURE_WIDTH = 120;
const FIGURES = [
  ['Open', 'open'], ['Overdue', 'overdue'], ['DueToday', 'dueToday'], ['Unassigned', 'unassigned'], ['WaitingForApproval', 'waitingForApproval'],
] as const;

/** What needs somebody now, at the chosen site, for the chosen team and type. Each figure opens exactly the work that it has counted. */
export function WorkFigures({ filter, view = null }: {
  filter?: Partial<Pick<WorkFilter, 'site' | 'team' | 'type' | 'measure'>>;
  view?: string | null;
}) {
  const { site = null, team = null, type = null, measure = null } = filter ?? {};
  const { t } = useTranslation();
  const { count } = useAmounts();
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), ...(team && { teamId: team }), ...(type && { workTypeId: type }) };
  const { data, error } = useQuery({
    queryKey: [...workOrderRoot(orgId), 'summary', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/summary', { params: { path: { orgId }, query }, signal })),
  });
  const shown = data ? FIGURES.flatMap(([name, key]) => (data[key] === null ? [] : [{ name, value: data[key] }])) : [];
  return (
    <>
      <ProblemBanner error={error} />
      {data && (
        <Grid columns={{ minWidth: FIGURE_WIDTH, max: shown.length }} gap={2} role="group" aria-label={t('workOrders.figures')}>
          {shown.map(({ name, value }) => (
            <FigureCard
              key={name}
              name={t(`workMeasure.${name}`)}
              value={count(value)}
              href={countedWorkAddress({ period: { today: false, from: null, to: null }, site, team, type, measure: name, view })}
              isCurrent={measure === name}
            />
          ))}
        </Grid>
      )}
    </>
  );
}
