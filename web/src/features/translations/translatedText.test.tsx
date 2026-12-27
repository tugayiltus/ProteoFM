// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH } from '../../../test/people';
import { LEAK } from '../../../test/requests';
import { READ, WAITING_TITLE } from '../../../test/translations';
import type { TranslationItem } from './translations';

const ADDRESS = `/portal/requests/${LEAK.id}`;
const REQUEST = `GET /orgs/${NORTH.id}/requests/mine/${LEAK.id}`;
const RETRY = `POST /orgs/${NORTH.id}/translations/${WAITING_TITLE.translationId}/retry`;
const GERMAN = { title: 'Wasser auf dem Boden', description: 'Es tropft aus der Pumpe.' };
const reading = (more: Partial<TranslationItem> = {}): TranslationItem => ({
  ...WAITING_TITLE, id: LEAK.id, partId: LEAK.id, original: { title: LEAK.title, description: LEAK.description }, texts: GERMAN, ...more,
});
const server = (item: TranslationItem, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': administrator(), [REQUEST]: () => LEAK, [READ]: () => [item], ...more,
});

test('a text is read in the language of the reader, with its label and its original', async () => {
  const api = server(reading());
  const { user } = await openApp(ADDRESS, api);

  expect(await screen.findByText(GERMAN.description)).toHaveAttribute('lang', 'de');
  expect(screen.getByText(GERMAN.title)).toBeInTheDocument();
  expect(screen.getByText('Machine translation')).toBeInTheDocument();
  expect(api.sent(READ)).toEqual([{ items: [{ kind: 'Work', id: LEAK.id }], language: 'en' }]);

  await user.click(screen.getByRole('button', { name: 'Show the original' }));
  expect(screen.getByText(LEAK.description)).toHaveAttribute('lang', 'en');
  expect(screen.queryByText('Machine translation')).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Show the translation' }));
  expect(screen.getByText(GERMAN.description)).toBeInTheDocument();
});

test.each([
  ['Waiting', null, /^The translation is being made/],
  ['Waiting', 'translation.not_approved', /^The translation waits for the approval/],
  ['Failed', 'translation.unavailable', /^There is no translation/],
] as const)('the original stays readable in the state %s with the code %s', async (state, code, text) => {
  await openApp(ADDRESS, server(reading({ state, code, texts: null })));
  expect(await screen.findByText(text)).toBeInTheDocument();
  expect(screen.getByText(LEAK.description)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Show the original' })).toBeNull();
});

test('a failed translation is tried again', async () => {
  let item = reading({ state: 'Failed', code: 'translation.unavailable', texts: null });
  const api = server(item, {
    [READ]: () => [item],
    [RETRY]: () => {
      item = reading({ state: 'Waiting', texts: null });
      return item;
    },
  });
  const { user } = await openApp(ADDRESS, api);
  await user.click(await screen.findByRole('button', { name: 'Try again' }));
  expect(await screen.findByText(/^The translation is being made/)).toBeInTheDocument();
  expect(api.sent(RETRY)).toEqual([{ version: WAITING_TITLE.version }]);
});

test('a translation of another original is not shown', async () => {
  const api = server(reading({ original: { title: LEAK.title, description: 'It drips from the valve.' } }));
  await openApp(ADDRESS, api);
  expect(await screen.findByText(LEAK.description)).toBeInTheDocument();
  await waitFor(() => expect(api.sent(READ)).toHaveLength(1));
  expect(screen.queryByText(GERMAN.description)).toBeNull();
});

test('without the right to the translation the original stays alone', async () => {
  const api = server(reading(), { [READ]: () => problem(403, 'auth.forbidden') });
  await openApp(ADDRESS, api);
  expect(await screen.findByText(LEAK.description)).toBeInTheDocument();
  await waitFor(() => expect(api.sent(READ)).not.toHaveLength(0));
  expect(screen.queryByText(GERMAN.description)).toBeNull();
});
