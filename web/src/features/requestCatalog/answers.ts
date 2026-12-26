import type { components } from '../../api/schema';
import { groupOf, isGroup, type Condition, type Rule } from './conditions';
import { allFields, isOfType, LONGEST, type FormDefinition, type FormField } from './form';

type Schemas = components['schemas'];
export type AnswerFault = NonNullable<Schemas['AnswerFault']>;

/** What stands in the input of one field. Which part is used depends on the kind of the field. */
export interface Answer {
  text?: string;
  number?: number;
  yes?: boolean;
  optionIds?: string[];
  date?: string;
  latitude?: number | null;
  longitude?: number | null;
  file?: File;
}
/** By the id of the field. */
export type Answers = Readonly<Record<string, Answer>>;

/** What the rules of the form say about one field at the moment. */
export type FieldState = Pick<Schemas['FieldState'], 'fieldId' | 'isVisible' | 'isRequired' | 'fault'>;

export const LARGEST_LATITUDE = 90;
export const LARGEST_LONGITUDE = 180;

/** Gives, changes or takes back one answer. */
export function withAnswer(answers: Answers, fieldId: string, answer: Answer | null): Answers {
  const { [fieldId]: _old, ...others } = answers;
  return answer ? { ...others, [fieldId]: answer } : others;
}

export function hasContent({ text, optionIds, date, latitude, longitude, ...others }: Answer) {
  return Boolean(text?.trim()) || Boolean(optionIds?.length) || Boolean(date)
    || (latitude ?? null) !== null || (longitude ?? null) !== null || Object.values(others).some((value) => value !== undefined);
}

function faultOfNumber(field: FormField, value: number): AnswerFault | null {
  if (!isOfType(field, 'number', 'score')) {
    return 'WrongType';
  }

  if (value < field.minimum || value > field.maximum) {
    return 'OutsideLimits';
  }

  return Number(value.toFixed(isOfType(field, 'number') ? field.precision : 0)) === value ? null : 'TooPrecise';
}

function faultOfFile(field: FormField, file: File): AnswerFault | null {
  if (!isOfType(field, 'photo', 'signature', 'file')) {
    return 'WrongType';
  }

  if (!field.contentTypes.some((type) => type.toLowerCase() === file.type.toLowerCase())) {
    return 'WrongContentType';
  }

  return file.size <= 0 || file.size > field.largestBytes ? 'WrongFileSize' : null;
}

function faultOfOptions(field: FormField, optionIds: readonly string[]): AnswerFault | null {
  if (!isOfType(field, 'singleChoice', 'multipleChoice')) {
    return 'WrongType';
  }

  if (!optionIds.every((id) => field.options.some((option) => option.id === id))) {
    return 'UnknownOption';
  }

  return isOfType(field, 'singleChoice') && optionIds.length > 1 ? 'TooManyOptions' : null;
}

/** What is wrong with an answer that has something in it. The server checks it again when the request is sent. */
export function faultOf(field: FormField, { text, number, yes, optionIds, date, latitude, longitude, file }: Answer): AnswerFault | null {
  if (text !== undefined) {
    const longest = isOfType(field, 'barcode') ? LONGEST.barcode : LONGEST.text;
    return isOfType(field, 'text', 'barcode') ? (text.length > longest ? 'TooLong' : null) : 'WrongType';
  }

  if (number !== undefined) {
    return faultOfNumber(field, number);
  }

  if (yes !== undefined) {
    return isOfType(field, 'checkbox', 'yesNo') ? null : 'WrongType';
  }

  if (optionIds !== undefined) {
    return faultOfOptions(field, optionIds);
  }

  if (date !== undefined) {
    return isOfType(field, 'date') ? null : 'WrongType';
  }

  if (file !== undefined) {
    return faultOfFile(field, file);
  }

  if (!isOfType(field, 'place')) {
    return 'WrongType';
  }

  if ((latitude ?? null) === null || (longitude ?? null) === null) {
    return 'Missing';
  }

  return Math.abs(latitude ?? 0) > LARGEST_LATITUDE || Math.abs(longitude ?? 0) > LARGEST_LONGITUDE ? 'OutsideLimits' : null;
}

interface Counted { field: FormField; answer: Answer }

function isOutsideExpected({ field, answer: { number } }: Counted) {
  const range = isOfType(field, 'number', 'score') ? field.expected : null;
  return Boolean(range && number !== undefined && (number < range.minimum || number > range.maximum));
}

function ruleHolds(rule: Rule, counted: ReadonlyMap<string, Counted>): boolean {
  const found = counted.get(rule.fieldId);
  if (!found) {
    return false;
  }

  const { number, yes, optionIds } = found.answer;
  switch (rule.type) {
    case 'boolean':
      return yes === rule.value;
    case 'option':
      return optionIds?.includes(rule.optionId) ?? false;
    case 'outsideExpected':
      return isOutsideExpected(found);
    case 'number': {
      if (number === undefined) {
        return false;
      }

      return {
        Equal: number === rule.value,
        Less: number < rule.value,
        LessOrEqual: number <= rule.value,
        Greater: number > rule.value,
        GreaterOrEqual: number >= rule.value,
      }[rule.comparison];
    }
    default:
      return true;
  }
}

function holds(condition: Condition, counted: ReadonlyMap<string, Counted>): boolean {
  if (!isGroup(condition)) {
    return ruleHolds(condition, counted);
  }

  const { type, conditions } = groupOf(condition);
  return type === 'any' ? conditions.some((one) => holds(one, counted)) : conditions.every((one) => holds(one, counted));
}

/**
 * Which fields are shown and required, and what is wrong with the answers. It follows the rules of the server, which has no
 * operation for this in the portal: the fields in their order, and only a right answer of a visible field counts in later conditions.
 */
export function evaluate(definition: FormDefinition, answers: Answers): FieldState[] {
  const counted = new Map<string, Counted>();
  return allFields(definition).map((field) => {
    if (field.visibleWhen && !holds(field.visibleWhen, counted)) {
      return { fieldId: field.id, isVisible: false, isRequired: false, fault: null };
    }

    const isRequired = Boolean(field.isRequired) || Boolean(field.requiredWhen && holds(field.requiredWhen, counted));
    const answer = answers[field.id];
    if (!answer || !hasContent(answer)) {
      return { fieldId: field.id, isVisible: true, isRequired, fault: isRequired ? 'Missing' : null };
    }

    const fault = faultOf(field, answer);
    if (!fault) {
      counted.set(field.id, { field, answer });
    }

    return { fieldId: field.id, isVisible: true, isRequired, fault };
  });
}

/** The answers that go to the server: those of visible fields with something in them. A hidden field never leaves the browser. */
export function visibleAnswers(states: readonly FieldState[], answers: Answers): { fieldId: string; answer: Answer }[] {
  return states.flatMap(({ fieldId, isVisible }) => {
    const answer = answers[fieldId];
    return isVisible && answer && hasContent(answer) ? [{ fieldId, answer }] : [];
  });
}

/** An answer as the server takes it. A file was sent before and is named by its id. */
export function toRequestAnswer(fieldId: string, { file: _file, ...answer }: Answer, fileId?: string): Schemas['RequestAnswer'] {
  return fileId ? { fieldId, fileId } : { fieldId, ...answer };
}

/** The answers that another version of the form can take over, and the labels of the fields whose answer is lost. */
export function keepFitting(before: FormDefinition, next: FormDefinition, answers: Answers): { kept: Answers; lost: string[] } {
  const fields = new Map(allFields(next).map((field) => [field.id, field]));
  const given = allFields(before).filter(({ id }) => answers[id] && hasContent(answers[id]));
  const fits = ({ id }: FormField) => {
    const field = fields.get(id);
    const answer = answers[id];
    return field && answer && faultOf(field, answer) === null;
  };
  return {
    kept: Object.fromEntries(given.filter(fits).flatMap(({ id }) => (answers[id] ? [[id, answers[id]]] : []))),
    lost: given.filter((field) => !fits(field)).map(({ label }) => label),
  };
}

/** The answers before they are sent, in the same shape as the server gives them back later. A file is named, not shown. */
export function toAnsweredFields(definition: FormDefinition, given: readonly { fieldId: string; answer: Answer }[]): (Schemas['AnsweredField'] & { sectionId: string })[] {
  const answers = new Map(given.map(({ fieldId, answer }) => [fieldId, answer]));
  return definition.sections.flatMap((section) => section.fields.flatMap((field) => {
    const answer = answers.get(field.id);
    return answer ? [{
      fieldId: field.id,
      sectionId: section.id,
      section: section.title,
      label: field.label,
      unit: isOfType(field, 'number') ? field.unit : null,
      text: answer.file?.name ?? answer.text ?? null,
      number: answer.number ?? null,
      yes: answer.yes ?? null,
      options: 'options' in field && answer.optionIds
        ? field.options.filter(({ id }) => answer.optionIds?.includes(id)).map(({ label }) => label)
        : null,
      date: answer.date ?? null,
      latitude: answer.latitude ?? null,
      longitude: answer.longitude ?? null,
      file: null,
    }] : [];
  }));
}
