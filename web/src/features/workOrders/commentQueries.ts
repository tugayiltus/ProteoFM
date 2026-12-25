import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useKept } from '../../shell/useKept';
import { useOrgId } from '../assets/assets';
import type { PeopleQuestion, PersonItem } from '../members/PeoplePicker';
import { PEOPLE_PAGE_SIZE } from '../members/members';
import { workOrderRoot } from './workOrders';

export type CommentItem = components['schemas']['CommentItem'];

/** The comments on the work, the latest first. */
export function useComments(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'comments', id, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/comments', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** What people are chosen for: to be named in a comment, or to get the PDF by mail. */
export type CandidatePurpose = 'mention' | 'pdf';

/** The people who see the work. A comment names only others; the PDF goes to everybody with an address, also to the sender. */
export function useCandidates(id: string, purpose: CandidatePurpose, { search, page }: PeopleQuestion) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), page, pageSize: PEOPLE_PAGE_SIZE };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'candidates', id, purpose, query],
    queryFn: ({ signal }) => {
      const options = { params: { path: { orgId, id }, query }, signal };
      return unwrap(purpose === 'pdf'
        ? api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/pdf/recipients', options)
        : api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/mention-candidates', options));
    },
    placeholderData: keepPreviousData,
  });
}

interface UnconfirmedComment { text: string; people: readonly PersonItem[] }

/** A comment that was sent and whose answer is missing. It outlives its dialog, so that nobody writes it a second time by mistake. */
export const useUnconfirmedComment = (id: string) => useKept<UnconfirmedComment>(useOrgId(), 'comment', id);
