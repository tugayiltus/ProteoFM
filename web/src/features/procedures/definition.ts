import type { components } from '../../api/schema';
import { DOCUMENT_TYPES, IMAGE_TYPES, MAX_FILE_SIZE } from '../files/files';

type Schemas = components['schemas'];

export type Definition = Schemas['ProcedureDefinition'];
export type Section = Schemas['ProcedureSection'];
export type Field = Schemas['ProcedureField'];
export type FieldType = NonNullable<Field['type']>;
export type Phase = Schemas['ProcedurePhase'];
export type Condition = Schemas['ProcedureCondition'];
export type ChoiceOption = Schemas['ChoiceOption'];
export type FieldOf<T extends FieldType> = Extract<Field, { type?: T }>;

/** The limits of the server. It has no operation that tells them, so they stand here a second time. */
export const MAX_SECTIONS = 50;
export const MAX_FIELDS = 300;
export const MAX_OPTIONS = 100;
export const MAX_DEPTH = 5;
export const MAX_PRECISION = 6;
export const LARGEST_WEIGHT = 100;

const SOUND_TYPES = 'audio/mpeg,audio/mp4,audio/ogg,audio/wav';
/** Stands for a file that is not chosen yet. The server names it as a fault. */
export const NO_FILE = '00000000-0000-0000-0000-000000000000';
const FIRST_MAXIMUM = 100;
const HIGHEST_SCORE = 5;

/** In the order of the work. */
export const PHASES = ['Start', 'Work', 'HandOver'] as const satisfies readonly Phase[];

/** The kinds that the editor offers. */
export const FIELD_TYPES = [
  'text', 'number', 'checkbox', 'yesNo', 'singleChoice', 'multipleChoice', 'score', 'date', 'photo', 'signature', 'sound', 'file', 'place', 'barcode',
  'picture',
] as const satisfies readonly FieldType[];

/** The file types that the storage takes for a kind of field. */
export const FILE_TYPES = {
  photo: IMAGE_TYPES.split(','),
  signature: IMAGE_TYPES.split(','),
  sound: SOUND_TYPES.split(','),
  file: [...DOCUMENT_TYPES.split(','), ...SOUND_TYPES.split(',')],
} as const satisfies Partial<Record<FieldType, readonly string[]>>;

/** The kind of a field. The contract writes it as optional, although the server always sends it. */
export const typeOf = (field: Field): FieldType => field.type ?? 'text';

export const isOfType = <T extends FieldType>(field: Field, ...types: T[]): field is FieldOf<T> => types.some((type) => type === typeOf(field));

export const newSection = (): Section => ({ id: crypto.randomUUID(), title: '', fields: [] });
export const newOption = (): ChoiceOption => ({ id: crypto.randomUUID(), label: '' });

export function newField(type: (typeof FIELD_TYPES)[number], phase: Phase): Field {
  const common = { id: crypto.randomUUID(), phase, label: '', isRequired: false };
  switch (type) {
    case 'number':
      return { type, ...common, unit: '', precision: 0, minimum: 0, maximum: FIRST_MAXIMUM };
    case 'score':
      return { type, ...common, minimum: 1, maximum: HIGHEST_SCORE };
    case 'singleChoice':
    case 'multipleChoice':
      return { type, ...common, options: [newOption(), newOption()] };
    case 'photo':
    case 'signature':
    case 'sound':
    case 'file':
      return { type, ...common, contentTypes: [...FILE_TYPES[type]], largestBytes: MAX_FILE_SIZE };
    case 'picture':
      return { type, ...common, fileId: NO_FILE };
    default:
      return { type, ...common };
  }
}

/** Moves one entry to its new place. */
export function move<T extends { id: string }>(items: readonly T[], id: string | number, to: number): T[] {
  const item = items.find((one) => one.id === id);
  const others = items.filter((one) => one !== item);
  return item ? [...others.slice(0, to), item, ...others.slice(to)] : others;
}

export const replace = <T extends { id: string }>(items: readonly T[], next: T): T[] => items.map((one) => (one.id === next.id ? next : one));

/** The question with its number in the form, as the person reads it. */
export const labelOf = ({ itemCode, label }: Pick<Field, 'itemCode' | 'label'>) => (itemCode ? `${itemCode} ${label}` : label);

export const allFields = ({ sections }: Definition): Field[] => sections.flatMap(({ fields }) => fields);

export const changeSection = (definition: Definition, next: Section): Definition => ({ ...definition, sections: replace(definition.sections, next) });

/** Puts a changed field back, also into another section. There it comes last. */
export function changeField(definition: Definition, next: Field, sectionId: string): Definition {
  const sections = definition.sections.map((section) => {
    const has = section.fields.some(({ id }) => id === next.id);
    if (section.id === sectionId) {
      return { ...section, fields: has ? replace(section.fields, next) : [...section.fields, next] };
    }

    return has ? { ...section, fields: section.fields.filter(({ id }) => id !== next.id) } : section;
  });
  return { ...definition, sections };
}

/** Whether a step shows something beside its question. */
export const hasContents = (field: Field): boolean => isOfType(field, 'picture') || [
  field.note, field.webAddress, field.documentId, field.videoId, field.responsibleId, field.responsibleRole, field.assetId,
].some(Boolean);

/** Kinds without an answer. */
const SILENT_TYPES = new Set<FieldType>(['picture']);

/** The fields that a condition of this field can ask for: the ones that are answered before it. The server decides in the end. */
export function fieldsBefore(definition: Definition, field: Field): Field[] {
  const fields = allFields(definition);
  const position = fields.findIndex(({ id }) => id === field.id);
  return fields.filter((one, index) => (
    index < position && PHASES.indexOf(one.phase) <= PHASES.indexOf(field.phase) && !SILENT_TYPES.has(typeOf(one))
  ));
}

/** The options of the ready choice between passed and failed. The server knows them by these ids. */
export const PASSED = '5a1f0c52-6f0e-4b0b-9a55-0d6b0f6f1a01';
export const FAILED = '5a1f0c52-6f0e-4b0b-9a55-0d6b0f6f1a02';

const isPassFail = ({ options }: FieldOf<'singleChoice'>) => (
  options.length === 2 && [PASSED, FAILED].every((id) => options.some((option) => option.id === id))
);

/** Whether an answer can fail in an inspection. Only then can the field be critical or ask for a photo. */
export const canFail = (field: Field): boolean => isOfType(field, 'yesNo', 'checkbox')
  || (isOfType(field, 'singleChoice') && isPassFail(field))
  || (isOfType(field, 'number', 'score') && Boolean(field.expected));

/** Whether a field can count for the score. */
export const canWeigh = (field: Field): boolean => isOfType(field, 'score') || canFail(field);
