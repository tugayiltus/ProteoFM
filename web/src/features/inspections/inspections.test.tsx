// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { FAILED, INSPECTIONS, inspectionServer, LATE, OPEN } from '../../../test/inspections';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${INSPECTIONS}`;
const CREATE = `POST ${INSPECTIONS}`;
const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: null },
] });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': PLANNER,
  ...procedureServer().routes,
  ...inspectionServer({ item: LATE, more: { canAnswer: false, canCancel: true } }).routes,
  [LIST]: () => ({ items: [OPEN, LATE, FAILED], total: 60 }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/assets`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  ...more,
});

test('the list shows work, state and result, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp('/inspections?page=2', api);
  const table = within(await screen.findByRole('table', { name: 'Inspections' }));
  expect(table.getByText('Late')).toBeInTheDocument();
  expect(table.getByText('Failed')).toBeInTheDocument();
  expect(table.getAllByRole('link', { name: 'Pump round' })[0]).toHaveAttribute('href', `/inspections/${OPEN.id}`);

  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(listOf(status).getByRole('option', { name: 'Late', hidden: true }));
  // Another filter begins with the first page.
  await waitFor(() => expect(address()).toBe('/inspections?status=Late'));
  await waitFor(() => expect(new URLSearchParams(api.asked(LIST).at(-1)).get('state')).toBe('Late'));
  const show = screen.getByRole('combobox', { name: /^Show/ });
  await user.click(show);
  await user.click(listOf(show).getByRole('option', { name: 'My inspections', hidden: true }));
  await waitFor(() => expect(new URLSearchParams(api.asked(LIST).at(-1)).get('mine')).toBe('true'));
});

test('the filters of the address reach the server, and a technician is offered a new inspection too', async () => {
  const api = server({ 'GET /me': TECHNICIAN });
  await openApp(`/inspections?show=mine&status=HandedIn&site=${SITE.id}`, api);
  expect(await screen.findByRole('table', { name: 'Inspections' })).toBeInTheDocument();
  const asked = new URLSearchParams(api.asked(LIST)[0]);
  expect([asked.get('mine'), asked.get('state'), asked.get('facilityId')]).toEqual(['true', 'HandedIn', SITE.id]);
  expect(screen.getByRole('link', { name: 'New inspection' })).toHaveAttribute('href', `/inspections/new?site=${SITE.id}`);
});

test('an inspection without a work order starts once, also when the answer of the server is lost', async () => {
  let attempts = 0;
  const api = server({ [CREATE]: () => {
    attempts += 1;
    if (attempts === 1) {
      throw new TypeError('Failed to fetch');
    }

    return inspectionServer({ item: LATE }).details();
  } });
  const { user, address } = await openApp(`/inspections/new?site=${SITE.id}`, api);
  const button = await screen.findByRole('button', { name: 'Create the inspection' });
  await user.click(button);
  expect((await screen.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(CREATE)).toEqual([]);

  await chooseEntry(user, screen.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Filled in by/ }), ECE.name);
  await user.click(button);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(button);
  await waitFor(() => expect(address()).toBe(`/inspections/${LATE.id}`));
  const calls = api.calls.filter(({ route }) => route === CREATE);
  expect(calls[1]?.body).toEqual({
    facilityId: SITE.id, locationId: null, assetId: null, procedure: { procedureId: PUMP_ROUND.id, number: 2 }, assigneeId: ECE.id, dueAt: null,
  });
  expect(calls[1]?.body).toEqual(calls[0]?.body);
  expect(calls[0]?.headers.get('Idempotency-Key')).toBeTruthy();
  expect(calls[1]?.headers.get('Idempotency-Key')).toBe(calls[0]?.headers.get('Idempotency-Key'));
});

test('a technician begins an inspection for themself, without the library and without naming a person', async () => {
  const api = server({ 'GET /me': TECHNICIAN, [CREATE]: () => inspectionServer({ item: LATE }).details() });
  const { user, address } = await openApp(`/inspections/new?site=${SITE.id}`, api);
  expect(await screen.findByText('You fill this inspection in yourself. It starts at once.')).toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: /^Filled in by/ })).not.toBeInTheDocument();
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  await user.click(screen.getByRole('button', { name: 'Create the inspection' }));
  await waitFor(() => expect(address()).toBe(`/inspections/${LATE.id}`));
  expect(api.sent(CREATE)).toEqual([{
    facilityId: SITE.id, locationId: null, assetId: null, procedure: { procedureId: PUMP_ROUND.id, number: 2 }, dueAt: null,
  }]);
  expect(api.asked(`GET ${PROCEDURES}`)).toEqual([]);
});

test('an inspection is not created while its due time cannot be read', async () => {
  const api = server();
  const { user } = await openApp(`/inspections/new?site=${SITE.id}`, api);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Procedure/ }), 'PMP-1 Pump round');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Filled in by/ }), ECE.name);
  await enterNoTime(user, screen.getByRole('textbox', { name: /^Due/ }));
  await user.click(screen.getByRole('button', { name: 'Create the inspection' }));
  await expectUnreadRefused();
  expect(api.sent(CREATE)).toEqual([]);
});

test('a field without any record says so, instead of staying silent when it is opened', async () => {
  const { user } = await openApp('/inspections/new', server({ [`${LIST}/procedures`]: () => ({ items: [], total: 0 }) }));
  const field = await screen.findByRole('combobox', { name: /^Procedure/ });
  expect(screen.queryByText('There is nothing to choose from yet.')).not.toBeInTheDocument();
  await user.click(field);
  expect(await screen.findByText('There is nothing to choose from yet.')).toBeInTheDocument();
});

test('a row names the person and leads to the inspection', async () => {
  const api = server({ [LIST]: () => ({ items: [LATE], total: 1 }) });
  const { user, address } = await openApp('/inspections', api);
  const row = await rowOf('Pump round');
  expect(row.getByText(CAN.name)).toBeInTheDocument();
  await user.click(row.getByRole('link', { name: 'Pump round' }));
  await waitFor(() => expect(address()).toBe(`/inspections/${LATE.id}`));
});
