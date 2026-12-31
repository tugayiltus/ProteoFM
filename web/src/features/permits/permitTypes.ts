import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { permitRoot, useSendPermit } from './permits';

type Schemas = components['schemas'];

export type PermitTypeItem = Schemas['WorkPermitTypeItem'];
export type PermitTypeDetails = Schemas['WorkPermitTypeDetails'];

export const PERMIT_TYPES_ADDRESS = '/admin/work-permit-types';
export const permitTypeAddress = (id: string) => `${PERMIT_TYPES_ADDRESS}/${id}`;

export function usePermitTypes(state: StateFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...(state && { isActive: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...permitRoot(orgId), 'types', 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-permit-types', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function usePermitType(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...permitRoot(orgId), 'types', 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-permit-types/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

export function usePermitTypeVersions(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...permitRoot(orgId), 'types', 'versions', id, page],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-permit-types/{id}/versions', { params: { path: { orgId, id }, query }, signal }))
    ),
    placeholderData: keepPreviousData,
  });
}

/** Every change of a type. A published version stays as it is; the draft becomes the next one. */
export function usePermitTypeSteps() {
  const { orgId, send, refresh } = useSendPermit();
  const pathOf = (id: string) => ({ path: { orgId, id } });
  return {
    refresh,
    create: (body: Schemas['NewWorkPermitType']) => send(['new type', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-permit-types', { params: { path: { orgId } }, headers, body }))
    )),
    update: (id: string, body: Schemas['WorkPermitTypeChange']) => send(['type', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-permit-types/{id}', { params: pathOf(id), headers, body }))
    )),
    saveDraft: (id: string, body: Schemas['PermitTermsDraft']) => send(['type draft', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-permit-types/{id}/draft', { params: pathOf(id), headers, body }))
    )),
    publish: async (id: string, body: Schemas['PermitTermsPublication']) => {
      await sendOnce([orgId, 'work permit', 'publish type', id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-permit-types/{id}/publish', { params: pathOf(id), headers, body }))
      ));
      // Not awaited: the question closes first and gives the focus back to its button, and only then the button goes.
      void refresh();
    },
    require: (id: string, body: Schemas['PermitRequirementChange']) => send(['type needs', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-permit-types/{id}/requirements', { params: pathOf(id), headers, body }))
    )),
  };
}
