import type { Field } from '../procedures/definition';
import type { InspectionDetails } from './inspections';

/** Whether the person still has to confirm that they looked at the step. The server says it only when the inspection is handed in. */
export const isUnseen = (field: Field, { reviews }: InspectionDetails): boolean => (
  field.mustReview === true && !reviews.some(({ fieldId, isMine }) => isMine && fieldId === field.id)
);
