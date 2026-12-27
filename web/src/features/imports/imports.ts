import { skipToken, useQuery } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import type { components } from '../../api/schema';
import en from '../../i18n/locales/en.json';
import { problemText } from '../../shell/problemText';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../locations/locations';
import { readHeaders } from './csvHeaders';

export type ImportKind = components['schemas']['ImportKind'];
export type ImportDetails = components['schemas']['ImportDetails'];

/** A location has to exist before an asset can stand there, so the order is the one of the work. */
export const KINDS: readonly ImportKind[] = ['Locations', 'Assets', 'People', 'Offers'];

/** The server has the same limit. */
export const LARGEST_IMPORT = 2 * 1024 * 1024;

const CREATED = 201;
const NO_ANSWER = 0;
const ATTRIBUTE_PREFIX = 'attribute.';

/** The name of a file can tell something about people, so the server gets this one. */
const SENT_NAME = 'import.csv';

const root = (orgId: string) => ['orgs', orgId, 'imports'] as const;

/** The template of a kind. Its headers are all fields that a column can stand for. */
export function useTemplate(kind: ImportKind | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'template', kind],
    queryFn: kind
      ? async () => {
        const file = await unwrap(api.GET('/api/v1/orgs/{orgId}/imports/templates/{kind}', { params: { path: { orgId, kind } }, parseAs: 'blob' }));
        return { file, fields: readHeaders(await file.arrayBuffer()) };
      }
      : skipToken,
  });
}

const readImport = (orgId: string, id: string, page = 1) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/imports/{id}', { params: { path: { orgId, id }, query: { page, pageSize: PAGE_SIZE } } }))
);

/** One page of the rows that are faulty or skipped. The preview brings the first one with it. */
export function useImportIssues(details: ImportDetails, page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', details.id, page],
    queryFn: () => readImport(orgId, details.id, page),
    ...(page === 1 && { initialData: details }),
    staleTime: Infinity,
  });
}

/** A file as it was when the person chose it. A later change on the disk does not reach the server unseen. */
export interface ChosenFile { content: File; headers: string[] }

export async function openFile(file: File): Promise<ChosenFile> {
  if (file.size > LARGEST_IMPORT) {
    throw new ApiError(NO_ANSWER, 'import.file_too_large');
  }

  let bytes: ArrayBuffer;
  try {
    bytes = await file.arrayBuffer();
  } catch (error) {
    throw new ApiError(NO_ANSWER, 'import.file_invalid', {}, undefined, { cause: error });
  }

  return { headers: readHeaders(bytes), content: new File([bytes], SENT_NAME, { type: 'text/csv' }) };
}

/** What a column stands for. A field of null leaves the column out. */
export interface ColumnChoice { header: string; field: string | null }

export interface PreviewInput { kind: ImportKind; facilityId: string; file: File; choices: ColumnChoice[] }

export function previewImport(orgId: string, { kind, facilityId, file, choices }: PreviewInput): Promise<ImportDetails> {
  const mapping = JSON.stringify(choices);
  const form = new FormData();
  form.append('kind', kind);
  form.append('facilityId', facilityId);
  form.append('mapping', mapping);
  form.append('file', file);
  return unwrap(api.POST('/api/v1/orgs/{orgId}/imports/preview', {
    params: { path: { orgId } },
    body: { file: file.name, kind, facilityId, mapping },
    bodySerializer: () => form,
  }));
}

/** The import may have finished although no answer came. Only the switch of the operator is a clear answer. */
export const isUncertain = (error: unknown) => isPassing(error) && !(error instanceof ApiError && error.code === 'import.closed');

const OUTDATED = new Set(['import.outdated', 'import.expired', 'import.has_errors', 'import.not_found', 'version.conflict']);

/** This preview can never be applied any more. */
export const isOutdated = (error: unknown) => error instanceof ApiError && OUTDATED.has(error.code);

/** `isEarlier` tells that the same file was imported before, so that nothing was added now. */
export interface AppliedImport { details: ImportDetails; isEarlier: boolean }

/** Creates the records of a preview. Every try for the same preview has to use the same key. */
export async function applyImport(orgId: string, { id, version }: ImportDetails, key: string): Promise<AppliedImport> {
  const call = api.POST('/api/v1/orgs/{orgId}/imports/{id}/apply', {
    params: { path: { orgId, id } }, body: { version }, headers: { 'Idempotency-Key': key },
  });
  try {
    const details = await unwrap(call);
    const { response } = await call;
    return { details, isEarlier: response.status !== CREATED };
  } catch (error) {
    if (error instanceof ApiError && error.code === 'idempotency.replayed') {
      // An earlier try has worked, and the address leads to its result.
      const { response } = await call;
      const applied = response.headers.get('Location')?.split('/').at(-1);
      return { details: await readImport(orgId, applied ?? id), isEarlier: false };
    }

    if (isUncertain(error)) {
      // When this fails too, the first failure is still the one to tell.
      const now = await readImport(orgId, id).catch(() => undefined);
      if (now?.status === 'Applied') {
        return { details: now, isEarlier: false };
      }
    }

    throw error;
  }
}

export const readErrors = (orgId: string, id: string, language: string): Promise<Blob> => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/imports/{id}/errors', { params: { path: { orgId, id }, query: { language } }, parseAs: 'blob' }))
);

const isNamed = (field: string): field is keyof typeof en.imports.fields => field in en.imports.fields;

/** The name of a field. An attribute has only its key, because the server gives no more. */
export function fieldLabel(t: TFunction, field: string): string {
  if (isNamed(field)) {
    return t(`imports.fields.${field}`);
  }

  return field.startsWith(ATTRIBUTE_PREFIX) ? t('imports.attribute', { key: field.slice(ATTRIBUTE_PREFIX.length) }) : field;
}

const isFieldError = (key: string): key is keyof typeof en.fieldError => key in en.fieldError;

/** Why a column or a value was not accepted. */
export function reasonText(t: TFunction, code: string): string {
  const key = code.replaceAll('.', '_');
  return isFieldError(key) ? t(`fieldError.${key}`) : problemText(t, code);
}
