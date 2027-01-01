import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import en from '../../i18n/locales/en.json';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { clockTime } from '../../shell/zonedTime';
import { assetRoot, useOrgId } from '../assets/assets';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type PlanItem = Schemas['MaintenancePlanItem'];
export type PlanDetails = Schemas['MaintenancePlanDetails'];
export type PlanState = Schemas['MaintenancePlanState'];
export type PlanRevision = Schemas['MaintenanceRevisionDetails'];
export type PlanTerms = Schemas['MaintenanceTerms'];
export type PlanPreview = Schemas['MaintenancePreview'];
export type PlanConflict = Schemas['MaintenanceConflict'];
export type Period = Schemas['MaintenanceOccurrenceItem'];
export type PeriodStatus = NonNullable<Schemas['MaintenanceStatus']>;
export type PeriodCount = Schemas['MaintenanceCount'];
export type AssetMaintenance = Schemas['AssetMaintenance'];

export const PLAN_STATES = ['Draft', 'Active', 'Suspended', 'Finished'] as const satisfies readonly PlanState[];
export const PLAN_COLORS = {
  Draft: 'neutral', Active: 'success', Suspended: 'warning', Finished: 'neutral',
} as const satisfies Record<PlanState, string>;
export const PERIOD_STATUSES = ['Coming', 'Late', 'Missed', 'Suspended', 'Done', 'Cancelled'] as const satisfies readonly PeriodStatus[];
export const PERIOD_COLORS = {
  Coming: 'info', Late: 'error', Missed: 'error', Suspended: 'warning', Done: 'success', Cancelled: 'neutral',
} as const satisfies Record<PeriodStatus, string>;

/** A period that is over cannot be moved. */
const FIXED: readonly PeriodStatus[] = ['Done', 'Cancelled'];
export const canMove = (status: PeriodStatus) => !FIXED.includes(status);
export const isMoved = ({ firstDueAt, dueAt }: Pick<Period, 'firstDueAt' | 'dueAt'>) => firstDueAt !== dueAt;

export const PLANS_ADDRESS = '/maintenance/plans';
export const CALENDAR_ADDRESS = '/maintenance/calendar';
export const planAddress = (id: string) => `${PLANS_ADDRESS}/${id}`;
export const editPlanAddress = (id: string) => `${planAddress(id)}/edit`;
export const newPlanAddress = (assetId?: string) => `${PLANS_ADDRESS}/new${assetId ? `?asset=${assetId}` : ''}`;
export const periodAddress = ({ planId, periodOn }: Pick<Period, 'planId' | 'periodOn'>) => `${planAddress(planId)}/periods/${periodOn}`;

/** The length of a day such as `2027-01-31`, which a clock time starts with. */
const DAY_LENGTH = 10;

/** The newest conditions of a plan: those that wait for publication, or else those that count. */
export const newestRevision = ({ draft, current, revisions }: PlanDetails) => draft ?? current ?? revisions[0] ?? null;

/** The day of a period at its site. */
export const dayOfPeriod = ({ dueAt, timeZone }: Pick<Period, 'dueAt' | 'timeZone'>) => clockTime(dueAt, timeZone).slice(0, DAY_LENGTH);
/** The day that it is now for the clocks of a time zone. */
export const todayIn = (timeZone: string) => clockTime(Date.now(), timeZone).slice(0, DAY_LENGTH);
/** The time of the day as the clocks of the site show it. */
export const timeAt = (instant: string, timeZone: string) => clockTime(instant, timeZone).slice(DAY_LENGTH + 1);

type FieldErrorKey = keyof typeof en.fieldError;
const isKnown = (key: string): key is FieldErrorKey => key in en.fieldError;

/** What an answer says about fields that the page does not show. A code without a dot, such as `invalid`, says nothing without its field. */
export function fieldErrorsOf(error: unknown, shown: readonly string[] = []): { codes: FieldErrorKey[]; isStale: boolean } {
  const fields = error instanceof ApiError ? Object.entries(error.fields).filter(([name]) => !shown.includes(name)) : [];
  const codes = fields.flatMap(([, found]) => found).filter((code) => code.includes('.')).map((code) => code.replaceAll('.', '_')).filter(isKnown);
  return { codes: [...new Set(codes)], isStale: fields.length > 0 && codes.length === 0 };
}

const root = (orgId: string) => ['orgs', orgId, 'maintenance'] as const;

/** Reads everything again that a change of a plan or of a period can reach: also its work and the page of its asset. */
export function useRefreshMaintenance() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => Promise.all([root(orgId), workOrderRoot(orgId), assetRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
}

export function usePlans({ search, state, site, asset, page }: {
  search: string; state: PlanState | null; site: string | null; asset: string | null; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(state && { state }),
    ...(site && { facilityId: site }),
    ...(asset && { assetId: asset }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...root(orgId), 'plans', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-plans', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export const readPlan = (orgId: string, id: string) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-plans/{id}', { params: { path: { orgId, id } } }))
);

export function usePlan(id: string, isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({ queryKey: [...root(orgId), 'plan', id], queryFn: () => readPlan(orgId, id), enabled: isNeeded });
}

/** What keeps a plan from its publication or its return. */
export function useConflicts(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'conflicts', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-plans/{id}/conflicts', { params: { path: { orgId, id } } })),
  });
}

export interface PeriodFilter {
  from: string;
  to: string;
  site: string | null;
  asset: string | null;
  plan: string | null;
  category: string | null;
  status: PeriodStatus | null;
}

const queryOf = ({ from, to, site, asset, plan, category, status }: PeriodFilter) => ({
  from,
  to,
  ...(site && { facilityId: site }),
  ...(asset && { assetId: asset }),
  ...(plan && { planId: plan }),
  ...(category && { categoryId: category }),
  ...(status && { status }),
});

/** One page of the periods, the earliest first. */
export function usePeriods(filter: PeriodFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...queryOf(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'periods', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-occurrences', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** More entries than this nobody can read on one board, so the page asks for a filter. */
export const MOST_ENTRIES = 500;

/** All periods of a board. When there are too many, only their number comes back, because a part of them would look like all. */
export function useBoard(filter: PeriodFilter) {
  const orgId = useOrgId();
  const range = queryOf(filter);
  return useQuery({
    queryKey: [...root(orgId), 'board', range],
    queryFn: async ({ signal }) => {
      let total = 0;
      const items = await readAll(async (page) => {
        const query = { ...range, ...page };
        const answer = await unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-occurrences', { params: { path: { orgId }, query }, signal }));
        ({ total } = answer);
        return total > MOST_ENTRIES ? { items: [], total } : answer;
      });
      return { items, total };
    },
  });
}

/** How many periods each category has in each state. */
export function usePeriodCounts(filter: PeriodFilter) {
  const orgId = useOrgId();
  const query = queryOf(filter);
  return useQuery({
    queryKey: [...root(orgId), 'counts', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-occurrences/summary', { params: { path: { orgId }, query }, signal })),
  });
}

const readPeriod = (orgId: string, id: string, periodOn: string) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-plans/{id}/occurrences/{periodOn}', { params: { path: { orgId, id, periodOn } } }))
);

export function usePeriod(id: string, periodOn: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'period', id, periodOn],
    queryFn: () => readPeriod(orgId, id, periodOn),
  });
}

/**
 * What a move starts from. The plan is read first: when somebody moves the period in between, its version is the older one,
 * so the server refuses the move instead of overwriting that change. Each dialog reads for itself.
 */
export function usePeriodToMove({ planId, periodOn }: Pick<Period, 'planId' | 'periodOn'>) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'move', planId, periodOn],
    queryFn: async () => {
      const { version, state } = await readPlan(orgId, planId);
      return { version, state, period: (await readPeriod(orgId, planId, periodOn)).occurrence };
    },
    gcTime: 0,
  });
}

export function useAssetMaintenance(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'asset', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/maintenance', { params: { path: { orgId, id } } })),
  });
}
