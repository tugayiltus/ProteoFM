// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  CLOSED_LINK, DIFFERENCES, onIntegrations, PURCHASING, PURCHASING_LINK, SHOWN_ONCE, STORE_LINK, TESTS,
} from '../../../test/integrations';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';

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
  expect(within(screen.getByRole('navigation', { name: 'Sections' })).getByRole('link', { name: 'Connections' })).toHaveAttribute('href', '/integrations');
  expect(screen.getByText('north-erp')).toBeInTheDocument();
  expect(await screen.findByText('Main site, West site')).toBeInTheDocument();
  expect(screen.getByText('Send catalogues and stock')).toBeInTheDocument();
  expect(screen.getByText(/never change afterwards/)).toBeInTheDocument();
});

test('places that cannot be read are an error beside the details', async () => {
  await openPage(server({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => problem(503, 'server.unavailable') }));
  expect(await screen.findByRole('button', { name: 'Try again' }, { timeout: 5_000 })).toBeInTheDocument();
  expect(screen.getByText('2 sites')).toBeInTheDocument();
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

test('the address for messages is text and not a link', async () => {
  await openPage(server());
  expect(screen.getByText('https://erp.north.test/messages')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: /erp\.north\.test/ })).toBeNull();
  expect(screen.getByText('An order was sent')).toBeInTheDocument();
});

test('a new address brings a new secret, which is shown once', async () => {
  const api = server({ [`GET ${PURCHASING}`]: { ...PURCHASING_LINK, webhookAddress: null, webhookEvents: [] } });
  const { user, address } = await openPage(api);
  expect(screen.getByText(/has no address for messages/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Send a test message' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Add an address' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add an address' }));
  // Without an address there is no old secret to replace.
  expect(dialog.queryByRole('checkbox', { name: 'Make a new secret' })).toBeNull();
  await user.type(dialog.getByRole('textbox', { name: /^Address/ }), 'https://new.north.test/in');
  await user.click(dialog.getByRole('checkbox', { name: 'An order was cancelled' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  const shown = within(await screen.findByRole('dialog', { name: 'Secret of the messages' }));
  expect(shown.getByRole('textbox', { name: 'Secret' })).toHaveValue(SHOWN_ONCE);
  expect(api.sent(`PUT ${PURCHASING}/webhook`)).toEqual([
    { version: PURCHASING_LINK.version, address: 'https://new.north.test/in', events: ['OrderCancelled'], newSecret: false },
  ]);
  await user.click(shown.getByRole('button', { name: 'I have stored it' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.queryByDisplayValue(SHOWN_ONCE)).toBeNull();
  expect(address()).toBe(PAGE);
});

test('other events keep the secret, and a new one is made only on purpose', async () => {
  const api = server();
  const { user } = await openPage(api);
  const change = async (choice: string) => {
    await user.click(screen.getByRole('button', { name: 'Change the messages' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Change the messages' }));
    await user.click(dialog.getByRole('checkbox', { name: choice }));
    await user.click(dialog.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Change the messages' })).toBeNull());
  };
  await change('An order was cancelled');
  expect(screen.queryByRole('dialog')).toBeNull();
  await change('Make a new secret');
  await screen.findByRole('dialog', { name: 'Secret of the messages' });
  const kept = { version: PURCHASING_LINK.version, address: PURCHASING_LINK.webhookAddress };
  expect(api.sent(`PUT ${PURCHASING}/webhook`)).toEqual([
    { ...kept, events: ['OrderSent', 'OrderCancelled'], newSecret: false }, { ...kept, events: ['OrderSent'], newSecret: true },
  ]);
});

test('an address that the operator did not approve is refused at its field', async () => {
  const api = server({ [`PUT ${PURCHASING}/webhook`]: () => problem(400, 'validation.failed', { errors: { address: ['destination_not_approved'] } }) });
  const { user } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Change the messages' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Change the messages' }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Address/ })).toBeInvalid());
});

test('stopping the messages asks first', async () => {
  const api = server();
  const { user } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Stop the messages' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Stop the messages' }));
  expect(question.getByText(/its secret are deleted/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Stop the messages' }));
  await waitFor(() => expect(api.sent(`PUT ${PURCHASING}/webhook`)).toEqual([
    { version: PURCHASING_LINK.version, address: null, events: [], newSecret: false },
  ]));
});

test('a test message goes into the queue', async () => {
  const api = server();
  const { user } = await openPage(api);
  await user.click(screen.getByRole('button', { name: 'Send a test message' }));
  expect(await screen.findByText(/The test message is in the queue/)).toBeInTheDocument();
  expect(api.sent(`POST ${TESTS}`)).toEqual([{ connectorId: PURCHASING_LINK.id }]);
});

test('fetching the records says what became of them in five numbers', async () => {
  const { user } = await openPage(server());
  await user.click(screen.getByRole('button', { name: 'Fetch now' }));
  expect(await screen.findByText('All records were read.')).toBeInTheDocument();
  for (const text of ['Applied', 'Came before, nothing changed', 'Came after a newer version, not applied', 'Failed, a decision is needed']) {
    expect(screen.getByText(text)).toBeInTheDocument();
  }
  expect(screen.getByText('Outside the rights or sites of this connection')).toBeInTheDocument();
  expect(screen.getByText('1,240')).toBeInTheDocument();
});

test('an outside system that stops answering is named in words', async () => {
  const { user } = await openPage(server({ [`POST ${PURCHASING}/sync`]: () => problem(503, 'integration.source_failed') }));
  await user.click(screen.getByRole('button', { name: 'Fetch now' }));
  await expectAlert('The other system stopped answering.');
  expect(screen.queryByText('All records were read.')).toBeNull();
});

test('the comparison names each difference and says that its list is cut', async () => {
  const api = server();
  const { user } = await openPage(api);
  await user.type(screen.getByRole('combobox', { name: /^Also what came since/ }), '2027-01-04{Enter}');
  await user.click(screen.getByRole('button', { name: 'Compare' }));

  expect((await rowOf('PO-1001')).getByText('It never came here')).toBeInTheDocument();
  expect((await rowOf('PO-1002')).getByText('Only an older version is here')).toBeInTheDocument();
  expect((await rowOf('PO-1003')).getByText('A newer version is here')).toBeInTheDocument();
  expect((await rowOf('PO-1004')).getByText('It came but was not applied')).toBeInTheDocument();
  expect((await rowOf('PO-1005')).getByText(/the outside system does not name it/)).toBeInTheDocument();
  expect(screen.getByText(/The list is cut/)).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${PURCHASING}/differences`)[0]))).toEqual({ kind: 'Order', since: '2027-01-04T00:00:00Z' });
});

test('two sides that agree say so', async () => {
  const { user } = await openPage(server({ [`GET ${PURCHASING}/differences`]: { ...DIFFERENCES, differences: [], isCut: false } }));
  await user.click(screen.getByRole('button', { name: 'Compare' }));
  expect(await screen.findByText('40 records of the outside system were compared. There is no difference.')).toBeInTheDocument();
  expect(screen.queryByText(/The list is cut/)).toBeNull();
});

test('a connection that sends nothing has nothing to fetch', async () => {
  await openPage(server({ [`GET ${PURCHASING}`]: { ...PURCHASING_LINK, scopes: ['ReadDatasets'] } }));
  expect(screen.queryByRole('button', { name: 'Fetch now' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Compare' })).toBeNull();
});
