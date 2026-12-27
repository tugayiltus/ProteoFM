import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { dayOf, startOfDay } from '../../shell/zonedTime';
import { oneOf, useOrgId } from '../assets/assets';
import { isEmpty, periodAddress, periodOf, periodQuery, type Period } from '../reports/period';
import { PRIORITIES, type WorkPriority } from '../workCatalog/workCatalog';
import {
  COUNTED, SHOWN, STAGES, WORK_COLUMNS, WORK_ORDERS_ADDRESS, WORK_STATUSES, workOrderRoot,
  type Shown, type WorkColumn, type WorkMeasure, type WorkOrderStatus, type WorkStage,
} from './workOrders';

export type SavedWorkFilter = components['schemas']['SavedWorkFilter'];
export type WorkSource = components['schemas']['WorkSource'];

/** What can make work today. The server refuses the other sources, because nothing in the application makes such work yet. */
export const SOURCES = ['Event', 'Template'] as const satisfies readonly WorkSource[];

export interface WorkFilter {
  search: string;
  shown: Shown | null;
  status: WorkOrderStatus | null;
  priority: WorkPriority | null;
  site: string | null;
  team: string | null;
  department: string | null;
  person: string | null;
  asset: string | null;
  category: string | null;
  type: string | null;
  source: (typeof SOURCES)[number] | null;
  stage: WorkStage | null;
  column: WorkColumn | null;
  measure: WorkMeasure | null;
  period: Period;
  /** The first and the last day on which work can be due, as the clocks of the person count them. */
  dueFrom: string | null;
  dueUntil: string | null;
}

/** Leaves nothing out. */
export const EVERY_WORK: WorkFilter = {
  search: '', shown: null, status: null, priority: null, site: null, team: null, department: null, person: null, asset: null, category: null,
  type: null, source: null, stage: null, column: null, measure: null, period: { today: false, from: null, to: null }, dueFrom: null, dueUntil: null,
};

/** The filter of the work stands in the address. What the address invents is left out. */
export function useWorkFilter() {
  const address = useAddressFilter();
  const { id, text } = address;
  const filter: WorkFilter = {
    search: address.search,
    shown: oneOf(SHOWN, text('show')),
    status: oneOf(WORK_STATUSES, text('status')),
    priority: oneOf(PRIORITIES, text('priority')),
    site: id('site'),
    team: id('team'),
    department: id('department'),
    person: id('person'),
    asset: id('asset'),
    category: id('category'),
    type: id('type'),
    source: oneOf(SOURCES, text('source')),
    stage: oneOf(STAGES, text('stage')),
    column: oneOf(WORK_COLUMNS, text('column')),
    measure: oneOf(COUNTED, text('measure')),
    period: periodOf(text),
    dueFrom: dayOf(text('dueFrom')),
    dueUntil: dayOf(text('dueUntil')),
  };
  return { address, filter };
}

/** The records that a filter names, as the server calls them. */
export const recordsOf = ({ site, team, department, person, asset, category, type }: WorkFilter) => ({
  ...(site && { facilityId: site }),
  ...(team && { teamId: team }),
  ...(department && { departmentId: department }),
  ...(person && { assigneeId: person }),
  ...(asset && { assetId: asset }),
  ...(category && { categoryId: category }),
  ...(type && { workTypeId: type }),
});

/** The part of a filter that the server also keeps under a name. The days on which work is due belong only to the list. */
export const savedOf = (filter: WorkFilter) => {
  const { search, shown, status, priority, source, stage, column, measure, period } = filter;
  return {
    ...(search.trim() && { search: search.trim() }),
    ...(shown && (shown === 'Unassigned' ? { unassigned: true } : { group: shown })),
    ...(status && { status }),
    ...(priority && { priority }),
    ...recordsOf(filter),
    ...(measure && { measure }),
    ...(source && { source }),
    ...(stage && { stage }),
    ...(column && { column }),
    ...periodQuery(period),
  };
};

/** Whether the filter chooses something that a name can keep. */
export const isSavable = (filter: WorkFilter) => Object.keys(savedOf(filter)).length > 0;

/** The parameters of the address that show a kept filter. */
export function savedParameters(filter: SavedWorkFilter): Record<string, string> {
  const { search, unassigned, group, status, priority, facilityId, teamId, departmentId, assigneeId, assetId, categoryId, workTypeId } = filter;
  const { source, stage, column, measure, today, from, to } = filter;
  const period: Period = { today: today ?? false, from: from ?? null, to: to ?? null };
  const all = {
    search, show: unassigned ? 'Unassigned' : group, status, priority, site: facilityId, team: teamId, department: departmentId,
    person: assigneeId, asset: assetId, category: categoryId, type: workTypeId, source, stage, column, measure,
    ...(isEmpty(period) ? {} : periodAddress(period)),
  };
  return Object.fromEntries(Object.entries(all).filter((entry): entry is [string, string] => Boolean(entry[1])));
}

/** The list with a kept filter. The address names it, so that it can be changed or deleted. */
export const savedAddress = ({ id, filter }: { id: string; filter: SavedWorkFilter }, view: string | null) => (
  `${WORK_ORDERS_ADDRESS}?${new URLSearchParams({ saved: id, ...savedParameters(filter), ...(view && { view }) })}`
);

/** One page of the work that the filter finds. */
export function useWorkOrders(filter: WorkFilter, timeZone: string, page: number) {
  const orgId = useOrgId();
  const { dueFrom, dueUntil } = filter;
  const query = {
    ...savedOf(filter),
    ...(dueFrom && { dueFrom: startOfDay(dueFrom, timeZone) }),
    // The last day belongs to the filter, and the server leaves out the end.
    ...(dueUntil && { dueTo: startOfDay(dueUntil, timeZone, 1) }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}
