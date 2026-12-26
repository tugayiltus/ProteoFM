import type { ServiceDraft } from './catalog';
import type { FormFault } from './form';

/** A fault of the form, or a field that a form can have but a request cannot. */
export type DraftFault = Pick<FormFault, 'sectionId' | 'fieldId'> & { kind: FormFault['kind'] | 'NotForRequests' };

/** Everything that keeps a draft from being published. */
export const faultsOf = ({ faults, unsupportedFieldIds }: Pick<ServiceDraft, 'faults' | 'unsupportedFieldIds'>): DraftFault[] => [
  ...faults,
  ...unsupportedFieldIds.map((fieldId) => ({ kind: 'NotForRequests' as const, fieldId, sectionId: null })),
];
