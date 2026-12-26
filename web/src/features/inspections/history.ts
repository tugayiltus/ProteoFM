import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { roundRoot } from './rounds';

type Schemas = components['schemas'];

export type HistoryGrouping = Schemas['InspectionHistoryGrouping'];
export type HistoryCounts = Schemas['InspectionHistoryCounts'];
export type InspectionHistory = Schemas['InspectionHistory'];

export const GROUPINGS = ['Facility', 'Team', 'Program'] as const satisfies readonly HistoryGrouping[];
/** What the history counts: whole rounds, or every inspection of them and beside them. */
export const COUNTED = ['rounds', 'inspections'] as const;
export type Counted = (typeof COUNTED)[number];

export const HISTORY_ADDRESS = '/reports/inspections';
export const historyAddress = ({ by, program }: { by: HistoryGrouping; program: string }) => `${HISTORY_ADDRESS}?by=${by}&program=${program}`;

interface Filter { from: string; to: string; by: HistoryGrouping; site: string | null; team: string | null; program: string | null }

/** The weeks between two days. It belongs to the rounds, because each step of a round changes it. */
export function useInspectionHistory({ from, to, by, site, team, program }: Filter) {
  const orgId = useOrgId();
  const query = { from, to, by, ...(site && { facilityId: site }), ...(team && { teamId: team }), ...(program && { programId: program }) };
  return useQuery({
    queryKey: [...roundRoot(orgId), 'history', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/inspections/weekly', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}
