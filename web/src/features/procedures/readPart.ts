import { isOfType, labelOf, type Definition, type Field } from './definition';

export interface ReadText { text: string; lang: string | undefined }

/** Gives one text of a section or a question as the reader gets it, by the name that the server gives it, with its language. */
export type ReadPart = (partId: string, name: string, original: string) => ReadText;

/** The texts as they were written, when their language is not known. */
export const readOriginal: ReadPart = (_partId, _name, original) => ({ text: original, lang: undefined });

/** The name of a section with its number and its code. */
export function readSection({ id, number, code, title }: Definition['sections'][number], read: ReadPart): ReadText {
  const { text, lang } = read(id, 'title', title);
  return { text: [number, code, text].filter(Boolean).join(' '), lang };
}

/** The question with its number in the form. */
export function readLabel(field: Pick<Field, 'id' | 'itemCode' | 'label'>, read: ReadPart): ReadText {
  const { text, lang } = read(field.id, 'label', field.label);
  return { text: labelOf({ itemCode: field.itemCode, label: text }), lang };
}

export const readInstructions = ({ id, instructions }: Field, read: ReadPart) => (
  instructions ? read(id, 'instructions', instructions) : null
);

/** The choices of a question. An answer names a choice by its id, so its text may be in any language. */
export const readOptions = (field: Field, read: ReadPart): (ReadText & { id: string })[] => (
  isOfType(field, 'singleChoice', 'multipleChoice')
    ? field.options.map(({ id, label }) => ({ id, ...read(field.id, `option.${id}`, label) }))
    : []
);
