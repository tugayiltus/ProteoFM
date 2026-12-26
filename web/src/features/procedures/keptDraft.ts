import { keptWork, type WorkName } from '../../keptWork';
import type { Definition } from './definition';

/** An unsaved definition with the draft that it started from, so that a restored one still finds a change of somebody else. */
export interface KeptDraft { version: number; base: Definition; definition: Definition }

export const draftName = (organizationId: string, personId: string, procedureId: string): WorkName => (
  { organizationId, personId, what: `procedure:${procedureId}` }
);

const isDefinition = (value: unknown): value is Definition => value instanceof Object && 'sections' in value && Array.isArray(value.sections);

/** The kept draft, or null. One that an older version of the app has written in another shape counts as none. */
export function readKeptDraft(name: WorkName): KeptDraft | null {
  const work = keptWork.read(name);
  if (!(work instanceof Object && 'version' in work && 'base' in work && 'definition' in work)) {
    return null;
  }

  const { version, definition } = work;
  const base: unknown = typeof work.base === 'string' ? JSON.parse(work.base) : null;
  return typeof version === 'number' && isDefinition(base) && isDefinition(definition) ? { version, base, definition } : null;
}
