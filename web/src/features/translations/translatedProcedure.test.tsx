// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { CHECKS, LEAKS } from '../../../test/procedures';
import { FAILED_STEP, READ } from '../../../test/translations';
import { PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import { BOUND, READING } from '../../../test/workProcedure';
import type { TranslationItem } from './translations';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const LEAK = { label: 'Does the pump leak?', instructions: 'Look below the seal.' };
const LEAK_DE = { label: 'Leckt die Pumpe?', instructions: 'Unter der Dichtung nachsehen.' };
const SAFETY = /^This procedure counts as a safety instruction/;
const NOT_APPROVED = 'translation.not_approved';

const part = (partId: string, original: Record<string, string>, more: Partial<TranslationItem>): TranslationItem => ({
  ...FAILED_STEP, id: READING.versionId, partId, language: 'de', original, texts: null, code: null, state: 'Reviewed', ...more,
});
const about = (more: Partial<TranslationItem>) => part(READING.versionId, { title: READING.title, description: READING.description }, more);
const leak = (more: Partial<TranslationItem>) => part(LEAKS, LEAK, more);
const server = (items: TranslationItem[], more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ONE}`]: () => ({ ...BOUND, canBindProcedure: false }),
  [`GET ${ONE}/history`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/files`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/procedure`]: () => READING,
  ...sideRoutes(ONE),
  // The page of the work also asks for the translation of the work itself.
  [READ]: (body) => ((body as { items: { kind: string }[] }).items[0]?.kind === 'Instruction' ? items : []),
  ...more,
});
async function openQuestions(api: FakeApi) {
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Questions of this version' }));
  return user;
}

test('an approved procedure is read in the language of the reader, and its original stays one step away', async () => {
  const api = server([
    about({ texts: { title: 'Erste Pumpenrunde', description: 'Um die Pumpe gehen.' } }),
    part(CHECKS, { title: 'Checks' }, { texts: { title: 'Prüfungen' } }),
    leak({ texts: LEAK_DE }),
  ]);
  const user = await openQuestions(api);

  expect(await screen.findByText(`1.1 ${LEAK_DE.label}`)).toHaveAttribute('lang', 'de');
  expect(screen.getByText(LEAK_DE.instructions)).toHaveAttribute('lang', 'de');
  expect(screen.getByText('Um die Pumpe gehen.')).toBeInTheDocument();
  expect(screen.getByText('Erste Pumpenrunde')).toBeInTheDocument();
  expect(screen.getByRole('list', { name: '3 Prüfungen' })).toBeInTheDocument();
  expect(screen.getByText('Translation checked by a person')).toBeInTheDocument();
  expect(screen.queryByText(SAFETY)).toBeNull();
  expect(api.sent(READ)).toContainEqual({ items: [{ kind: 'Instruction', id: READING.versionId }], language: 'en' });

  await user.click(screen.getByRole('button', { name: 'Show the original' }));
  expect(screen.getByText(`1.1 ${LEAK.label}`)).toHaveAttribute('lang', 'en');
  expect(screen.queryByText(LEAK_DE.instructions)).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Show the translation' }));
  expect(screen.getByText(LEAK_DE.instructions)).toBeInTheDocument();
});

test.each([
  ['the server holds it back', { state: 'Waiting', code: NOT_APPROVED, texts: null }],
  // The page does not rely on the server alone for a safety instruction.
  ['the server sends the text of the machine', { state: 'Machine', texts: LEAK_DE }],
] as const)('a translation that nobody approved is not shown, and the page says why: %s', async (_, more) => {
  await openQuestions(server([leak(more)]));
  expect(await screen.findByText(SAFETY)).toBeInTheDocument();
  expect(screen.getByText(`1.1 ${LEAK.label}`)).toBeInTheDocument();
  expect(screen.getByText(LEAK.instructions)).toBeInTheDocument();
  expect(screen.queryByText(LEAK_DE.instructions)).toBeNull();
  expect(screen.queryByRole('button', { name: 'Show the original' })).toBeNull();
});

test('what is not approved yet stands in the original beside what is', async () => {
  await openQuestions(server([
    about({ state: 'Waiting', code: NOT_APPROVED }), leak({ texts: LEAK_DE }),
  ]));
  expect(await screen.findByText(LEAK_DE.instructions)).toBeInTheDocument();
  expect(screen.getByText(READING.description)).toHaveAttribute('lang', 'en');
  expect(screen.getByText(SAFETY)).toBeInTheDocument();
});

test('a translation of another original is not shown', async () => {
  await openQuestions(server([part(LEAKS, { ...LEAK, instructions: 'Look above the seal.' }, { texts: LEAK_DE })]));
  expect(await screen.findByText(`1.1 ${LEAK_DE.label}`)).toBeInTheDocument();
  expect(screen.getByText(LEAK.instructions)).toBeInTheDocument();
  expect(screen.queryByText(LEAK_DE.instructions)).toBeNull();
});

test('all failed texts are tried again together', async () => {
  const second = '0198d000-0000-7000-8000-000000000013';
  const retry = (id: string | null) => `POST /orgs/${NORTH.id}/translations/${id}/retry`;
  let state: TranslationItem['state'] = 'Failed';
  const items = () => [about({ state }), leak({ state, translationId: second, version: 5 })];
  const api = server([], {
    [READ]: (body) => ((body as { items: { kind: string }[] }).items[0]?.kind === 'Instruction' ? items() : []),
    [retry(FAILED_STEP.translationId)]: () => about({ state: 'Waiting' }),
    [retry(second)]: () => {
      state = 'Waiting';
      return leak({ state });
    },
  });
  const user = await openQuestions(api);
  await user.click(await screen.findByRole('button', { name: 'Try again' }));
  expect(await screen.findByText(/^Some translations are being made/)).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull());
  expect(api.sent(retry(FAILED_STEP.translationId))).toEqual([{ version: FAILED_STEP.version }]);
  expect(api.sent(retry(second))).toEqual([{ version: 5 }]);
});
