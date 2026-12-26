import type { components } from '../../api/schema';
import { allFields, isOfType, type Condition, type Definition, type Field } from './definition';

export type Comparison = components['schemas']['NumberComparison'];
export type GroupMode = 'all' | 'any';
export interface Group { type: GroupMode; conditions: Condition[] }
export type Rule = Exclude<Condition, { type?: 'all' } | { type?: 'any' }>;

export const COMPARISONS = ['Equal', 'Less', 'LessOrEqual', 'Greater', 'GreaterOrEqual'] as const satisfies readonly Comparison[];

/** What a rule asks about the answer of a field. */
export const TESTS = ['answered', 'yes', 'no', 'option', ...COMPARISONS, 'outsideExpected'] as const;
export type Test = (typeof TESTS)[number];

export const isGroup = (condition: Condition): condition is Extract<Condition, { type?: GroupMode; conditions: unknown }> => 'conditions' in condition;

/** Reads a condition as a group. A single rule counts as a group with one part. */
export function groupOf(condition: Condition | null | undefined): Group {
  if (!condition) {
    return { type: 'all', conditions: [] };
  }

  return isGroup(condition)
    // The contract writes the parts of "any" as unknown, although they are the same as those of "all".
    ? { type: condition.type === 'any' ? 'any' : 'all', conditions: condition.conditions as Condition[] }
    : { type: 'all', conditions: [condition] };
}

const keys = new WeakMap<Condition, string>();

/** A name for a condition while it is open in the editor. The contract gives conditions no id. */
export function keyOf(condition: Condition): string {
  const known = keys.get(condition);
  if (known) {
    return known;
  }

  const key = crypto.randomUUID();
  keys.set(condition, key);
  return key;
}

/** Puts a changed condition in the place of another one. It keeps the name, so that the focus stays in its inputs. */
export function replaceCondition(conditions: readonly Condition[], old: Condition, next: Condition): Condition[] {
  keys.set(next, keyOf(old));
  return conditions.map((one) => (one === old ? next : one));
}

const rulesOf = (condition: Condition): Rule[] => (isGroup(condition) ? groupOf(condition).conditions.flatMap(rulesOf) : [condition]);

/** The other fields with a condition that asks for one of these fields, or for one option of them. */
export const fieldsAsking = (definition: Definition, fieldIds: readonly string[], optionId?: string) => (
  allFields(definition).filter(({ id, visibleWhen, requiredWhen }) => !fieldIds.includes(id) && [visibleWhen, requiredWhen].some((condition) => (
    condition && rulesOf(condition).some((rule) => fieldIds.includes(rule.fieldId) && (!optionId || (rule.type === 'option' && rule.optionId === optionId)))
  )))
);

/** Writes a group as simply as it can be said: one rule needs no group around it, and without parts there is no condition. */
export function conditionOf({ type, conditions }: Group): Condition | null {
  const [only] = conditions;
  if (!only) {
    return null;
  }

  return conditions.length === 1 && !isGroup(only) ? only : { type, conditions };
}

/** The questions that fit the kind of a field. */
export function testsFor(field: Field): Test[] {
  const more = (): Test[] => {
    if (isOfType(field, 'checkbox', 'yesNo')) {
      return ['yes', 'no'];
    }

    if (isOfType(field, 'singleChoice', 'multipleChoice')) {
      return ['option'];
    }

    return isOfType(field, 'number', 'score') ? [...COMPARISONS, ...(field.expected ? ['outsideExpected' as const] : [])] : [];
  };
  return ['answered', ...more()];
}

export function testOf(rule: Rule): Test {
  switch (rule.type) {
    case 'boolean':
      return rule.value ? 'yes' : 'no';
    case 'option':
      return 'option';
    case 'number':
      return rule.comparison;
    case 'outsideExpected':
      return 'outsideExpected';
    default:
      return 'answered';
  }
}

/** A rule for a question about a field, with a first value that the person can change. */
export function ruleFor(field: Field, test: Test, value = 0): Rule {
  const fieldId = field.id;
  switch (test) {
    case 'answered':
    case 'outsideExpected':
      return { type: test, fieldId };
    case 'yes':
    case 'no':
      return { type: 'boolean', fieldId, value: test === 'yes' };
    case 'option':
      return { type: 'option', fieldId, optionId: isOfType(field, 'singleChoice', 'multipleChoice') ? field.options[0]?.id ?? '' : '' };
    default:
      return { type: 'number', fieldId, comparison: test, value };
  }
}
