import { expect, test } from 'vitest';
import { CAUSE, CHECKS, CLOSING, FORM, HANDED_OVER, LEAKS, PRESSURE } from '../../../test/procedures';
import { conditionOf, groupOf, testsFor } from './conditions';
import { allFields, changeField, FIELD_TYPES, fieldsBefore, move, newField, type Definition, type Field } from './definition';
import { differencesOf, textOf } from './differences';

const fieldOf = (id: string): Field => {
  const field = allFields(FORM).find((one) => one.id === id);
  if (!field) {
    throw new Error(`No field ${id}`);
  }

  return field;
};

const withSections = (change: (sections: Definition['sections']) => Definition['sections']): Definition => ({ ...FORM, sections: change(FORM.sections) });

test('a new field of every kind has an id of its own and is not required', () => {
  const fields = FIELD_TYPES.map((type) => newField(type, 'Start'));
  expect(new Set(fields.map(({ id }) => id)).size).toBe(FIELD_TYPES.length);
  expect(fields.every(({ phase, isRequired }) => phase === 'Start' && isRequired === false)).toBe(true);
});

test('an entry moves to its new place, and an unknown one changes nothing', () => {
  const items = ['a', 'b', 'c'].map((id) => ({ id }));
  expect(move(items, 'a', 2).map(({ id }) => id)).toEqual(['b', 'c', 'a']);
  expect(move(items, 'c', 0).map(({ id }) => id)).toEqual(['c', 'a', 'b']);
  expect(move(items, 'x', 0)).toEqual(items);
});

test('a condition is offered only fields that come earlier, in the form and in the work', () => {
  expect(fieldsBefore(FORM, fieldOf(LEAKS))).toEqual([]);
  expect(fieldsBefore(FORM, fieldOf(PRESSURE)).map(({ id }) => id)).toEqual([LEAKS, CAUSE]);
  const early: Field = { ...fieldOf(PRESSURE), phase: 'Start' };
  expect(fieldsBefore(changeField(FORM, early, CHECKS), early)).toEqual([]);
});

test('one rule stands alone, more rules stand in a group, and none is no condition', () => {
  const rule = { type: 'answered', fieldId: LEAKS } as const;
  expect(groupOf(rule)).toEqual({ type: 'all', conditions: [rule] });
  expect(conditionOf({ type: 'any', conditions: [rule] })).toEqual(rule);
  expect(conditionOf({ type: 'any', conditions: [rule, rule] })).toEqual({ type: 'any', conditions: [rule, rule] });
  expect(conditionOf({ type: 'all', conditions: [] })).toBeNull();
});

test('the expected range can be asked for only where there is one', () => {
  expect(testsFor(fieldOf(PRESSURE))).toContain('outsideExpected');
  expect(testsFor(newField('score', 'Work'))).not.toContain('outsideExpected');
  expect(testsFor(fieldOf(LEAKS))).toEqual(['answered', 'yes', 'no']);
});

test('a missing property and an empty one are the same', () => {
  const other = changeField(FORM, { ...fieldOf(PRESSURE), instructions: null, isRequired: false }, CHECKS);
  expect(textOf(other)).toBe(textOf(FORM));
  expect(differencesOf(FORM, other)).toEqual([]);
});

test('an answer "no" in a condition is not the same as "yes"', () => {
  const other = changeField(FORM, { ...fieldOf(CAUSE), visibleWhen: { type: 'boolean', fieldId: LEAKS, value: false } }, CHECKS);
  expect(textOf(other)).not.toBe(textOf(FORM));
  expect(differencesOf(FORM, other)).toEqual([{ id: CAUSE, what: 'field', kind: 'changed', name: 'Where does it leak?', parts: ['visibleWhen'] }]);
});

test('the comparison names what is new, gone, moved and changed', () => {
  const added = newField('text', 'Work');
  const mine = changeField(changeField(FORM, added, CLOSING), { ...fieldOf(PRESSURE), label: 'Outlet' }, CLOSING);
  const theirs = withSections((sections) => sections.map((section) => (
    section.id === CLOSING ? { ...section, title: 'End', number: '4', fields: [] } : section
  )));
  expect(differencesOf(mine, theirs)).toEqual([
    { id: CLOSING, what: 'section', kind: 'changed', name: 'Closing', parts: ['title', 'number'] },
    { id: HANDED_OVER, what: 'field', kind: 'onlyMine', name: 'The room is clean', parts: [] },
    { id: added.id, what: 'field', kind: 'onlyMine', name: '', parts: [] },
    { id: PRESSURE, what: 'field', kind: 'changed', name: 'Outlet', parts: ['label', 'section'] },
  ]);
  expect(differencesOf(FORM, withSections((sections) => [...sections].reverse())).map(({ parts }) => parts)).toEqual([['order'], ['order']]);
});
