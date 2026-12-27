// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { answered, evidence, FAILED, FORM_VERSION, INSPECTIONS, inspectionServer, LEAKING, OPEN, PICTURES } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CAUSE, CHECKS, FORM, LEAKS } from '../../../test/procedures';
import { INSPECTION_RESULT, onResults } from '../../../test/results';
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

/** The inspection after its hand-in: a critical item failed, a choice and a text are answered, and a photo has a note. */
const HANDED_IN = {
  item: FAILED, definition: DEFINITION, pieces: [evidence(0, { fieldId: LEAKS, note: 'Below the seal.' })],
  answers: [
    answered(LEAKING), answered({ type: 'text', fieldId: CAUSE, value: 'At the seal' }), answered({ type: 'choice', fieldId: STATE, optionIds: ['bad'] }),
  ],
  more: { result: { score: 50, points: 10, highestPoints: 20, failedFieldIds: [LEAKS], criticalFieldIds: [LEAKS], isNonconforming: true } },
};
const reader = { 'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders' as const, facilityIds: null }] }) };

test('after the hand-in the questions and the list of what failed are translated, and what a person recorded is not', async () => {
  const api = new FakeApi({ ...reader, ...inspectionServer(HANDED_IN).routes, [READ]: () => APPROVED });
  const { user } = await openApp(`/inspections/${FAILED.id}`, api);
  const leaks = within(await screen.findByRole('group', { name: `1.1 ${LEAK_DE.label}` }));
  expect(leaks.getByText(`1.1 ${LEAK_DE.label}`)).toHaveAttribute('lang', 'de');
  expect(leaks.getByText('Below the seal.')).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: '3 Prüfungen' })).toBeInTheDocument();
  for (const name of ['Critical failures', 'Failed items']) {
    expect(within(screen.getByRole('list', { name })).getByText(`1.1 ${LEAK_DE.label}`)).toHaveAttribute('lang', 'de');
  }

  expect(within(screen.getByRole('group', { name: /Wo leckt sie/ })).getByText('At the seal')).not.toHaveAttribute('lang');
  // The answer is stored as the key of the choice, so its words follow the reader.
  expect(within(screen.getByRole('group', { name: CHOICE_DE.label })).getByText('Schlecht')).toHaveAttribute('lang', 'de');

  await user.click(screen.getByRole('button', { name: 'Show the original' }));
  expect(within(screen.getByRole('group', { name: CHOICE.label })).getByText('Bad')).toHaveAttribute('lang', 'en');
  expect(within(screen.getByRole('list', { name: 'Failed items' })).getByText(`1.1 ${LEAK.label}`)).toHaveAttribute('lang', 'en');
});

test('before the start the questions are read in the approved translation', async () => {
  const server = inspectionServer({ item: { ...OPEN, startedAt: null }, definition: DEFINITION, more: { canStart: true, canAnswer: false } });
  await openApp(`/inspections/${OPEN.id}`, new FakeApi({ ...reader, ...server.routes, [READ]: () => APPROVED }));
  expect(await screen.findByRole('group', { name: `1.1 ${LEAK_DE.label}` })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Start the inspection' })).toBeInTheDocument();
});

test('the result names the open questions by the approved translation, and the reason of a person stays', async () => {
  const photos = part(PICTURES, { label: 'Photos of the pump' }, { label: 'Fotos der Pumpe' });
  const api = onResults(new FakeApi(reader)).on({ [READ]: () => [...APPROVED, photos] });
  await openApp(`/inspections/${FAILED.id}/result`, api);
  const open = within(await screen.findByRole('list', { name: 'Questions without an answer' }));
  expect(await open.findByText('Fotos der Pumpe')).toHaveAttribute('lang', 'de');
  expect(open.getByText('Where were you?')).toBeInTheDocument();
  const [skipped] = INSPECTION_RESULT.summary.notApplicable;
  expect(within(screen.getByRole('list', { name: 'Questions that do not apply' })).getByText(skipped?.reason ?? '')).toBeInTheDocument();
  expect(screen.getByRole('group', { name: 'Fotos der Pumpe' })).toBeInTheDocument();
});

test('the result says why a text is still the original', async () => {
  const waiting = part(LEAKS, LEAK, null, { state: 'Waiting', code: 'translation.not_approved' });
  await openApp(`/inspections/${FAILED.id}/result`, onResults(new FakeApi(reader)).on({ [READ]: () => [waiting] }));
  expect(await screen.findByText(/^This procedure counts as a safety instruction/)).toBeInTheDocument();
  expect(screen.getByRole('group', { name: `1.1 ${LEAK.label}` })).toBeInTheDocument();
});
