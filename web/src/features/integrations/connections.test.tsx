// @vitest-environment jsdom
import { screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { ALL_CONNECTIONS, CLOSED_LINK, CONNECTIONS, PURCHASING_LINK, STORE_LINK } from '../../../test/integrations';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageIntegrations', facilityIds: null }, { permission: 'ViewLocations', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET ${CONNECTIONS}`]: () => ({ items: ALL_CONNECTIONS, total: ALL_CONNECTIONS.length }),
}).on(more);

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
  expect(screen.queryByRole('link', { name: 'Integrations' })).toBeNull();
});

test('a refusal of the server stands in words', async () => {
  await openApp('/integrations', server({ [`GET ${CONNECTIONS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});
