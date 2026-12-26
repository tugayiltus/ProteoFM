import { expect, test } from 'vitest';
import { DEVICE, FAULT_TEXT, FAULT_TYPE, form, NO_POWER, OTHER_FAULT, PICKUP, POS_FORM, READER_PHOTO, RIDE_FORM } from '../../../test/requestCatalog';
import { evaluate, faultOf, keepFitting, toAnsweredFields, visibleAnswers, type Answers } from './answers';
import { fieldsBefore, moveTo, newField, textOf, type FormField } from './form';

const NUMBER: FormField = {
  id: 'number', phase: 'Start', label: 'Pressure', isRequired: false, type: 'number', unit: 'bar', precision: 1, minimum: 0, maximum: 10,
  expected: { minimum: 2, maximum: 6 },
};
const REASON: FormField = {
  id: 'reason', phase: 'Start', label: 'Reason', isRequired: false, type: 'text', requiredWhen: { type: 'outsideExpected', fieldId: NUMBER.id },
};
const OTHER: Answers = { [DEVICE.id]: { text: 'POS-17' }, [FAULT_TYPE.id]: { optionIds: [OTHER_FAULT.id] }, [FAULT_TEXT.id]: { text: 'It beeps' } };
const visibleIds = (answers: Answers) => evaluate(POS_FORM, answers).filter(({ isVisible }) => isVisible).map(({ fieldId }) => fieldId);

test('a field appears with its condition, and its answer stays in the browser while it is hidden', () => {
  expect(visibleIds({})).toEqual([DEVICE.id, FAULT_TYPE.id, READER_PHOTO.id]);
  expect(visibleIds(OTHER)).toContain(FAULT_TEXT.id);
  const changed = { ...OTHER, [FAULT_TYPE.id]: { optionIds: [NO_POWER.id] } };
  expect(visibleAnswers(evaluate(POS_FORM, changed), changed).map(({ fieldId }) => fieldId)).toEqual([DEVICE.id, FAULT_TYPE.id]);
});

test('an answer can make another one required, and a wrong answer does not count in a condition', () => {
  const definition = form('Values', NUMBER, REASON);
  const reason = (number: number) => evaluate(definition, { [NUMBER.id]: { number } }).at(-1);
  expect(reason(4)).toMatchObject({ isRequired: false, fault: null });
  expect(reason(8)).toMatchObject({ isRequired: true, fault: 'Missing' });
  expect(reason(80)).toMatchObject({ isRequired: false, fault: null });
});

test('each kind of answer is checked against the limits of its field', () => {
  expect(faultOf(NUMBER, { number: 11 })).toBe('OutsideLimits');
  expect(faultOf(NUMBER, { number: 1.25 })).toBe('TooPrecise');
  expect(faultOf(NUMBER, { number: 1.2 })).toBeNull();
  expect(faultOf(NUMBER, { text: '4' })).toBe('WrongType');
  expect(faultOf(FAULT_TYPE, { optionIds: ['gone'] })).toBe('UnknownOption');
  expect(faultOf(FAULT_TYPE, { optionIds: [NO_POWER.id, OTHER_FAULT.id] })).toBe('TooManyOptions');
  expect(faultOf(READER_PHOTO, { file: new File(['x'], 'plan.pdf', { type: 'application/pdf' }) })).toBe('WrongContentType');
  expect(faultOf(READER_PHOTO, { file: new File([], 'empty.png', { type: 'image/png' }) })).toBe('WrongFileSize');
  expect(faultOf(newField('place'), { latitude: 41, longitude: null })).toBe('Missing');
  expect(faultOf(newField('place'), { latitude: 91, longitude: 29 })).toBe('OutsideLimits');
});

test('another version keeps the answers that fit it and names the others', () => {
  const next = form('Device', DEVICE, { ...FAULT_TYPE, type: 'singleChoice', options: [NO_POWER] });
  expect(keepFitting(POS_FORM, next, OTHER)).toEqual({ kept: { [DEVICE.id]: { text: 'POS-17' } }, lost: ['Fault type', 'What happens?'] });
  expect(keepFitting(POS_FORM, RIDE_FORM, OTHER).kept).toEqual({});
});

test('the summary shows the options in words and a file by its name', () => {
  const file = new File(['x'], 'reader.png', { type: 'image/png' });
  const shown = toAnsweredFields(POS_FORM, [{ fieldId: FAULT_TYPE.id, answer: { optionIds: [NO_POWER.id] } }, { fieldId: READER_PHOTO.id, answer: { file } }]);
  expect(shown).toMatchObject([{ section: 'Device', label: 'Fault type', options: ['No power'] }, { label: 'Photo of the reader', text: 'reader.png' }]);
});

test('a condition can ask only for earlier fields, and an item moves to its new place', () => {
  expect(fieldsBefore(POS_FORM, FAULT_TYPE)).toEqual([DEVICE]);
  const moved = moveTo([DEVICE, FAULT_TYPE, PICKUP], PICKUP.id, 0);
  expect(moved).toEqual([PICKUP, DEVICE, FAULT_TYPE]);
});

test('two forms with the same content are the same in whatever order their parts are written', () => {
  const { type, ...others } = DEVICE;
  expect(textOf(form('Device', { ...others, type, instructions: null } as FormField))).toBe(textOf(form('Device', DEVICE)));
  expect(textOf(form('Device', { ...DEVICE, label: 'Number' }))).not.toBe(textOf(form('Device', DEVICE)));
});
