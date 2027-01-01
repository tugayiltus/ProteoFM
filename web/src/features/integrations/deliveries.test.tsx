// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { DELIVERIES, FAILED_MESSAGE, onIntegrations, PURCHASING_LINK } from '../../../test/integrations';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { rowOf } from '../../../test/queries';

const PAGE = '/integrations/deliveries';
const FAILED = `${DELIVERIES}/${FAILED_MESSAGE.id}`;

const server = (more: Record<string, Handler | Reply> = {}) => onIntegrations(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageIntegrations', facilityIds: null }] }),
})).on(more);

const openPage = async (api: FakeApi, path = PAGE) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: 'What went out' });
  return app;
};

const openMessage = async (api: FakeApi, name: RegExp) => {
  const app = await openPage(api);
  await app.user.click(await screen.findByRole('button', { name }));
  const dialog = within(await screen.findByRole('dialog', { name: /^Message/ }));
  await dialog.findByRole('heading', { name: 'Content' });
  return { ...app, dialog };
};

test('a failed message says whether it is tried again by itself', async () => {
  await openPage(server());
  expect((await rowOf('An order was sent')).getByText(/not tried by itself any more/)).toBeInTheDocument();
  expect((await rowOf('An order was cancelled')).getByText(/^Tried again at/)).toBeInTheDocument();
  expect((await rowOf('Test message')).getByText('Waiting')).toBeInTheDocument();
});

test('the filters of the address reach the server', async () => {
  const api = server();
  await openPage(api, `${PAGE}?state=Sent&connection=${PURCHASING_LINK.id}`);
  expect(await screen.findByRole('heading', { name: 'No message matches these filters.' })).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${DELIVERIES}`)[0]))).toEqual({
    state: 'Sent', connectorId: PURCHASING_LINK.id, page: '1', pageSize: '25',
  });
});

test('a refusal of the server stands in words', async () => {
  await openPage(server({ [`GET ${DELIVERIES}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('the answer of the other system stays text', async () => {
  const { dialog } = await openMessage(server(), /^Show An order was sent/);
  expect(dialog.getByText('The other system did not accept the message. Answer code: 500')).toBeInTheDocument();
  expect(screen.getByRole('dialog')).toHaveTextContent('<h1>Broken</h1>');
  expect(dialog.queryByRole('heading', { name: 'Broken' })).toBeNull();
});

test('a system that was not reached is named in words', async () => {
  const { dialog } = await openMessage(server(), /^Show An order was cancelled/);
  expect(dialog.getByText('The other system could not be reached.')).toBeInTheDocument();
  expect(dialog.queryByRole('heading', { name: 'Answer of the other system' })).toBeNull();
});

test('a failed message is sent again with its version', async () => {
  const api = server();
  const { user, dialog } = await openMessage(api, /^Show An order was sent/);
  await user.click(dialog.getByRole('button', { name: 'Send again' }));
  expect(await dialog.findByText(/The message is in the queue again/)).toBeInTheDocument();
  await waitFor(() => expect(api.sent(`POST ${FAILED}/replay`)).toEqual([{ version: FAILED_MESSAGE.version }]));
});

test('a waiting message offers nothing to do', async () => {
  const { dialog } = await openMessage(server(), /^Show Test message/);
  expect(dialog.queryByRole('button', { name: 'Send again' })).toBeNull();
});
