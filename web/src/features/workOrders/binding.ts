import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { workOrderRoot, type WorkOrderDetails } from './workOrders';

export type TemplateDifference = components['schemas']['TemplateDifference'];
export type TemplateValues = components['schemas']['TemplateValues'];

/** The bound version with its questions. Whoever sees the work reads it, also without the right to the library. */
export function useBoundProcedure({ id, procedure }: WorkOrderDetails, isNeeded: boolean) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'procedure', id, procedure?.procedureId, procedure?.number],
    queryFn: async ({ signal }) => {
      const answer = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/procedure', { params: { path: { orgId, id } }, signal }));
      // Somebody has bound another version since the page read the work.
      if (answer.number !== procedure?.number || answer.title !== procedure.title) {
        void client.invalidateQueries({ queryKey: [...workOrderRoot(orgId), 'one', id] });
      }

      return answer;
    },
    enabled: isNeeded && procedure !== null,
  });
}

/** What a template would change. It is read again only after a change, so that nothing moves under the eyes of the person. */
export function useTemplateDifference(id: string, templateId: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'difference', id, templateId],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/template-difference', {
      params: { path: { orgId, id }, query: { templateId: templateId ?? '' } }, signal,
    })),
    enabled: templateId !== null,
    gcTime: 0,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });
}
