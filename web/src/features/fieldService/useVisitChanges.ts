import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { explainStart } from '../workforce/schedule';
import { useSendWorkforce } from '../workforce/workforce';
import type { VisitItem } from './fieldService';

type Schemas = components['schemas'];

/** The changes of visits. Each one counts once, also when it is sent again after a lost connection. */
export function useVisitChanges() {
  const orgId = useOrgId();
  // A visit is a booked time as well, so the schedule is read again with it.
  const send = useSendWorkforce();
  const path = (id: string) => ({ params: { path: { orgId, id } } });
  /** Gives the visit as the server has it now, or null when an earlier try had already changed it. */
  const change = async (content: readonly unknown[], call: (headers: Record<string, string>) => Promise<VisitItem>) => {
    const answers: VisitItem[] = [];
    await send(content, async (headers) => {
      answers.push(await call(headers));
    });
    return answers[0] ?? null;
  };
  return {
    plan: (body: Schemas['NewBooking']) => explainStart(() => change(['visit', orgId, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/visits', { params: { path: { orgId } }, headers, body }))
    ))),
    arrive: (id: string, body: Schemas['VisitArrival']) => change(['visit-arrive', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/visits/{id}/arrive', { ...path(id), headers, body }))
    )),
    finish: (id: string, body: Schemas['VisitEnd']) => change(['visit-finish', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/visits/{id}/finish', { ...path(id), headers, body }))
    )),
    close: (id: string, body: Schemas['VisitClosure']) => change(['visit-close', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/visits/{id}/close', { ...path(id), headers, body }))
    )),
  };
}
