import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { useRefreshMaintenance } from './maintenance';

type Schemas = components['schemas'];

/** The changes of one plan. Each one counts once, also when it is sent again after a lost connection. */
export function usePlanChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshMaintenance();
  const path = { orgId, id };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['maintenance-plan', orgId, id, what, body], request);
    await refresh();
  };
  return {
    change: (body: Schemas['MaintenancePlanChange']) => send('change', body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/maintenance-plans/{id}', { params: { path }, headers, body }))
    )),
    publish: (body: Schemas['MaintenancePlanStep']) => send('publish', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans/{id}/publish', { params: { path }, headers, body }))
    )),
    suspend: (body: Schemas['MaintenancePlanSuspension']) => send('suspend', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans/{id}/suspend', { params: { path }, headers, body }))
    )),
    resume: (body: Schemas['MaintenancePlanStep']) => send('resume', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans/{id}/resume', { params: { path }, headers, body }))
    )),
    move: (periodOn: string, body: Schemas['MaintenanceReschedule']) => send(`move ${periodOn}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans/{id}/occurrences/{periodOn}/reschedule', {
        params: { path: { ...path, periodOn } }, headers, body,
      }))
    )),
    refresh,
  };
}
