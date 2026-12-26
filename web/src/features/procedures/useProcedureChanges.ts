import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { useRefreshProcedures, type ProcedureItem } from './procedures';

type Schemas = components['schemas'];

/** Sends a change that makes a procedure. A repeated one answers without the record, so its id can be missing. */
async function sendNew(content: readonly unknown[], request: (headers: Record<string, string>) => Promise<ProcedureItem>): Promise<string | null> {
  let made: ProcedureItem | null = null;
  await sendOnce(content, async (headers) => {
    made = await request(headers);
  });
  return (made as ProcedureItem | null)?.id ?? null;
}

export function useNewProcedure() {
  const orgId = useOrgId();
  const refresh = useRefreshProcedures();
  return async (body: Schemas['NewProcedure']) => {
    const id = await sendNew(['procedure', orgId, 'new', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedures', { params: { path: { orgId } }, headers, body }))
    ));
    await refresh();
    return id;
  };
}

/** The changes of one procedure. Each one counts once, also when it is sent again after a lost connection. */
export function useProcedureChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshProcedures();
  const params = { path: { orgId, id } };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    await sendOnce(['procedure', orgId, id, what, body], request);
    await refresh();
  };
  return {
    change: (body: Schemas['ProcedureChange']) => send('change', body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/procedures/{id}', { params, headers, body }))
    )),
    /** The editor reads the draft again itself, because it needs the new version and the faults. */
    saveDraft: (body: Schemas['ProcedureDraftChange']) => sendOnce(['procedure', orgId, id, 'draft', body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/procedures/{id}/draft', { params, headers, body }))
    )),
    publish: (version: number) => send('publish', { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/publish', { params, headers, body: { version } }))
    )),
    archive: (version: number) => send('archive', { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/archive', { params, headers, body: { version } }))
    )),
    activate: (version: number) => send('activate', { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/activate', { params, headers, body: { version } }))
    )),
    copy: async (body: Schemas['ProcedureCopy']) => {
      const copied = await sendNew(['procedure', orgId, id, 'copy', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/copy', { params, headers, body }))
      ));
      await refresh();
      return copied;
    },
    refresh,
  };
}
