import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { clockTime } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { fileBody, pauseWhileChecked } from '../files/files';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type VendorItem = Schemas['VendorItem'];
export type VendorDetails = Schemas['VendorDetails'];
export type VendorValues = Schemas['VendorValues'];
export type VendorDocumentItem = Schemas['VendorDocumentItem'];
export type VendorContractItem = Schemas['VendorContractItem'];
export type VendorAccessItem = Schemas['VendorAccessItem'];
export type VendorJobItem = Schemas['VendorJobItem'];
export type VendorJobStatus = Schemas['VendorJobStatus'];

export const VENDOR_KINDS = ['Service', 'Supplier', 'ServiceAndSupplier'] as const satisfies readonly Schemas['VendorKind'][];
export const DOCUMENT_KINDS = ['Insurance', 'Certificate', 'Licence', 'Other'] as const satisfies readonly Schemas['VendorDocumentKind'][];

export const VENDORS_ADDRESS = '/vendors';
export const NEW_VENDOR_ADDRESS = `${VENDORS_ADDRESS}/new`;
export const vendorAddress = (id: string) => `${VENDORS_ADDRESS}/${id}`;
export const editVendorAddress = (id: string) => `${vendorAddress(id)}/edit`;

export const JOB_COLORS = {
  Offered: 'info', Accepted: 'info', InProgress: 'info', Submitted: 'warning', Completed: 'success', Declined: 'error', Cancelled: 'neutral',
} as const satisfies Record<VendorJobStatus, string>;

const CLOSED: readonly VendorJobStatus[] = ['Completed', 'Declined', 'Cancelled'];
export const isOpenJob = ({ status }: { status: VendorJobStatus }) => !CLOSED.includes(status);

const DAY_LENGTH = 10;

/** How a paper or a contract stands on this day. It is good on its last day too. */
export function endState(lastDay: string | null, noticeDays: number, today: string): 'over' | 'soon' | 'fine' {
  if (lastDay === null) {
    return 'fine';
  }

  if (lastDay < today) {
    return 'over';
  }

  const warnFrom = new Date(`${lastDay}T00:00Z`);
  warnFrom.setUTCDate(warnFrom.getUTCDate() - noticeDays);
  return warnFrom.toISOString().slice(0, DAY_LENGTH) <= today ? 'soon' : 'fine';
}

export const todayIn = (timeZone: string) => clockTime(Date.now(), timeZone).slice(0, DAY_LENGTH);

const root = (orgId: string) => ['orgs', orgId, 'vendors'] as const;
const workJobsKey = (orgId: string) => [...workOrderRoot(orgId), 'vendor jobs'] as const;

/** Reads the vendors again, and the work orders, because a job writes into the history of its work. */
export function useRefreshVendors() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return async () => {
    await Promise.all([root(orgId), workOrderRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
  };
}

export function useVendors(filter: { search: string; isActive: boolean | null }, page: number) {
  const orgId = useOrgId();
  const search = filter.search.trim();
  const query = { ...(search && { search }), ...(filter.isActive !== null && { isActive: filter.isActive }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/vendors', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useVendor(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    enabled: id !== null,
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}', { params: { path: { orgId, id: id ?? '' } } })),
  });
}

export function useVendorOverview(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'overview', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/overview', { params: { path: { orgId, id } } })),
  });
}

export function useJobsOfVendor(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'jobs', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/jobs', { params: { path: { orgId, id }, query } })),
    placeholderData: (previous) => previous,
  });
}

/** Every job of the vendor that is not closed, for a choice. */
export function useOpenJobsOfVendor(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'open jobs', id],
    queryFn: async ({ signal }) => (await readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/jobs', { params: { path: { orgId, id }, query }, signal }))
    ))).filter(isOpenJob),
  });
}

/** Every paper of the vendor. */
export function useVendorDocuments(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'documents', id],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/documents', { params: { path: { orgId, id }, query }, signal }))
    )),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.map(({ file }) => file?.scanState ?? null)),
  });
}

/** Every contract of the vendor, also those that have ended. Without a vendor nothing is asked. */
export function useVendorContracts(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'contracts', id],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/contracts', { params: { path: { orgId, id }, query }, signal }))
    )),
    enabled: id !== '',
  });
}

/** Everybody of the vendor who has or had access. Without a vendor nothing is asked. */
export function useVendorAccesses(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'accesses', id],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/vendors/{id}/accesses', { params: { path: { orgId, id }, query }, signal }))
    )),
    enabled: id !== '',
  });
}

/** The jobs that this work gave to vendors, the newest first. */
export function useWorkVendorJobs(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workJobsKey(orgId), workOrderId],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/vendor-jobs', { params: { path: { orgId, id: workOrderId } } })),
  });
}

/** Every change of vendors and their jobs. Each one counts once, however often it is sent. */
export function useVendorChanges() {
  const orgId = useOrgId();
  const refresh = useRefreshVendors();
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    try {
      await sendOnce(['vendor', orgId, what, body], request);
    } catch (error) {
      // The refusal can mean that the page is old.
      void refresh();
      throw error;
    }

    await refresh();
  };
  const ofVendor = (id: string) => ({ path: { orgId, id } });
  const ofContract = (id: string, contractId: string) => ({ path: { orgId, id, contractId } });
  const ofDocument = (id: string, documentId: string) => ({ path: { orgId, id, documentId } });
  const ofAccess = (id: string, accessId: string) => ({ path: { orgId, id, accessId } });
  return {
    change: (id: string, body: Schemas['VendorChange']) => send(`change ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/vendors/{id}', { params: ofVendor(id), headers, body }))
    )),
    activate: (id: string, body: Schemas['VendorVersion']) => send(`activate ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/activate', { params: ofVendor(id), headers, body }))
    )),
    deactivate: (id: string, body: Schemas['VendorVersion']) => send(`deactivate ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/deactivate', { params: ofVendor(id), headers, body }))
    )),
    clearContact: (id: string, body: Schemas['VendorVersion']) => send(`clear contact ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/clear-contact', { params: ofVendor(id), headers, body }))
    )),
    addDocument: (id: string, body: Schemas['NewVendorDocument']) => send(`add document ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/documents', { params: ofVendor(id), headers, body }))
    )),
    renewDocument: (id: string, documentId: string, body: Schemas['VendorDocumentRenewal']) => send(`renew ${documentId}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/vendors/{id}/documents/{documentId}', { params: ofDocument(id, documentId), headers, body }))
    )),
    withdrawDocument: (id: string, documentId: string, body: Schemas['VendorVersion']) => send(`withdraw ${documentId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/documents/{documentId}/withdraw', { params: ofDocument(id, documentId), headers, body }))
    )),
    addDocumentFile: (id: string, documentId: string, file: File) => unwrap(
      api.POST('/api/v1/orgs/{orgId}/vendors/{id}/documents/{documentId}/files', {
        params: { ...ofDocument(id, documentId), query: { name: file.name } }, ...fileBody(file),
      }),
    ).finally(refresh),
    addContract: (id: string, body: Schemas['NewVendorContract']) => send(`add contract ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/contracts', { params: ofVendor(id), headers, body }))
    )),
    changeContract: (id: string, contractId: string, body: Schemas['VendorContractChange']) => send(`change contract ${contractId}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/vendors/{id}/contracts/{contractId}', { params: ofContract(id, contractId), headers, body }))
    )),
    endContract: (id: string, contractId: string, body: Schemas['VendorEnd']) => send(`end contract ${contractId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/contracts/{contractId}/end', { params: ofContract(id, contractId), headers, body }))
    )),
    invite: (id: string, body: Schemas['NewVendorAccess']) => send(`invite ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/accesses', { params: ofVendor(id), headers, body }))
    )),
    changeAccess: (id: string, accessId: string, body: Schemas['VendorAccessChange']) => send(`change access ${accessId}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/vendors/{id}/accesses/{accessId}', { params: ofAccess(id, accessId), headers, body }))
    )),
    endAccess: (id: string, accessId: string, body: Schemas['VendorVersion']) => send(`end access ${accessId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/accesses/{accessId}/end', { params: ofAccess(id, accessId), headers, body }))
    )),
    resend: (id: string, accessId: string, body: Schemas['VendorVersion']) => send(`resend ${accessId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendors/{id}/accesses/{accessId}/resend', { params: ofAccess(id, accessId), headers, body }))
    )),
    dispatch: (workOrderId: string, body: Schemas['NewVendorJob']) => send(`dispatch ${workOrderId}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/vendor-jobs', { params: ofVendor(workOrderId), headers, body }))
    )),
    setNote: (id: string, body: Schemas['VendorJobNote']) => send(`note ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/vendor-jobs/{id}/internal-note', { params: ofVendor(id), headers, body }))
    )),
    addServiceNote: (id: string, body: Schemas['NewServiceNote']) => send(`service note ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/service-notes', { params: ofVendor(id), headers, body }))
    )),
    sendBack: (id: string, body: Schemas['VendorEnd']) => send(`return ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/return', { params: ofVendor(id), headers, body }))
    )),
    complete: (id: string, body: Schemas['VendorVersion']) => send(`complete ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/complete', { params: ofVendor(id), headers, body }))
    )),
    cancel: (id: string, body: Schemas['VendorEnd']) => send(`cancel ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/cancel', { params: ofVendor(id), headers, body }))
    )),
    shareFile: (id: string, body: Schemas['VendorFileShare']) => send(`share ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/files', { params: ofVendor(id), headers, body }))
    )),
    hideFile: (id: string, fileId: string) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/vendor-jobs/{id}/files/{fileId}', { params: { path: { orgId, id, fileId } } })).finally(refresh)
    ),
    rate: (id: string, body: Schemas['NewVendorRating']) => send(`rate ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-jobs/{id}/rating', { params: ofVendor(id), headers, body }))
    )),
  };
}
