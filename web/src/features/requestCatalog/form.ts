import type { components } from '../../api/schema';
import { IMAGE_TYPES, MAX_FILE_SIZE } from '../files/files';

type Schemas = components['schemas'];
export type FormDefinition = Schemas['ProcedureDefinition'];
export type FormSection = Schemas['ProcedureSection'];
export type FormField = Schemas['ProcedureField'];
export type FormOption = Schemas['ChoiceOption'];
export type FormFault = Schemas['ProcedureFault'];

/** The kinds of field that a request can have. A sound is no file that a request keeps, and a picture has no answer. */
export const FIELD_TYPES = [
  'text', 'number', 'yesNo', 'checkbox', 'singleChoice', 'multipleChoice', 'date', 'photo', 'file', 'score', 'barcode', 'signature', 'place',
] as const;
export type FieldType = NonNullable<FormField['type']>;
export type OfType<K extends FieldType> = Extract<FormField, { type?: K }>;

/** The largest form that the server takes. */
export const MAX_SECTIONS = 50;
export const MAX_FIELDS = 300;
export const MAX_OPTIONS = 100;
export const MAX_PRECISION = 6;
export const MAX_DEPTH = 5;

/** The longest texts that the server takes, in characters. */
export const LONGEST = { label: 300, instructions: 4000, unit: 20, text: 4000, barcode: 500 } as const;

/** The files that a request keeps, for every kind of field. */
export const STORED_TYPES: readonly string[] = IMAGE_TYPES.split(',');

const FIRST_MAXIMUM = 100;
const FIRST_BEST_SCORE = 5;

/** The contract allows a field without a type, although the server always writes it. */
export const typeOf = (field: FormField): FieldType => field.type ?? 'text';
export const isOfType = <K extends FieldType>(field: FormField, ...types: K[]): field is OfType<K> => (types as FieldType[]).includes(typeOf(field));

export const newOption = (): FormOption => ({ id: crypto.randomUUID(), label: '' });
export const newSection = (): FormSection => ({ id: crypto.randomUUID(), title: '', fields: [] });

/** An empty field. Everything in the form of a request is filled in when the request is made. */
export function newField(type: (typeof FIELD_TYPES)[number]): FormField {
  const base = { id: crypto.randomUUID(), phase: 'Start', label: '', isRequired: false } as const;
  switch (type) {
    case 'number':
      return { ...base, type, unit: '', precision: 0, minimum: 0, maximum: FIRST_MAXIMUM };
    case 'score':
      return { ...base, type, minimum: 1, maximum: FIRST_BEST_SCORE };
    case 'singleChoice':
    case 'multipleChoice':
      return { ...base, type, options: [newOption(), newOption()] };
    case 'photo':
    case 'signature':
    case 'file':
      return { ...base, type, contentTypes: [...STORED_TYPES], largestBytes: MAX_FILE_SIZE };
    default:
      return { ...base, type };
  }
}

export const allFields = ({ sections }: FormDefinition) => sections.flatMap(({ fields }) => fields);

/** The fields that a condition of this field can ask for. */
export function fieldsBefore(definition: FormDefinition, { id }: FormField) {
  const fields = allFields(definition);
  return fields.slice(0, fields.findIndex((field) => field.id === id));
}

export const changeSection = (definition: FormDefinition, next: FormSection): FormDefinition => (
  { ...definition, sections: replaceById(definition.sections, next) }
);

/** Puts a changed field back, also into another section. There it comes last. */
export function changeField(definition: FormDefinition, next: FormField, sectionId: string): FormDefinition {
  const sections = definition.sections.map((section) => {
    const has = section.fields.some(({ id }) => id === next.id);
    if (section.id === sectionId) {
      return { ...section, fields: has ? replaceById(section.fields, next) : [...section.fields, next] };
    }

    return has ? { ...section, fields: section.fields.filter(({ id }) => id !== next.id) } : section;
  });
  return { ...definition, sections };
}

export const replaceById = <T extends { id: string }>(items: readonly T[], next: T) => items.map((item) => (item.id === next.id ? next : item));

/** Moves one item to another place in its list. */
export function moveTo<T extends { id: string }>(items: readonly T[], id: string | number, to: number) {
  const moved = items.filter((item) => item.id === id);
  const rest = items.filter((item) => item.id !== id);
  return [...rest.slice(0, to), ...moved, ...rest.slice(to)];
}

/** A text that says the same for the same form, in whatever order the server writes the properties. Empty ones do not count. */
export const textOf = (definition: FormDefinition) => JSON.stringify(definition, (_, value: unknown) => (
  value !== null && typeof value === 'object' && !Array.isArray(value)
    ? Object.fromEntries(Object.entries(value).filter(([, one]) => one !== null && one !== undefined && one !== false).sort(([a], [b]) => (a < b ? -1 : 1)))
    : value
));
