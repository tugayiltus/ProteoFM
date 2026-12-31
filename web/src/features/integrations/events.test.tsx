// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  APPLIED_ENTRY, FAILED_ENTRY, INBOX, LATE_ENTRY, onIntegrations, OUTSIDE_NOTE, STORE_LINK,
} from '../../../test/integrations';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { rowOf } from '../../../test/queries';

const PAGE = '/integrations/events';
const FAILED = `${INBOX}/${FAILED_ENTRY.id}`;
const DISMISSED = { ...FAILED_ENTRY, state: 'Dismissed', version: 3 } as const;
const CONTENT = { kind: 'Order', key: FAILED_ENTRY.key, version: 4, facilityId: FAILED_ENTRY.facilityId } as const;

const server = (more: Record<string, Handler | Reply> = {}) => onIntegrations(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageIntegrations', facilityIds: null }] }),
})).on(more);

const openPage = async (api: FakeApi, path = PAGE) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: 'What came in' });
  return app;
};

const openEntry = async (api: FakeApi, name = FAILED_ENTRY.key) => {
  const app = await openPage(api);
  await app.user.click(await screen.findByRole('button', { name: `Show ${name}` }));
  const dialog = within(await screen.findByRole('dialog', { name: /^Entry from outside/ }));
  await dialog.findByRole('heading', { name: 'Content' });
  return { ...app, dialog };
};

test('each entry has its state in words, and an old one that came late says so', async () => {
  await openPage(server());
  expect((await rowOf(FAILED_ENTRY.key)).getByText('Failed')).toBeInTheDocument();
  expect((await rowOf(LATE_ENTRY.key)).getByText('Out of order')).toBeInTheDocument();
  expect((await rowOf(APPLIED_ENTRY.key)).getByText('Applied')).toBeInTheDocument();
  expect(screen.getByText(/it counts once and makes no new row/)).toBeInTheDocument();
});

test('the filters stand in the address and reach the server', async () => {
  const api = server();
  const { user, address } = await openPage(api);
  await rowOf(FAILED_ENTRY.key);
  await user.click(screen.getByRole('combobox', { name: 'State' }));
  await user.click(await screen.findByRole('option', { name: 'Failed', hidden: true }));
  await waitFor(() => expect(address()).toBe(`${PAGE}?state=Failed`));
  await waitFor(() => expect(screen.queryByText(LATE_ENTRY.key)).toBeNull());
  const asked = Object.fromEntries(new URLSearchParams(api.asked(`GET ${INBOX}`).at(-1)));
  expect(asked).toEqual({ state: 'Failed', page: '1', pageSize: '25' });
});

test('a filter in the address is shown, and a connection without entries says so', async () => {
  const api = server();
  await openPage(api, `${PAGE}?state=Failed&connection=${STORE_LINK.id}`);
  expect(await screen.findByRole('heading', { name: 'No entry matches these filters.' })).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: new RegExp(`${STORE_LINK.name} · ${STORE_LINK.sourceSystem}`) })).toBeInTheDocument();
  expect(new URLSearchParams(api.asked(`GET ${INBOX}`)[0]).get('connectorId')).toBe(STORE_LINK.id);
});

test('an invented state in the address asks for all entries', async () => {
  const api = server();
  await openPage(api, `${PAGE}?state=Broken`);
  await rowOf(FAILED_ENTRY.key);
  expect(new URLSearchParams(api.asked(`GET ${INBOX}`)[0]).has('state')).toBe(false);
});

test('a refusal of the server stands in words', async () => {
  await openPage(server({ [`GET ${INBOX}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a failed entry names the reason and the field', async () => {
  const { dialog } = await openEntry(server());
  expect(dialog.getByText(/This entry waits for a decision/)).toBeInTheDocument();
  expect(dialog.getByText('These fields did not fit:')).toBeInTheDocument();
  expect(dialog.getByText('lines[0].sku: Choose a value from the list.')).toBeInTheDocument();
});

test('what the outside system wrote stays text', async () => {
  const { dialog } = await openEntry(server());
  // The note holds a tag and an address.
  expect(screen.getByRole('dialog')).toHaveTextContent(OUTSIDE_NOTE);
  expect(dialog.queryByText('Read', { selector: 'b' })).toBeNull();
  expect(dialog.queryByRole('link')).toBeNull();
});

test('an entry is replayed with its version and shows its new state', async () => {
  let item: typeof FAILED_ENTRY = FAILED_ENTRY;
  const api = server({
    [`GET ${FAILED}`]: () => ({ item, content: CONTENT }),
    [`POST ${FAILED}/replay`]: () => (item = { ...FAILED_ENTRY, state: 'Applied', version: 3 }),
  });
  const { user, dialog } = await openEntry(api);
  await user.click(dialog.getByRole('button', { name: 'Replay' }));
  expect(await dialog.findByText('The decision was carried out.')).toBeInTheDocument();
  expect(await dialog.findByText(/This entry counted once/)).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Replay' })).toBeNull();
  expect(api.sent(`POST ${FAILED}/replay`)).toEqual([{ version: FAILED_ENTRY.version }]);
});

test('an entry that fails again says so and can be tried once more', async () => {
  const { user, dialog } = await openEntry(server({ [`POST ${FAILED}/replay`]: () => ({ ...FAILED_ENTRY, version: 3 }) }));
  await user.click(dialog.getByRole('button', { name: 'Replay' }));
  expect(await dialog.findByText('It was tried again and failed again.')).toBeInTheDocument();
  expect(dialog.getByRole('button', { name: 'Replay' })).toBeInTheDocument();
});

test('dismissing asks first', async () => {
  const api = server();
  const { user, dialog } = await openEntry(api);
  await user.click(dialog.getByRole('button', { name: 'Dismiss' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Dismiss' }));
  expect(question.getByText(/cannot be replayed any more/)).toBeInTheDocument();
  expect(api.sent(`POST ${FAILED}/dismiss`)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Dismiss' }));
  await waitFor(() => expect(api.sent(`POST ${FAILED}/dismiss`)).toEqual([{ version: FAILED_ENTRY.version }]));
});

test('an entry that somebody else settled shows its new state and is not decided again', async () => {
  let item: typeof FAILED_ENTRY = FAILED_ENTRY;
  const api = server({
    [`GET ${FAILED}`]: () => ({ item, content: CONTENT }),
    [`POST ${FAILED}/replay`]: () => {
      item = DISMISSED;
      return problem(409, 'integration.not_failed');
    },
  });
  const { user, dialog } = await openEntry(api);
  await user.click(dialog.getByRole('button', { name: 'Replay' }));
  await expectAlert('This entry is no longer in the queue of errors.');
  expect(await dialog.findByText(/A person dismissed this entry/)).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Replay' })).toBeNull();
  expect(api.sent(`POST ${FAILED}/replay`)).toHaveLength(1);
});

test('an applied order leads to its page here', async () => {
  const { dialog } = await openEntry(server(), APPLIED_ENTRY.key);
  expect(dialog.getByRole('link', { name: 'Open the order' })).toHaveAttribute('href', `/purchasing/orders/${String(APPLIED_ENTRY.purchaseOrderId)}`);
  expect(dialog.queryByRole('button', { name: 'Dismiss' })).toBeNull();
});

test('the sections lead to the other pages', async () => {
  await openPage(server());
  const sections = within(screen.getByRole('navigation', { name: 'Sections' }));
  expect(sections.getByRole('link', { name: 'Connections' })).toHaveAttribute('href', '/integrations');
  expect(sections.getByRole('link', { name: 'What went out' })).toHaveAttribute('href', '/integrations/deliveries');
});
