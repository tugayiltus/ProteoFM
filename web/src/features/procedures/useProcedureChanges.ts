import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { useRefreshProcedures, type ProcedureDraft, type ProcedureItem } from './procedures';

type Schemas = components['schemas'];

/** Sends a change and hands out its answer. A repeated change answers without the record. */
async function sendForAnswer<T>(content: readonly unknown[], request: (headers: Record<string, string>) => Promise<T>): Promise<T | null> {
  const answers: T[] = [];
  await sendOnce(content, async (headers) => {
    answers.push(await request(headers));
  });
  return answers[0] ?? null;
}

/** Sends a change that makes a procedure. Its id can be missing, when the change had arrived already. */
const sendNew = async (content: readonly unknown[], request: (headers: Record<string, string>) => Promise<ProcedureItem>) => (
  (await sendForAnswer(content, request))?.id ?? null
);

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

/** Copies a ready form into the library. A repeated request makes one copy. */
export function useCopyReadyForm(code: string) {
  const orgId = useOrgId();
  const refresh = useRefreshProcedures();
  return async (body: Schemas['GalleryCopy']) => {
    const id = await sendNew(['ready-form', orgId, code, 'copy', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedure-gallery/{code}/copy', { params: { path: { orgId, code } }, headers, body }))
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
    /** Answers with the saved draft, its version and its faults. A repeated change answers without it. */
    saveDraft: (body: Schemas['ProcedureDraftChange']) => sendForAnswer<ProcedureDraft>(['procedure', orgId, id, 'draft', body], (headers) => (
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
