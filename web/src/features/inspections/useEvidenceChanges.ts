import { api, ApiError, unwrap } from '../../api/client';
import { fileBody } from '../files/files';
import { useInspectionChanges, type Evidence } from './inspections';

const NOT_FOUND = 404;

/** What can be done with the files of one inspection. Each change counts once, also when it is sent again after a lost connection. */
export function useEvidenceChanges(id: string) {
  const { orgId, read, send } = useInspectionChanges(id);
  const pathOf = (piece: string) => ({ orgId, id, piece });
  return {
    read,
    /** Adds a file to a question. A photo with marks names the photo that it was made from. */
    add: (field: string, file: File, originalId?: string) => (
      send(['evidence', field, originalId ?? null, file.name, file.type, file.size, file.lastModified], (key) => {
        const { headers, ...body } = fileBody(file);
        return unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/evidence', {
          params: { path: { orgId, id }, query: { field, name: file.name, ...(originalId && { originalId }) } }, ...body, headers: { ...headers, ...key },
        }));
      })
    ),
    note: (piece: Evidence, note: string | null) => send(['note', piece.id, piece.version, note], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/inspections/{id}/evidence/{piece}', {
        params: { path: pathOf(piece.id) }, body: { version: piece.version, note }, headers,
      }))
    )),
    remove: async (piece: string) => {
      try {
        await send(['remove', piece], () => (
          unwrap(api.DELETE('/api/v1/orgs/{orgId}/inspections/{id}/evidence/{piece}', { params: { path: pathOf(piece) } }))
        ));
      } catch (error) {
        // The first try had arrived, or somebody else was faster. Either way the file is no longer there.
        if (!(error instanceof ApiError && error.status === NOT_FOUND)) {
          throw error;
        }

        await read();
      }
    },
    sign: (piece: string, answersVersion: number, role: string, declaration: string) => (
      send(['sign', piece, answersVersion, role, declaration], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/evidence/{piece}/sign', {
          params: { path: pathOf(piece) }, body: { answersVersion, role, declaration }, headers,
        }))
      ))
    ),
  };
}
