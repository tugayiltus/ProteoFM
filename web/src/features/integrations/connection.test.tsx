// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CLOSED_LINK, onIntegrations, PURCHASING, PURCHASING_LINK, SHOWN_ONCE, STORE_LINK } from '../../../test/integrations';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';

const PAGE = `/integrations/${PURCHASING_LINK.id}`;

const server = (more: Record<string, Handler | Reply> = {}) => onIntegrations(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageIntegrations', facilityIds: null }, { permission: 'ViewLocations', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

const openPage = async (api: FakeApi, path = PAGE, name = PURCHASING_LINK.name) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name });
  return app;
};

test('the page says what the connection may do and that this is fixed', async () => {
  await openPage(server());
  expect(screen.getByText('north-erp')).toBeInTheDocument();
  expect(await screen.findByText('Main site, West site')).toBeInTheDocument();
  expect(screen.getByText('Send catalogues and stock')).toBeInTheDocument();
  expect(screen.getByText(/never change afterwards/)).toBeInTheDocument();
});

test('a new key names its effect first, is shown once and is then gone', async () => {
  const api = server();
  const { user, address } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Replace the key' }));
  const question = within(await screen.findByRole('dialog', { name: 'Replace the key' }));
  expect(question.getByText(/The old key stops at once/)).toBeInTheDocument();
  expect(api.sent(`POST ${PURCHASING}/key`)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Replace the key' }));

  const shown = within(await screen.findByRole('dialog', { name: 'Key of the connection' }));
  expect(api.sent(`POST ${PURCHASING}/key`)).toEqual([{ version: PURCHASING_LINK.version, validDays: 180 }]);
  const copied: string[] = [];
  Object.defineProperty(navigator, 'clipboard', {
    configurable: true,
    value: {
      writeText: (text: string) => {
        copied.push(text);
        return Promise.resolve();
      },
    },
  });
  await user.click(shown.getByRole('button', { name: 'Copy' }));
  expect(await shown.findByText('Copied.')).toBeInTheDocument();
  expect(copied).toEqual([SHOWN_ONCE]);

  await user.click(shown.getByRole('button', { name: 'I have stored it' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.queryByDisplayValue(SHOWN_ONCE)).toBeNull();
  expect(address()).toBe(PAGE);
});

test('a browser that refuses the copy says so and keeps the key on the screen', async () => {
  const { user } = await openPage(server());
  await user.click(screen.getByRole('button', { name: 'Replace the key' }));
  await user.click(within(await screen.findByRole('dialog', { name: 'Replace the key' })).getByRole('button', { name: 'Replace the key' }));
  const shown = within(await screen.findByRole('dialog', { name: 'Key of the connection' }));
  Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: () => Promise.reject(new Error('refused')) } });
  await user.click(shown.getByRole('button', { name: 'Copy' }));
  await expectAlert('The browser did not allow the copy.');
  expect(shown.getByRole('textbox', { name: 'Key' })).toHaveValue(SHOWN_ONCE);
});

test('a key that somebody else replaced meanwhile is not replaced again', async () => {
  const api = server({ [`POST ${PURCHASING}/key`]: () => problem(409, 'version.conflict') });
  const { user } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Replace the key' }));
  const question = within(await screen.findByRole('dialog', { name: 'Replace the key' }));
  await user.click(question.getByRole('button', { name: 'Replace the key' }));
  await user.click(await question.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(api.sent(`POST ${PURCHASING}/key`)).toHaveLength(1);
});

test('closing asks first, names the effect and leaves a page to read', async () => {
  let connection = PURCHASING_LINK;
  const api = server({
    [`GET ${PURCHASING}`]: () => connection,
    [`POST ${PURCHASING}/revoke`]: () => {
      connection = { ...PURCHASING_LINK, status: 'Revoked', revokedAt: '2027-01-15T09:00:00Z', webhookAddress: null, webhookEvents: [], version: 4 };
      return connection;
    },
  });
  const { user } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Close the connection' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Close the connection' }));
  expect(question.getByText(/cannot be opened again/)).toBeInTheDocument();
  expect(api.sent(`POST ${PURCHASING}/revoke`)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Close the connection' }));

  expect(await screen.findByText('This connection is closed. Its entries stay here.')).toBeInTheDocument();
  expect(api.sent(`POST ${PURCHASING}/revoke`)).toEqual([{ version: PURCHASING_LINK.version }]);
  expect(screen.queryByRole('button', { name: 'Replace the key' })).toBeNull();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a connection whose time is over can still get a new key', async () => {
  await openPage(server(), `/integrations/${STORE_LINK.id}`, STORE_LINK.name);
  expect(screen.getByText('Time is over')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Replace the key' })).toBeInTheDocument();
});

test('a closed connection offers nothing to change', async () => {
  await openPage(server(), `/integrations/${CLOSED_LINK.id}`, CLOSED_LINK.name);
  expect(screen.queryByRole('button', { name: 'Close the connection' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Replace the key' })).toBeNull();
});

test.each([[403, 'auth.forbidden', 'You are not allowed to do this.'], [404, 'not_found', 'This item does not exist any more.']])(
  'the answer %s stands in words', async (status, code, text) => {
    await openApp(PAGE, server({ [`GET ${PURCHASING}`]: () => problem(status, code) }));
    await expectAlert(text);
  },
);
