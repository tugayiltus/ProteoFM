// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { answered, FORM_VERSION, INSPECTIONS, inspectionServer, LEAKING, OPEN } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CAUSE, CHECKS, FORM, LEAKS } from '../../../test/procedures';
import { FAILED_STEP, READ } from '../../../test/translations';
import type { TranslationItem } from '../translations/translations';

const ONE = `${INSPECTIONS}/${OPEN.id}`;
const STATE = 'state-of-the-pump';
const LEAK = { label: 'Does the pump leak?', instructions: 'Look below the seal.' };
const LEAK_DE = { label: 'Leckt die Pumpe?', instructions: 'Unter der Dichtung nachsehen.' };
const WHERE = { label: 'Where does it leak?' };
const WHERE_DE = { label: 'Wo leckt sie?' };
const CHOICE = { label: 'State', note: 'Compare with the last visit.', 'option.good': 'Good', 'option.bad': 'Bad' };
const CHOICE_DE = { label: 'Zustand', note: 'Mit dem letzten Besuch vergleichen.', 'option.good': 'Gut', 'option.bad': 'Schlecht' };
const DEFINITION: typeof FORM = { sections: [...FORM.sections, { id: 'more', title: 'More', fields: [
  { type: 'singleChoice', id: STATE, phase: 'Work', label: CHOICE.label, note: CHOICE.note, options: [{ id: 'good', label: 'Good' }, { id: 'bad', label: 'Bad' }] },
] }] };

const part = (partId: string, original: Record<string, string>, texts: Record<string, string> | null, more: Partial<TranslationItem> = {}): TranslationItem => ({
  ...FAILED_STEP, id: FORM_VERSION, partId, language: 'de', original, texts, code: null, state: 'Reviewed', ...more,
});
const APPROVED = [
  part(CHECKS, { title: 'Checks' }, { title: 'Prüfungen' }), part(LEAKS, LEAK, LEAK_DE), part(CAUSE, WHERE, WHERE_DE), part(STATE, CHOICE, CHOICE_DE),
];

async function openForm(read: Handler, answers = [answered(LEAKING)]) {
  const api = new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    ...inspectionServer({ definition: DEFINITION, answers }).routes,
    [READ]: read,
  });
  const { user } = await openApp(`/inspections/${OPEN.id}`, api);
  return { api, user };
}

test('the approved translation stands at questions, help texts, choices and follow-up questions, with its language', async () => {
  const { api } = await openForm(() => APPROVED);
  const leaks = within(await screen.findByRole('group', { name: `1.1 ${LEAK_DE.label}` }));
  expect(leaks.getByText(LEAK_DE.instructions)).toHaveAttribute('lang', 'de');
  expect(screen.getByRole('heading', { name: '3 Prüfungen' })).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /Wo leckt sie/ })).toBeInTheDocument();
  expect(screen.getByRole('radio', { name: 'Gut' })).toBeInTheDocument();
  expect(screen.getByText('Gut')).toHaveAttribute('lang', 'de');
  expect(screen.getByText(CHOICE_DE.note)).toHaveAttribute('lang', 'de');
  // The list of what is still missing leads to the question by the same name.
  expect(screen.getByText(WHERE_DE.label, { selector: 'li span' })).toHaveAttribute('lang', 'de');
  // Nobody has translated this one.
  expect(screen.getByRole('spinbutton', { name: /Pressure/ })).toBeInTheDocument();
  expect(api.sent(READ)).toEqual([{ items: [{ kind: 'Instruction', id: FORM_VERSION }], language: 'en' }]);
});

test('an answer to a translated choice is sent as its key', async () => {
  const { api, user } = await openForm(() => APPROVED);
  await user.click(await screen.findByRole('radio', { name: 'Schlecht' }));
  await waitFor(() => expect(api.sent(`PUT ${ONE}/answers/${STATE}`)).toEqual([
    { version: 0, answer: { type: 'choice', fieldId: STATE, optionIds: ['bad'] } },
  ]));
});

test('the form is filled in before the translation is here, and its arrival keeps the typed text and the place', async () => {
  let arrive: (items: TranslationItem[]) => void = () => undefined;
  const { api, user } = await openForm(() => new Promise((resolve) => { arrive = resolve; }));
  const cause = await screen.findByRole('textbox', { name: /Where does it leak/ });
  await user.type(cause, 'At the');
  await waitFor(() => expect(api.sent(READ)).toHaveLength(1));
  arrive(APPROVED);
  expect(await screen.findByRole('textbox', { name: /Wo leckt sie/ })).toBe(cause);
  expect(cause).toHaveFocus();
  expect(cause).toHaveValue('At the');
  await user.type(cause, ' seal');
  await waitFor(() => expect(api.sent(`PUT ${ONE}/answers/${CAUSE}`).at(-1)).toMatchObject({ answer: { type: 'text', fieldId: CAUSE, value: 'At the seal' } }));
});

test('the original stays one step away, and the step keeps what is typed', async () => {
  const { user } = await openForm(() => APPROVED);
  const cause = await screen.findByRole('textbox', { name: /Wo leckt sie/ });
  await user.type(cause, 'At the seal');
  await user.click(screen.getByRole('button', { name: 'Show the original' }));
  expect(screen.getByRole('textbox', { name: /Where does it leak/ })).toBe(cause);
  expect(cause).toHaveValue('At the seal');
  expect(screen.getByText(LEAK.instructions)).toHaveAttribute('lang', 'en');
});

test.each([
  ['the server holds it back', () => [part(LEAKS, LEAK, null, { state: 'Waiting', code: 'translation.not_approved' })]],
  ['the server sends the text of the machine', () => [part(LEAKS, LEAK, LEAK_DE, { state: 'Machine' })]],
] as const)('a translation that nobody approved is not shown, and the form says why: %s', async (_, read) => {
  await openForm(read);
  expect(await screen.findByText(/^This procedure counts as a safety instruction/)).toBeInTheDocument();
  expect(screen.getByRole('group', { name: `1.1 ${LEAK.label}` })).toBeInTheDocument();
  expect(screen.getByText(LEAK.instructions)).toHaveAttribute('lang', 'en');
  expect(screen.queryByText(LEAK_DE.instructions)).toBeNull();
});

test.each([
  ['without a translation', () => []],
  ['after a reading error', () => problem(403, 'auth.forbidden')],
] as const)('the form works in the original: %s', async (_, read) => {
  const { api, user } = await openForm(read, []);
  const leaks = within(await screen.findByRole('group', { name: `1.1 ${LEAK.label}` }));
  await waitFor(() => expect(api.sent(READ)).not.toEqual([]));
  await user.click(leaks.getByRole('radio', { name: 'Yes' }));
  expect(await leaks.findByText('Saved')).toBeInTheDocument();
  expect(screen.queryByText(/^This procedure counts as a safety instruction/)).toBeNull();
  expect(screen.queryByRole('button', { name: 'Show the original' })).toBeNull();
});
