import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';
import { useRefreshFindings } from '../findings/findings';

type Schemas = components['schemas'];

export type ControlPlanItem = Schemas['ControlPlanItem'];
export type ControlRecordItem = Schemas['ControlRecordItem'];
export type ControlType = Schemas['ControlType'];
export type ControlPlanState = Schemas['ControlPlanState'];
export type ControlOutcome = NonNullable<Schemas['ControlOutcome']>;
export type CertificateItem = Schemas['CertificateItem'];
export type CertificateState = Schemas['CertificateState'];
export type CertificateVersionItem = Schemas['CertificateVersionItem'];
export type CalibrationItem = Schemas['CalibrationItem'];
export type LastControlItem = Schemas['LastControlItem'];
export type LastControlState = Schemas['LastControlState'];

export const CONTROL_TYPES = [
  'LegalInspection', 'SafetyTest', 'FunctionTest', 'Calibration', 'Other',
] as const satisfies readonly ControlType[];
export const PLAN_STATES = ['Overdue', 'DueSoon', 'Planned', 'Inactive'] as const satisfies readonly ControlPlanState[];
export const OUTCOMES = ['Passed', 'Failed'] as const satisfies readonly ControlOutcome[];

export const PLAN_COLORS = {
  Planned: 'success', DueSoon: 'warning', Overdue: 'error', Inactive: 'neutral',
} as const satisfies Record<ControlPlanState, string>;
export const OUTCOME_COLORS = { Passed: 'success', Failed: 'error' } as const satisfies Record<ControlOutcome, string>;
export const CERTIFICATE_COLORS = {
  Upcoming: 'info', Valid: 'success', Ended: 'error',
} as const satisfies Record<CertificateState, string>;
export const LAST_CONTROL_COLORS = {
  Open: 'warning', Passed: 'success', Failed: 'error', Cancelled: 'neutral',
} as const satisfies Record<LastControlState, string>;

/** The lists of the page, in the order of its choice. */
export const VIEWS = ['controls', 'certificates', 'measurements', 'lastControls'] as const;
export type View = (typeof VIEWS)[number];

/** So many days before its end a certificate counts as ending, the same as for the reminder of the server. */
export const ENDING_DAYS = 60;

export const CHECKS_ADDRESS = '/checks';
export const viewAddress = (view: View) => `/checks?view=${view}`;
export const controlAddress = (id: string) => `/checks/controls/${id}`;
export const certificateAddress = (id: string) => `/checks/certificates/${id}`;

const root = (orgId: string) => ['orgs', orgId, 'checks'] as const;

interface Filter { site?: string | null; asset?: string | null; page: number; isAsked?: boolean }
const place = ({ site, asset, page }: Filter) => ({
  ...(site && { facilityId: site }), ...(asset && { assetId: asset }), page, pageSize: PAGE_SIZE,
});

export function useControls({ type = null, state = null, isMine = false, isAsked = true, ...where }: Filter & {
  type?: ControlType | null; state?: ControlPlanState | null; isMine?: boolean;
}) {
  const orgId = useOrgId();
  const query = { ...(type && { type }), ...(state && { state }), ...(isMine && { mine: true }), ...place(where) };
  return useQuery({
    queryKey: [...root(orgId), 'controls', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/controls', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: isAsked,
  });
}

export function useControl(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'control', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/controls/{id}', { params: { path: { orgId, id } } })),
  });
}

export function useControlRecords(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'records', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/controls/{id}/records', { params: { path: { orgId, id }, query } })),
    placeholderData: keepPreviousData,
  });
}

/** The certificates by name, or only those whose newest version ends soon or has ended, the earliest end first. */
export function useCertificates({ isEnding = false, isAsked = true, ...where }: Filter & { isEnding?: boolean }) {
  const orgId = useOrgId();
  const query = place(where);
  return useQuery({
    queryKey: [...root(orgId), 'certificates', isEnding, query],
    queryFn: ({ signal }) => unwrap(isEnding
      ? api.GET('/api/v1/orgs/{orgId}/certificates/expiring', { params: { path: { orgId }, query: { ...query, days: ENDING_DAYS } }, signal })
      : api.GET('/api/v1/orgs/{orgId}/certificates', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: isAsked,
  });
}

export function useCertificate(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'certificate', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/certificates/{id}', { params: { path: { orgId, id } } })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.versions.map(({ file }) => file?.scanState ?? null)),
  });
}

export function useCalibrations({ isOutside = false, isAsked = true, ...where }: Filter & { isOutside?: boolean }) {
  const orgId = useOrgId();
  const query = { ...(isOutside && { isWithinTolerance: false }), ...place(where) };
  return useQuery({
    queryKey: [...root(orgId), 'calibrations', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/calibrations', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: isAsked,
  });
}

/** The last controls without a result, the oldest first. Only for people who plan work. */
export function useLastControls({ site, page, isAsked = true }: Filter) {
  const orgId = useOrgId();
  const query = place({ page, ...(site && { site }) });
  return useQuery({
    queryKey: [...root(orgId), 'last-controls', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/last-controls', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    enabled: isAsked,
  });
}

/** Every last control of one work order, the repeated ones too. */
export function useLastControlsOf(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'last-controls-of', workOrderId],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/last-controls', {
      params: { path: { orgId, id: workOrderId } }, signal,
    })),
  });
}

export function useRefreshChecks() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

/** Sends a change once and reads the lists again. After a failure too, because the change can have arrived. */
export function useSendCheck() {
  const refreshChecks = useRefreshChecks();
  // A measurement outside the tolerance opens a finding.
  const refreshFindings = useRefreshFindings();
  const refresh = () => Promise.all([refreshChecks(), refreshFindings()]);
  return async (...[content, send]: Parameters<typeof sendOnce>) => {
    try {
      await sendOnce(content, send);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
}
