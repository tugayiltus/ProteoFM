import { hashKey, useMutation, useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { oneOf, useOrgId } from '../assets/assets';
import { reportRoot } from '../reports/reports';
import { questionQuery, type OperationQuestion } from './filter';

export type OperationViewItem = components['schemas']['OperationViewItem'];
export type OperationView = components['schemas']['OperationView'];
export type OperationColumn = components['schemas']['OperationColumn'];
export type OperationRow = components['schemas']['OperationRow'];
export type OperationPivot = components['schemas']['OperationPivot'];
export type OperationCell = components['schemas']['OperationCell'];
export type OperationFilterField = components['schemas']['OperationFilterField'];

export const OPERATIONS_ADDRESS = '/reports/operations';
export const viewAddress = (id: string) => `${OPERATIONS_ADDRESS}/${id}`;
export const worksAddress = (id: string) => `${viewAddress(id)}/works`;

/** The views that have a name in every language. */
const VIEW_IDS = [
  'OP01', 'OP02', 'OP03', 'OP04', 'OP05', 'OP06', 'OP07', 'OP08', 'OP09', 'OP10', 'OP11',
  'V01', 'V02', 'V03', 'V04', 'V05', 'V06', 'V07', 'V08', 'A13', 'A21',
] as const;
export const knownView = (id: string) => oneOf(VIEW_IDS, id);

/** The figures count work orders, so they are read again together with them. */
export const operationRoot = (orgId: string) => [...reportRoot(orgId), 'operations'] as const;

/** Every operation view that there is, also the ones that this person cannot open. */
export function useOperationViews() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...operationRoot(orgId), 'list'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/operations', { params: { path: { orgId } }, signal })),
  });
}

/** The totals and one page of the rows of a view. */
export function useOperationView(id: string, question: OperationQuestion, page: number) {
  const orgId = useOrgId();
  const query = questionQuery(question);
  const allPages = [...operationRoot(orgId), 'view', id, query];
  return useQuery({
    queryKey: [...allPages, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/operations/{viewId}', {
      params: { path: { orgId, viewId: id }, query: { ...query, page, pageSize: PAGE_SIZE } }, signal,
    })),
    // Another page has the same totals. Old numbers never stand under another filter.
    placeholderData: (previous, last) => (last && hashKey(last.queryKey.slice(0, -1)) === hashKey(allPages) ? previous : undefined),
  });
}

/** Which works a list holds: those behind one count of a row, or behind the total when there is no row. */
interface WorksQuestion { question: OperationQuestion; figure: OperationColumn['id']; row: string | null }

/** One page of the works behind a count. The filter is the one of the view, so the count and the list agree. */
export function useOperationWorks(id: string, { question, figure, row }: WorksQuestion, page: number) {
  const orgId = useOrgId();
  const query = { ...questionQuery(question), figure, ...(row && { row }) };
  const allPages = [...operationRoot(orgId), 'works', id, query];
  return useQuery({
    queryKey: [...allPages, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/operations/{viewId}/work-orders', {
      params: { path: { orgId, viewId: id }, query: { ...query, page, pageSize: PAGE_SIZE } }, signal,
    })),
    placeholderData: (previous, last) => (last && hashKey(last.queryKey.slice(0, -1)) === hashKey(allPages) ? previous : undefined),
  });
}

/** A view has no form as a printed page, so there is no PDF. */
export const OPERATION_FORMATS = ['Csv', 'Xlsx'] as const;

/** Reads a view as a file and hands it to the browser. */
export function useOperationFile(id: string, question: OperationQuestion, language: string) {
  const orgId = useOrgId();
  const query = questionQuery(question);
  const file = useMutation({
    mutationFn: async (format: typeof OPERATION_FORMATS[number]) => {
      const call = api.GET('/api/v1/orgs/{orgId}/reports/operations/{viewId}/export', {
        params: { path: { orgId, viewId: id }, query: { ...query, format, language } }, parseAs: 'blob',
      });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${id}.${format.toLowerCase()}`);
      saveFile(content, name);
      return name;
    },
  });
  // What was said about a file belongs to the filter and the language that it was made with.
  const { reset } = file;
  const asked = hashKey([id, query, language]);
  useEffect(() => reset(), [asked, reset]);
  return file;
}
