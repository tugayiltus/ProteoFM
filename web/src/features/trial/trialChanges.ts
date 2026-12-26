import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { entitlementKey } from '../../api/queries';
import type { components } from '../../api/schema';

export type SampleSummary = components['schemas']['SampleSummary'];
export type SampleRemoval = components['schemas']['SampleRemoval'];
export type SampleItem = components['schemas']['SampleItem'];

/** Sends a change of the trial or its samples. A second try does no harm, because the server answers it with what is there. */
function useTrialChange<T>(orgId: string, send: () => Promise<T>) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: send,
    onSettled: () => {
      // The samples stand in the lists of the organization.
      void client.invalidateQueries({ queryKey: ['orgs', orgId] });
      return client.invalidateQueries({ queryKey: entitlementKey });
    },
  });
}

export function useTrialChanges(orgId: string) {
  const params = { path: { orgId } };
  return {
    start: useTrialChange(orgId, () => unwrap(api.POST('/api/v1/orgs/{orgId}/trials', { params }))),
    add: useTrialChange(orgId, () => unwrap(api.POST('/api/v1/orgs/{orgId}/samples', { params }))),
    remove: useTrialChange(orgId, () => unwrap(api.DELETE('/api/v1/orgs/{orgId}/samples', { params }))),
  };
}
