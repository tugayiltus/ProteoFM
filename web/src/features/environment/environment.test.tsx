// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { NOISE, OBLIGATIONS, onEnvironment, OUTSIDE_PERIOD, WASTE_WATER } from '../../../test/environment';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';

const server = (more: Record<string, Handler | Reply> = {}, rights: Parameters<typeof account>[0] = {}) => onEnvironment(new FakeApi({
  'GET /me': account({
    permissions: (['ViewWorkOrders', 'ManageWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null })), ...rights,
  }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}), more);
const pageOf = ({ item }: typeof WASTE_WATER) => `/environment/obligations/${item.id}`;
const askedOf = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));

test('the list shows what is missing or outside, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/environment/obligations?site=${SITE.id}`, api);
  await screen.findByRole('table', { name: 'Environmental obligations' });
  const water = await rowOf(WASTE_WATER.item.name);
  expect(water.getByRole('link', { name: WASTE_WATER.item.name })).toHaveAttribute('href', pageOf(WASTE_WATER));
  expect(water.getByText('Water')).toBeInTheDocument();
  expect(water.getAllByText('1')).toHaveLength(2);
  // Without a person the team is named.
  expect((await rowOf(NOISE.item.name)).getByText('Night shift')).toBeInTheDocument();

  const medium = screen.getByRole('combobox', { name: /^Area/ });
  await user.click(medium);
  await user.click(await listOf(medium).findByRole('option', { name: 'Water', hidden: true }));
  await waitFor(() => expect(address()).toBe(`/environment/obligations?site=${SITE.id}&medium=Water`));
  await user.click(screen.getByRole('checkbox', { name: 'Only with missing records' }));
  await waitFor(() => expect(askedOf(api, `GET ${OBLIGATIONS}`)).toMatchObject({ facilityId: SITE.id, medium: 'Water', hasMissing: 'true' }));
  expect(address()).toBe(`/environment/obligations?site=${SITE.id}&medium=Water&missing=yes`);
});

test('without a filter the list asks for no filter, and an empty list says so', async () => {
  const api = server({ [`GET ${OBLIGATIONS}`]: () => ({ items: [], total: 0 }) });
  await openApp('/environment/obligations?medium=Soil', api);
  expect(await screen.findByRole('heading', { level: 2, name: 'No obligation matches.' })).toBeInTheDocument();
  // An area that does not exist is left out, because the server would refuse it.
  expect(askedOf(api, `GET ${OBLIGATIONS}`)).toEqual({ page: '1', pageSize: '25' });
});

test('one obligation shows its limits, its documents and the result of each period', async () => {
  await openApp(pageOf(WASTE_WATER), server());
  expect(await screen.findByRole('heading', { level: 1, name: WASTE_WATER.item.name })).toBeInTheDocument();
  expect(screen.getByText('Every month')).toBeInTheDocument();
  expect(screen.getByText('Pressure (bar)')).toBeInTheDocument();

  const limits = within(screen.getByRole('list', { name: 'Limits' }));
  expect(limits.getByText('In use')).toBeInTheDocument();
  expect(limits.getByText('Highest value: 6.5 bar')).toBeInTheDocument();
  expect(limits.getByText('Waits for approval')).toBeInTheDocument();
  expect(limits.getByText('Lowest value: 1 bar')).toBeInTheDocument();
  expect(screen.queryByText('There is no limit yet, so no result can be judged.')).not.toBeInTheDocument();

  const documents = within(screen.getByRole('list', { name: 'Documents' }));
  expect(documents.getByText('Has ended')).toBeInTheDocument();
  expect(documents.getByText('No end')).toBeInTheDocument();
  expect(documents.getByText('contract.pdf')).toBeInTheDocument();

  const periods = within(await screen.findByRole('table', { name: 'Periods' }));
  expect(periods.getByText('Record is missing')).toBeInTheDocument();
  expect(periods.getByText('Outside the limit of the organization')).toBeInTheDocument();
  expect(periods.getByText('7.25 bar')).toBeInTheDocument();
  expect(periods.getByText('Judged by limit 1')).toBeInTheDocument();
  expect(periods.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual([`/inspections/${OUTSIDE_PERIOD.inspectionId}`]);
  // A period without a record is never shown as a good one.
  expect(periods.queryByText('Within the limit of the organization')).not.toBeInTheDocument();
});

test('the periods are filtered by their result, and the choice stands in the address', async () => {
  const api = server();
  const { user, address } = await openApp(pageOf(WASTE_WATER), api);
  await screen.findByRole('table', { name: 'Periods' });
  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(await listOf(status).findByRole('option', { name: 'Record is missing', hidden: true }));
  await waitFor(() => expect(address()).toBe(`${pageOf(WASTE_WATER)}?status=Missing`));
  await waitFor(() => expect(askedOf(api, `GET ${OBLIGATIONS}/${WASTE_WATER.item.id}/periods`)).toMatchObject({ state: 'Missing' }));
});

test('an obligation without a limit says that nothing can be judged', async () => {
  await openApp(pageOf(NOISE), server());
  expect(await screen.findByText('There is no limit yet, so no result can be judged.')).toBeInTheDocument();
  expect(screen.getByText('There are no documents yet.')).toBeInTheDocument();
  expect(screen.getByText('Every 2 weeks')).toBeInTheDocument();
  expect(screen.getByText('The newest version of the form does not have this value any more.')).toBeInTheDocument();
  expect(await screen.findByRole('heading', { level: 2, name: 'There is nothing here yet.' })).toBeInTheDocument();
});
