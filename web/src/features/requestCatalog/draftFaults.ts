import type { ServiceDraft } from './catalog';
import type { FormFault } from './form';

/** A form of a request has no files of its own, and whoever fills it in may see neither the members nor every asset. */
const REFERENCES = ['FileNotStored', 'WrongFileKind', 'FileNotClean', 'UnknownPerson', 'UnknownAsset'] as const;
type ReferenceKind = (typeof REFERENCES)[number];
const isReference = (kind: FormFault['kind']): kind is ReferenceKind => REFERENCES.some((reference) => reference === kind);

/** A fault of the form, or something that a form can have but a request cannot. */
export type DraftFault = Pick<FormFault, 'sectionId' | 'fieldId'> & {
  kind: Exclude<FormFault['kind'], ReferenceKind> | 'NotForRequests' | 'RefersElsewhere';
};

/** Everything that keeps a draft from being published. */
export const faultsOf = ({ faults, unsupportedFieldIds }: Pick<ServiceDraft, 'faults' | 'unsupportedFieldIds'>): DraftFault[] => [
  ...faults.map(({ kind, fieldId, sectionId }) => ({ kind: isReference(kind) ? 'RefersElsewhere' as const : kind, fieldId, sectionId })),
  ...unsupportedFieldIds.map((fieldId) => ({ kind: 'NotForRequests' as const, fieldId, sectionId: null })),
];
