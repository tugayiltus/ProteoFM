import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { explainStart, type BulkResult } from './schedule';
import { useSendWorkforce } from './workforce';

type Schemas = components['schemas'];

/** The changes of the schedule. Each one counts once, also when it is sent again after a lost connection. */
export function useScheduleChanges() {
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const path = (id: string) => ({ params: { path: { orgId, id } } });
  return {
    book: (body: Schemas['NewBooking']) => explainStart(() => send(['booking', orgId, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/bookings', { params: { path: { orgId } }, headers, body }))
    ))),
    move: (id: string, body: Schemas['BookingMove']) => explainStart(() => send(['booking-move', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/bookings/{id}/move', { ...path(id), headers, body }))
    ))),
    handOver: (id: string, body: Schemas['BookingHandover']) => explainStart(() => send(['booking-handover', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/bookings/{id}/handover', { ...path(id), headers, body }))
    ))),
    release: (id: string, body: Schemas['BookingRelease']) => send(['booking-release', orgId, id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/bookings/{id}/release', { ...path(id), headers, body }))
    )),
    /** What became of each piece of work, or null when the server had already done the same request. */
    dispatch: async (body: Schemas['Dispatch']) => {
      let results: BulkResult[] | null = null;
      await send(['dispatch', orgId, body], async (headers) => {
        results = await unwrap(api.POST('/api/v1/orgs/{orgId}/dispatch', { params: { path: { orgId } }, headers, body }));
      });
      return results as BulkResult[] | null;
    },
  };
}
