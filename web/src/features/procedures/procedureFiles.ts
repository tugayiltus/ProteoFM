import { useQuery } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId } from '../assets/assets';
import { fileBody, IMAGE_TYPES, pauseWhileChecked } from '../files/files';
import { allFields, isOfType, type Definition, type Field } from './definition';
import { procedures, useRefreshProcedures } from './procedures';

export type FileItem = components['schemas']['FileItem'];

/** The limit of the server. The files of published versions count too. */
export const MAX_FILES = 100;

const DOCUMENT_TYPE = 'application/pdf';
export const VIDEO_TYPE = 'video/mp4';

/** The types that the server takes for a procedure. */
export const PROCEDURE_FILE_TYPES = [IMAGE_TYPES, DOCUMENT_TYPE, VIDEO_TYPE].join(',');

/** The types that fit each place for a file in a step. */
export const TYPES_OF = {
  picture: IMAGE_TYPES.split(','),
  document: [DOCUMENT_TYPE],
  video: [VIDEO_TYPE],
} as const satisfies Record<string, readonly string[]>;
export type FilePlace = keyof typeof TYPES_OF;

/** All files of a procedure. They are read again as long as the check of one of them has no end yet. */
export function useProcedureFiles(id: string, isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...procedures(orgId), id, 'files'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/files', { params: { path: { orgId, id }, query }, signal }))
    )),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.map(({ scanState }) => scanState)),
    enabled: isNeeded,
  });
}

/** The list is read again after a failure too, because the change can have arrived. */
export function useProcedureFileChanges(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshProcedures();
  return {
    upload: (file: File) => sendOnce(['procedure', orgId, id, 'file', file.name, file.type, file.size, file.lastModified], (key) => {
      const { headers, ...body } = fileBody(file);
      return unwrap(api.POST('/api/v1/orgs/{orgId}/procedures/{id}/files', {
        params: { path: { orgId, id }, query: { name: file.name } }, ...body, headers: { ...headers, ...key },
      }));
    }).finally(refresh),
    remove: (fileId: string) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/procedures/{id}/files/{fileId}', { params: { path: { orgId, id, fileId } } })).finally(refresh)
    ),
  };
}

/** The files that a step shows. */
const filesOf = (field: Field) => [isOfType(field, 'picture') ? field.fileId : null, field.documentId, field.videoId];

/** The steps that show this file. */
export const usersOf = (definition: Definition, fileId: string): Field[] => allFields(definition).filter((field) => filesOf(field).includes(fileId));
