// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { GLOSSARY, SETTINGS, TERMS, TRANSLATION_OFF, TRANSLATION_ON } from '../../../test/translations';

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': administrator(), [`GET ${SETTINGS}`]: () => TRANSLATION_ON, [`GET ${GLOSSARY}`]: () => TERMS, ...more,
});
const lost = () => {
  throw new TypeError('The connection is lost');
};
const keysOf = (api: FakeApi, route: string) => (
  api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

test('a new organization reads that translation is off and what never goes to the server', async () => {
  await openApp('/settings/translations', server({ [`GET ${SETTINGS}`]: () => TRANSLATION_OFF }));

  expect(await screen.findByText(/^Translation is off\./)).toBeInTheDocument();
  expect(screen.getByRole('checkbox', { name: 'Translate content' })).not.toBeChecked();
  expect(screen.getByText(/^Work in sensitive categories, incidents/)).toBeInTheDocument();
  expect(screen.getByText('Answers in procedures, signatures and other evidence.')).toBeInTheDocument();
  expect(screen.getByRole('checkbox', { name: 'Send sensitive texts as well' })).not.toBeChecked();
});

test('translation is turned on with languages and a server', async () => {
  let stored = TRANSLATION_OFF;
  const api = server({
    [`GET ${SETTINGS}`]: () => stored,
    [`PUT ${SETTINGS}`]: () => {
      stored = { ...TRANSLATION_ON, targetLanguages: ['de', 'fr'], version: 1 };
      return stored;
    },
  });
  const { user } = await openApp('/settings/translations', api);

  await user.click(await screen.findByRole('checkbox', { name: 'Translate content' }));
  await user.click(screen.getByRole('checkbox', { name: 'Français' }));
  await user.click(screen.getByRole('checkbox', { name: 'Deutsch' }));
  await user.type(screen.getByLabelText(/^Address of the server/), 'https://translate.north.test');
  await user.type(screen.getByLabelText(/^Access key/), 'synthetic-key');
  await user.click(screen.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(api.sent(`PUT ${SETTINGS}`)).toEqual([{
    version: 0, isOn: true, sourceLanguage: 'en', targetLanguages: ['de', 'fr'], provider: 'LibreTranslate',
    address: 'https://translate.north.test', key: 'synthetic-key', needsReview: false, sendsSensitive: false,
  }]);
  await waitFor(() => expect(screen.queryByText(/^Translation is off\./)).toBeNull());
  expect(screen.getByLabelText(/^Access key/)).toHaveValue('');
});

test('translation cannot be turned on without a language and a server', async () => {
  const api = server({ [`GET ${SETTINGS}`]: () => TRANSLATION_OFF });
  const { user } = await openApp('/settings/translations', api);

  await user.click(await screen.findByRole('checkbox', { name: 'Translate content' }));
  await user.click(screen.getByRole('button', { name: 'Save' }));

  expect(screen.getByLabelText(/^Address of the server/)).toBeInvalid();
  expect(api.sent(`PUT ${SETTINGS}`)).toEqual([]);
});

test('the language of the originals is no language to translate into', async () => {
  const { user } = await openApp('/settings/translations', server());
  const source = await screen.findByRole('combobox', { name: /^Language of the originals/ });
  expect(screen.getByRole('checkbox', { name: 'Deutsch' })).toBeChecked();
  expect(screen.queryByRole('checkbox', { name: 'English' })).toBeNull();

  await user.click(source);
  await user.click(await listOf(source).findByRole('option', { name: 'Deutsch', hidden: true }));

  expect(screen.queryByRole('checkbox', { name: 'Deutsch' })).toBeNull();
  expect(screen.getByRole('checkbox', { name: 'English' })).not.toBeChecked();
  expect(screen.getByRole('checkbox', { name: 'Türkçe' })).toBeChecked();
});

test('a stored key is kept, or removed on purpose', async () => {
  const api = server({ [`PUT ${SETTINGS}`]: () => TRANSLATION_ON });
  const { user } = await openApp('/settings/translations', api);

  await user.click(await screen.findByRole('checkbox', { name: /^Show every other translation/ }));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${SETTINGS}`)).toHaveLength(1));
  await user.click(screen.getByRole('checkbox', { name: 'Remove the stored key' }));
  expect(screen.queryByLabelText(/^Access key/)).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(api.sent(`PUT ${SETTINGS}`)).toMatchObject([{ key: null, needsReview: false }, { key: '' }]));
});

test('an address that the operator has not approved is refused beside its field', async () => {
  const api = server({
    [`PUT ${SETTINGS}`]: () => problem(400, 'validation.failed', { errors: { address: ['destination_not_approved'] } }),
  });
  const { user } = await openApp('/settings/translations', api);
  const address = await screen.findByLabelText(/^Address of the server/);
  await user.clear(address);
  await user.type(address, 'https://other.north.test');
  await user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(address).toHaveFocus());
  expect(address).toBeInvalid();
  expect(address).toHaveValue('https://other.north.test');
});

test('the same change is sent again after a lost connection, and the typed values stay', async () => {
  let isOnline = false;
  const api = server({ [`PUT ${SETTINGS}`]: () => (isOnline ? TRANSLATION_ON : lost()) });
  const { user } = await openApp('/settings/translations', api);
  await user.click(await screen.findByRole('checkbox', { name: 'Send sensitive texts as well' }));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await screen.findByText(/^It is not certain that this was saved/);
  expect(screen.getByRole('checkbox', { name: 'Send sensitive texts as well' })).toBeChecked();

  isOnline = true;
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await screen.findByText('Your changes are saved.');
  const [first, second] = keysOf(api, `PUT ${SETTINGS}`);
  expect(first).toBeTruthy();
  expect(second).toBe(first);
});

test('a new version of the glossary has the added, the changed and without the removed term', async () => {
  let stored = TERMS;
  const api = server({
    [`GET ${GLOSSARY}`]: () => stored,
    [`POST ${GLOSSARY}`]: (body) => {
      stored = { ...TERMS, ...body as object, number: 3 };
      return stored;
    },
  });
  const { user } = await openApp('/settings/translations?tab=glossary', api);
  expect((await rowOf('Chiller')).getByText('Kältemaschine')).toHaveAttribute('lang', 'de');
  expect(screen.getByRole('button', { name: 'Publish a new version' })).toHaveAttribute('aria-disabled', 'true');

  await user.click(screen.getByRole('button', { name: 'Remove Air handling unit' }));
  expect(screen.getByRole('button', { name: 'Add a term' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Change Chiller' }));
  expect(screen.getByRole('heading', { name: 'Change the term' })).toHaveFocus();
  await user.type(screen.getByRole('textbox', { name: 'Türkçe' }), 'Soğutma grubu');
  await user.click(screen.getByRole('button', { name: 'Put into the list' }));
  await user.click(screen.getByRole('button', { name: 'Add a term' }));
  await user.type(screen.getByRole('textbox', { name: /^Term/ }), ' Boiler ');
  await user.type(screen.getByRole('textbox', { name: 'Deutsch' }), 'Kessel');
  await user.click(screen.getByRole('button', { name: 'Put into the list' }));
  expect(api.sent(`POST ${GLOSSARY}`)).toEqual([]);
  await user.click(screen.getByRole('button', { name: 'Publish a new version' }));

  expect(await screen.findByText('The new version is published.')).toBeInTheDocument();
  expect(api.sent(`POST ${GLOSSARY}`)).toEqual([{
    number: 2,
    terms: [
      { term: 'Chiller', texts: { de: 'Kältemaschine', tr: 'Soğutma grubu' } },
      { term: 'Boiler', texts: { de: 'Kessel' } },
    ],
  }]);
  expect(await screen.findByText(/^Version 3, published/)).toBeInTheDocument();
});

test('a term is not taken twice and not without a word', async () => {
  const { user } = await openApp('/settings/translations?tab=glossary', server());
  await user.click(await screen.findByRole('button', { name: 'Add a term' }));
  const term = screen.getByRole('textbox', { name: /^Term/ });
  await user.type(term, 'chiller');
  await user.click(screen.getByRole('button', { name: 'Put into the list' }));
  expect(term).toBeInvalid();
  expect(term).toHaveFocus();

  await user.type(term, ' pump');
  await user.click(screen.getByRole('button', { name: 'Put into the list' }));
  expect(term).toBeValid();
  expect(screen.getByRole('textbox', { name: 'Türkçe' })).toHaveFocus();
});

test('a glossary that somebody else has published is not overwritten', async () => {
  const api = server({ [`POST ${GLOSSARY}`]: () => problem(409, 'version.conflict') });
  const { user } = await openApp('/settings/translations?tab=glossary', api);
  await user.click(await screen.findByRole('button', { name: 'Remove Chiller' }));
  await user.click(screen.getByRole('button', { name: 'Publish a new version' }));

  await expectAlert('Someone else has changed this');
  api.on({ [`GET ${GLOSSARY}`]: () => ({ ...TERMS, number: 3, terms: TERMS.terms.slice(1) }) });
  await user.click(within(screen.getByRole('main')).getByRole('button', { name: 'Load the current version' }));
  // The draft is lost only after an answer.
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByText(/^Version 3, published/)).toBeInTheDocument();
  await rowOf('Chiller');
});

test('a newer glossary that is read meanwhile does not throw the draft away', async () => {
  const api = server();
  const { user } = await openApp('/settings/translations?tab=glossary', api);
  await user.click(await screen.findByRole('button', { name: 'Remove Chiller' }));
  api.on({ [`GET ${GLOSSARY}`]: () => ({ ...TERMS, number: 3 }) });
  const reads = api.asked(`GET ${GLOSSARY}`).length;
  window.dispatchEvent(new Event('visibilitychange'));
  await waitFor(() => expect(api.asked(`GET ${GLOSSARY}`).length).toBeGreaterThan(reads));
  expect(screen.getByText(/^Version 2, published/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Remove Chiller' })).not.toBeInTheDocument();
});
