// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { ALL_CONNECTIONS, CLOSED_LINK, CONNECTIONS, INBOX, onIntegrations, PURCHASING_LINK, SHOWN_ONCE, STORE_LINK } from '../../../test/integrations';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';

const server = (more: Record<string, Handler | Reply> = {}) => onIntegrations(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageIntegrations', facilityIds: null }, { permission: 'ViewLocations', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

test('the connections say in words what each may do, where, and until when', async () => {
  await openApp('/integrations', server());

  const open = await rowOf(PURCHASING_LINK.name);
  expect(open.getByText('north-erp')).toBeInTheDocument();
  expect(await open.findByText('Main site, West site')).toBeInTheDocument();
  expect(open.getByText('Read data sets, Send orders, Send catalogues and stock')).toBeInTheDocument();
  expect(open.getByText('Open')).toBeInTheDocument();
  expect(open.getByText(/^Valid until Jul 4, 2027/)).toBeInTheDocument();
  const expired = await rowOf(STORE_LINK.name);
  expect(expired.getByText('Time is over')).toBeInTheDocument();
  expect(expired.getByText(/^Ended Jan 10, 2027/)).toBeInTheDocument();
  // A closed connection names the day of closing, although its key would have ended later.
  expect((await rowOf(CLOSED_LINK.name)).getByText(/^Closed Jan 8, 2027/)).toBeInTheDocument();
});

test('without the right to see places the sites are counted', async () => {
  await openApp('/integrations', server({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => problem(403, 'auth.forbidden') }));
  expect((await rowOf(PURCHASING_LINK.name)).getByText('2 sites')).toBeInTheDocument();
  expect(alertText()).toBe('');
});

test('places that cannot be read are an error, and the connections stay on the screen', async () => {
  let answer: Handler = () => problem(503, 'server.unavailable');
  const app = await openApp('/integrations', server({ [`GET /orgs/${NORTH.id}/locations/tree`]: (...call) => answer(...call) }));
  const retry = await screen.findByRole('button', { name: 'Try again' }, { timeout: 5_000 });
  expect((await rowOf(PURCHASING_LINK.name)).getByText('2 sites')).toBeInTheDocument();
  answer = () => TREE;
  await app.user.click(retry);
  expect(await (await rowOf(PURCHASING_LINK.name)).findByText('Main site, West site')).toBeInTheDocument();
});

test('an organization without a connection reads that', async () => {
  await openApp('/integrations', server({ [`GET ${CONNECTIONS}`]: { items: [], total: 0 } }));
  expect(await screen.findByRole('heading', { name: 'No system is connected yet.' })).toBeInTheDocument();
});

test('a list that cannot be read says so and can be asked for again', async () => {
  let answer: Handler = () => problem(503, 'unavailable');
  const app = await openApp('/integrations', server({ [`GET ${CONNECTIONS}`]: (...call) => answer(...call) }));
  const retry = await screen.findByRole('button', { name: 'Try again' }, { timeout: 5_000 });
  answer = () => ({ items: ALL_CONNECTIONS, total: ALL_CONNECTIONS.length });
  await app.user.click(retry);
  await rowOf(PURCHASING_LINK.name);
});

test('a person without the right does not see the page', async () => {
  const api = server({ 'GET /me': account({ permissions: [{ permission: 'ViewLocations', facilityIds: null }] }) });
  await openApp('/integrations', api);
  expect(await screen.findByRole('heading', { level: 1, name: 'This page is not open to you' })).toBeInTheDocument();
  expect(api.asked(`GET ${CONNECTIONS}`)).toEqual([]);
  expect(screen.queryByRole('link', { name: 'Integrations', hidden: true })).toBeNull();
});

test('a refusal of the server stands in words', async () => {
  await openApp('/integrations', server({ [`GET ${CONNECTIONS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('the list says how many entries of a connection failed', async () => {
  const api = server();
  await openApp('/integrations', api);

  expect(await (await rowOf(PURCHASING_LINK.name)).findByRole('link', { name: '3 failed entries' })).toHaveAttribute(
    'href', `/integrations/events?state=Failed&connection=${PURCHASING_LINK.id}`,
  );
  expect(await (await rowOf(STORE_LINK.name)).findByText('None')).toBeInTheDocument();
  const asked = api.asked(`GET ${INBOX}`).map((query) => new URLSearchParams(query).get('state'));
  expect(new Set(asked)).toEqual(new Set(['Failed']));
});

const openDialog = async (api: FakeApi) => {
  const app = await openApp('/integrations', api);
  await rowOf(PURCHASING_LINK.name);
  await app.user.click(screen.getByRole('button', { name: 'New connection' }));
  return { ...app, dialog: within(await screen.findByRole('dialog', { name: 'New connection' })) };
};

const chooseSite = async (user: UserEvent, dialog: Pick<typeof screen, 'getByRole'>, name: string) => {
  const sites = dialog.getByRole('button', { name: /^Sites/ });
  await user.click(sites);
  await user.click(await listOf(sites).findByRole('option', { name, hidden: true }));
};

test('a new connection sends what was chosen and shows its key once', async () => {
  const api = server();
  const { user, dialog, address } = await openDialog(api);
  expect(dialog.getByText(/never change afterwards/)).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Purchasing of the west');
  await user.type(dialog.getByRole('textbox', { name: /^System/ }), 'west-erp');
  await user.click(dialog.getByRole('checkbox', { name: 'Send orders' }));
  await chooseSite(user, dialog, OTHER_SITE.name);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  const shown = within(await screen.findByRole('dialog', { name: 'Key of the connection' }));
  expect(api.sent(`POST ${CONNECTIONS}`)).toEqual([
    { name: 'Purchasing of the west', sourceSystem: 'west-erp', scopes: ['SendOrders'], facilityIds: [OTHER_SITE.id], validDays: 180 },
  ]);
  expect(shown.getByRole('textbox', { name: 'Key' })).toHaveValue(SHOWN_ONCE);
  expect(shown.getByText('It does not come back')).toBeInTheDocument();

  // Escape would lose the key, so only the button closes the dialog.
  await user.keyboard('{Escape}');
  expect(shown.getByRole('textbox', { name: 'Key' })).toHaveValue(SHOWN_ONCE);
  expect(address()).toBe('/integrations');
  await user.click(shown.getByRole('button', { name: 'I have stored it' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.queryByDisplayValue(SHOWN_ONCE)).toBeNull();
  expect(address()).toBe('/integrations');
  expect(JSON.stringify([{ ...localStorage }, { ...sessionStorage }, window.history.state, window.location.href])).not.toContain(SHOWN_ONCE);
});

test('a connection can book costs in a ledger and send when people are away', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  expect(dialog.getByText(/Costs with their cost centre leave for this system/)).toBeInTheDocument();
  expect(dialog.getByText(/Reasons and health data are refused/)).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Accounts and people');
  await user.type(dialog.getByRole('textbox', { name: /^System/ }), 'accounts-hr');
  await user.click(dialog.getByRole('checkbox', { name: 'Send availability and certificates' }));
  await user.click(dialog.getByRole('checkbox', { name: 'Book costs in a ledger' }));
  await chooseSite(user, dialog, SITE.name);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  await screen.findByRole('dialog', { name: 'Key of the connection' });
  const [sent] = api.sent(`POST ${CONNECTIONS}`) as [{ scopes: string[] }];
  expect(new Set(sent.scopes)).toEqual(new Set(['SendPeople', 'BookCosts']));
});

test('costs are opened only together with the data sets', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  const costs = dialog.getByRole('checkbox', { name: 'Read costs' });
  expect(costs).toHaveAttribute('aria-disabled', 'true');
  expect(dialog.getByText(/This opens prices and costs as well/)).toBeInTheDocument();

  await user.click(dialog.getByRole('checkbox', { name: 'Read data sets' }));
  await user.click(costs);
  expect(costs).toBeChecked();
  await user.click(dialog.getByRole('checkbox', { name: 'Read data sets' }));
  expect(costs).not.toBeChecked();
  expect(costs).toHaveAttribute('aria-disabled', 'true');
});

test('a connection can send the values of sensors, and the form says that it cannot steer a machine', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Building control');
  await user.type(dialog.getByRole('textbox', { name: /^System/ }), 'building-control');
  expect(dialog.getByText(/values of sensors and meters\. It cannot steer a machine\./)).toBeVisible();
  await user.click(dialog.getByRole('checkbox', { name: 'Send values of sensors' }));
  await chooseSite(user, dialog, OTHER_SITE.name);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  await waitFor(() => expect(api.sent(`POST ${CONNECTIONS}`)).toHaveLength(1));
  expect(api.sent(`POST ${CONNECTIONS}`)[0]).toMatchObject({ scopes: ['SendSamples'], sourceSystem: 'building-control' });
});

test('a connection can send the events of machines, and the form says that it cannot steer a machine', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Plant control');
  await user.type(dialog.getByRole('textbox', { name: /^System/ }), 'plant-control');
  expect(dialog.getByText(/faults, warnings and downtimes of machines\. It cannot steer a machine\./)).toBeVisible();
  await user.click(dialog.getByRole('checkbox', { name: 'Send events of machines' }));
  await chooseSite(user, dialog, OTHER_SITE.name);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  await waitFor(() => expect(api.sent(`POST ${CONNECTIONS}`)).toHaveLength(1));
  expect(api.sent(`POST ${CONNECTIONS}`)[0]).toMatchObject({ scopes: ['SendMachineEvents'], sourceSystem: 'plant-control' });
});

test('a connection without its choices is not sent', async () => {
  const api = server();
  const { user, dialog } = await openDialog(api);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Name/ })).toBeInvalid());
  expect(dialog.getByRole('textbox', { name: /^System/ })).toBeInvalid();
  expect(api.sent(`POST ${CONNECTIONS}`)).toEqual([]);
});

test('a system that is connected already is refused in words and the entries stay', async () => {
  const api = server({ [`POST ${CONNECTIONS}`]: () => problem(409, 'integration.source_taken') });
  const { user, dialog } = await openDialog(api);
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Second purchasing');
  await user.type(dialog.getByRole('textbox', { name: /^System/ }), PURCHASING_LINK.sourceSystem);
  await user.click(dialog.getByRole('checkbox', { name: 'Send orders' }));
  await chooseSite(user, dialog, SITE.name);
  await user.click(dialog.getByRole('button', { name: 'Open the connection' }));

  await expectAlert('This system already has an open connection. Close it first.');
  expect(dialog.getByRole('textbox', { name: /^Name/ })).toHaveValue('Second purchasing');
  expect(screen.queryByRole('dialog', { name: 'Key of the connection' })).toBeNull();
});
