import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { workPartsKey } from './parts';

export type WorkMaterials = components['schemas']['WorkMaterialItem'];
export type WorkMaterialPart = WorkMaterials['parts'][number];

/** What the work needs and whether it is there. It stands beside the parts of the work, so a change of those reads it again. */
export function useWorkMaterials(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workPartsKey(orgId), 'materials', id],
    enabled: id !== null,
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/materials', { params: { path: { orgId, id: id ?? '' } }, signal })),
  });
}

/** The sentence for all parts together. */
export function stateOf({ isEnough, requiresParts }: Pick<WorkMaterials, 'isEnough' | 'requiresParts'>) {
  if (isEnough === null) {
    return 'hiddenStock';
  }

  if (isEnough) {
    return 'enough';
  }

  return requiresParts ? 'missingStops' : 'missingParts';
}
