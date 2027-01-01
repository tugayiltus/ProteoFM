import { useMutation, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { procedures } from '../procedures/procedures';
import { useSendManual } from './manuals';

type Schemas = components['schemas'];

export type ProcedureSources = Schemas['ProcedureSources'];
export type Review = Schemas['ManualReview'];

/** The steps of a draft that came from a manual. Every save and every change of a manual reads them again. */
export function useManualSources(procedureId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...procedures(orgId), procedureId, 'manual-sources'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/manual-sources', { params: { path: { orgId, id: procedureId } } })),
  });
}

/** The manuals that ended, each with its steps that nobody has confirmed since. */
export const openReviews = ({ manuals, steps }: ProcedureSources) => manuals
  .map((manual) => ({ manual, steps: steps.filter(({ manualId, needsReview }) => needsReview && manualId === manual.id) }))
  .filter((review) => review.steps.length > 0);

/** Confirms every open review of the draft at once. The versions say what the person looked at. */
export function useConfirmReview(procedureId: string) {
  const orgId = useOrgId();
  const send = useSendManual();
  return useMutation({
    mutationFn: (body: Review) => send(['manual review', orgId, procedureId, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/manual-review', { params: { path: { orgId, id: procedureId } }, body, headers }))
    )),
  });
}
