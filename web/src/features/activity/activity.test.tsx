// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { ACTIVITIES } from '../../../test/reports';
import { PUMP_CHECK } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/activities`;
const READER = ['ViewLocations', 'ViewWorkOrders', 'ViewAssets', 'ViewMembers'] as const;

const may = (permissions: readonly ((typeof READER)[number] | 'CreateRequests')[]) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const activity = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': may(READER),
  [LIST]: () => ({ items: ACTIVITIES, total: ACTIVITIES.length }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  ...more,
});
const asked = (server: FakeApi) => Object.fromEntries(new URLSearchParams(server.asked(LIST).at(-1)));

test('each row says what happened, who did it and when at the site', async () => {
  await openApp('/activity', activity());
  const work = await rowOf(PUMP_CHECK.title);
  expect(work.getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(work.getByText(BORA.displayName)).toBeInTheDocument();
  expect(work.getByText(/Jan 4, 2027.*12:30\sAM/)).toBeInTheDocument();
  const asset = await rowOf(BOOSTER.name);
  expect(asset.getByRole('link', { name: BOOSTER.name })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  // The system has done this, so there is no name.
  expect(asset.getByText('–')).toBeInTheDocument();
});

test.each([
  ['work_order.commented', 'Comment written'],
  ['work_order.pdf_sent', 'PDF sent'],
  ['work_order.recurrence_set', 'Repetition set'],
  ['work_order.recurrence_stopped', 'Repetition stopped'],
  ['work_order.recurrence_ended', 'Repetition ended'],
  ['work_order.recurred', 'Made by a repetition'],
  ['work_order.procedure_changed', 'Procedure changed'],
  ['work_order.template_applied', 'Template applied'],
  ['work_order.planned', 'Made by a maintenance plan'],
  ['work_order.rescheduled', 'Target moved with the maintenance plan'],
  ['work_order.escalated', 'Escalated'],
  ['work_order.scheduled', 'Time booked'],
  ['work_order.booking_moved', 'Booking moved'],
  ['work_order.handed_over', 'Handed over to another shift'],
  ['work_order.unscheduled', 'Booking given back'],
  ['work_order.assigned_automatically', 'Assigned automatically'],
  ['work_order.call_taken', 'Call taken'],
  ['work_order.visit_planned', 'Visit planned'],
  ['work_order.visit_arrived', 'Arrived on site'],
  ['work_order.visit_finished', 'Visit finished'],
  ['work_order.visit_closed', 'Visit ended by somebody else'],
])('%s has a text of its own', async (action, text) => {
  await openApp('/activity', activity({ [LIST]: () => ({ items: ACTIVITIES.map((item) => ({ ...item, action })), total: ACTIVITIES.length }) }));
  expect((await rowOf(PUMP_CHECK.title)).getByText(text)).toBeInTheDocument();
});

test('the filters of the address go to the server', async () => {
  const server = activity();
  await openApp(`/activity?site=${SITE.id}&person=${BORA.id}&from=2027-01-03&to=2027-01-04&page=2`, server);
  await rowOf(PUMP_CHECK.title);
  expect(asked(server)).toEqual({
    facilityId: SITE.id, actorId: BORA.id, from: '2027-01-03', to: '2027-01-04', page: '2', pageSize: '25',
  });
  expect(screen.getByRole('button', { name: /Chosen person/ })).toBeInTheDocument();
});

test('a site and a person that the address invents are left out', async () => {
  const server = activity();
  await openApp('/activity?site=main&person=me', server);
  await rowOf(PUMP_CHECK.title);
  expect(asked(server)).toEqual({ page: '1', pageSize: '25' });
  expect(screen.queryByText('Chosen person')).not.toBeInTheDocument();
});

test('today filters the list, and pressing it again shows everything', async () => {
  const server = activity();
  const { address, user } = await openApp('/activity', server);
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Today' }));
  await waitFor(() => expect(address()).toBe('/activity?today=true'));
  await waitFor(() => expect(asked(server).today).toBe('true'));
  await user.click(screen.getByRole('button', { name: 'Today' }));
  await waitFor(() => expect(address()).toBe('/activity'));
});

test('a person is found by name', async () => {
  const server = activity();
  const { address, user } = await openApp('/activity', server);
  await rowOf(PUMP_CHECK.title);
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Person/ }), BORA.displayName);
  await waitFor(() => expect(address()).toBe(`/activity?person=${BORA.id}`));
  await waitFor(() => expect(asked(server).actorId).toBe(BORA.id));
});

test('whoever may not see the members gets no filter for people, also not a hidden one', async () => {
  const server = activity({ 'GET /me': may(['ViewWorkOrders']) });
  await openApp(`/activity?person=${BORA.id}`, server);
  await rowOf(PUMP_CHECK.title);
  expect(screen.queryByRole('combobox', { name: /^Person/ })).not.toBeInTheDocument();
  // With a choice the field is a button.
  expect(screen.queryByRole('button', { name: /Chosen person/ })).not.toBeInTheDocument();
  expect(asked(server)).not.toHaveProperty('actorId');
});

test('an empty list and a lost right are said', async () => {
  const { unmount } = await openApp('/activity', activity({ [LIST]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByText('Nothing matches these filters.')).toBeInTheDocument();
  unmount();
  await openApp('/activity', activity({ [LIST]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test.each([
  ['ViewWorkOrders', 1], ['ViewAssets', 1], ['CreateRequests', 0],
] as const)('with %s alone the profile menu has %i link to the activity', async (permission, links) => {
  await openApp('/menu', activity({ 'GET /me': may([permission]) }));
  // While the account loads, another element is the main part of the page.
  await screen.findByRole('heading', { level: 1, name: 'Menu' });
  const pages = screen.getByRole('main');
  expect(pages.querySelector('a[href="/profile"]')).not.toBeNull();
  expect(pages.querySelectorAll('a[href="/activity"]')).toHaveLength(links);
});
