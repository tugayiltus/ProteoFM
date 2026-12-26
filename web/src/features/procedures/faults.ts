import type { components } from '../../api/schema';
import type { Definition } from './definition';

export type ProcedureFault = components['schemas']['ProcedureFault'];

/** The section and the field of a fault, as far as they are still in the draft. */
export function placeOfFault({ sections }: Definition, { sectionId, fieldId }: ProcedureFault) {
  const section = sections.find(({ id, fields }) => (fieldId ? fields.some((field) => field.id === fieldId) : id === sectionId));
  return { section, field: section?.fields.find(({ id }) => id === fieldId) };
}
