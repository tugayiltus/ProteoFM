// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  CAN_ON_SITE, DAY, FIELD_DAY, HIDDEN_VISIT, MY_BEGUN_VISIT, MY_FINISHED_VISIT, MY_VISIT, onFieldService, VISITS,
} from '../../../test/fieldService';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { NIGHT, TEAMS } from '../../../test/teams';
import { CAN, ECE, PUMP_CHECK } from '../../../test/workOrders';
import { FILTER, LAMP, onWorkforce, OUTSIDE_ABSENCE, POOL } from '../../../test/workforce';
import type { Permission } from '../../api/session';

const ORG = `/orgs/${NORTH.id}`;
const ARRIVE = `POST ${VISITS}/${MY_VISIT.id}/arrive`;
const FINISH = `POST ${VISITS}/${MY_VISIT.id}/finish`;
const pageOf = ({ id }: { id: string }) => `/field-service/visits/${id}`;
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const field = (more: Record<string, Handler | Reply> = {}) => onFieldService(onWorkforce(new FakeApi({
  'GET /me': may('ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders'),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
}))).on(more);
const queryOf = (text: string | undefined) => Object.fromEntries(new URLSearchParams(text));

/** A visit that moves on with each step, like the one on the server. */
function moving(more: Record<string, Handler | Reply> = {}) {
  let visit = MY_VISIT;
  return field({
    'GET /me': may('ViewWorkOrders'),
    [`GET ${VISITS}/${MY_VISIT.id}`]: () => visit,
    [ARRIVE]: (body) => {
      const { position } = body as { position: object | null };
      visit = { ...MY_BEGUN_VISIT, keptPositions: position ? ['Arrive'] : [] };
      return visit;
    },
    [FINISH]: () => {
      visit = MY_FINISHED_VISIT;
      return visit;
    },
    ...more,
  });
}

const giveDevice = (getCurrentPosition: (found: (place: object) => void, failed: (error: { code: number }) => void) => void) => {
  const ask = vi.fn(getCurrentPosition);
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition: ask } });
  return ask;
};
afterEach(() => {
  Reflect.deleteProperty(navigator, 'geolocation');
});
const MEASURED_AT = '2027-01-20T06:04:30.000Z';
const found = (answer: (place: object) => void) => answer({
  coords: { latitude: 41.01, longitude: 28.97, accuracy: 8 }, timestamp: Date.parse(MEASURED_AT),
});
const DEVICE_PLACE = { latitude: 41.01, longitude: 28.97, accuracyMeters: 8, measuredAt: MEASURED_AT };
const wishBox = () => screen.findByRole('checkbox', { name: 'Send my place once with this step' });

test('a visit is recorded from arrival to end without the device being asked for a place', async () => {
  const ask = giveDevice(found);
  const server = moving();
  const { user } = await openApp(pageOf(MY_VISIT), server);
  expect(await wishBox()).not.toBeChecked();
  await user.click(screen.getByRole('button', { name: 'I have arrived' }));
  expect(await screen.findByText('Your arrival is saved.')).toBeInTheDocument();
  await user.type(await screen.findByRole('textbox', { name: 'Note on the visit' }), 'The seal is new.');
  await user.click(screen.getByRole('button', { name: 'Finish the visit' }));
  // The work itself still has to be handed in and reviewed.
  expect(await screen.findByText('The visit is finished. The work stays open until it is submitted and reviewed.')).toBeInTheDocument();
  expect(await screen.findByText('50 min')).toBeInTheDocument();
  expect(server.sent(ARRIVE)).toEqual([{ version: 3, position: null }]);
  expect(server.sent(FINISH)).toEqual([{ version: 4, note: 'The seal is new.', position: null }]);
  expect(ask).not.toHaveBeenCalled();
  // Nothing but the two steps was sent.
  expect(server.calls.filter(({ route }) => route.startsWith('POST')).map(({ route }) => route)).toEqual([ARRIVE, FINISH]);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a place goes with a step only after the box and the button', async () => {
  const ask = giveDevice(found);
  const server = moving();
  const { user } = await openApp(pageOf(MY_VISIT), server);
  await user.click(await wishBox());
  expect(ask).not.toHaveBeenCalled();
  await user.click(screen.getByRole('button', { name: 'I have arrived' }));
  expect(await screen.findByText('Kept from your arrival')).toBeInTheDocument();
  expect(ask).toHaveBeenCalledOnce();
  expect(server.sent(ARRIVE)).toEqual([{ version: 3, position: DEVICE_PLACE }]);
  // The next step starts without the wish.
  expect(await wishBox()).not.toBeChecked();
});

test.each([
  [1, 'Saved without your place: the browser may not use it.'],
  [2, 'Saved without your place: the device could not find it.'],
  [3, 'Saved without your place: the device took too long to find it.'],
])('a device that gives no place does not stop the step (%i)', async (code, text) => {
  giveDevice((_, failed) => failed({ code }));
  const server = moving();
  const { user } = await openApp(pageOf(MY_VISIT), server);
  await user.click(await wishBox());
  await user.click(screen.getByRole('button', { name: 'I have arrived' }));
  expect(await screen.findByText(text)).toBeInTheDocument();
  expect(screen.getByText('Your arrival is saved.')).toBeInTheDocument();
  expect(server.sent(ARRIVE)).toEqual([{ version: 3, position: null }]);
});

test('a place that the server did not keep is not called kept', async () => {
  giveDevice(found);
  const { user } = await openApp(pageOf(MY_VISIT), moving({ [ARRIVE]: () => MY_BEGUN_VISIT }));
  await user.click(await wishBox());
  await user.click(screen.getByRole('button', { name: 'I have arrived' }));
  expect(await screen.findByText('Your place was not kept, because the time of the measurement cannot be right.')).toBeInTheDocument();
});

test('a step before the day of the visit is refused in plain words', async () => {
  const { user } = await openApp(pageOf(MY_VISIT), moving({ [ARRIVE]: () => problem(409, 'visit.too_early') }));
  await user.click(await screen.findByRole('button', { name: 'I have arrived' }));
  await expectAlert('The day of this visit has not come yet.');
  expect(screen.getByRole('button', { name: 'I have arrived' })).toBeInTheDocument();
});

test('the message about an old visit goes away with the present one', async () => {
  const { user } = await openApp(pageOf(MY_VISIT), moving({ [ARRIVE]: () => problem(409, 'version.conflict') }));
  await user.click(await screen.findByRole('button', { name: 'I have arrived' }));
  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Load the current version' })).not.toBeInTheDocument());
  expect(screen.getByRole('button', { name: 'I have arrived' })).toBeInTheDocument();
});

test('a planner ends the visit of somebody else with a reason, and takes no step for them', async () => {
  const route = `POST ${VISITS}/${CAN_ON_SITE.id}/close`;
  const closed = { ...CAN_ON_SITE, state: 'Closed' as const, closing: 'ByPlanner' as const, closedAt: '2027-01-20T12:00:00Z', closedByName: 'Bora Kaya', closeReason: 'Can went home.' };
  let isClosed = false;
  const server = field({
    [`GET ${VISITS}/${CAN_ON_SITE.id}`]: () => (isClosed ? closed : CAN_ON_SITE),
    [route]: () => {
      isClosed = true;
      return closed;
    },
  });
  const { user } = await openApp(pageOf(CAN_ON_SITE), server);
  await user.click(await screen.findByRole('button', { name: 'End the visit' }));
  expect(screen.queryByRole('button', { name: 'Finish the visit' })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Your places' })).not.toBeInTheDocument();
  const dialog = within(await screen.findByRole('dialog', { name: 'End the visit' }));
  await user.click(dialog.getByRole('button', { name: 'End the visit' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(route)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can went home.');
  await user.click(dialog.getByRole('button', { name: 'End the visit' }));
  expect(await screen.findByText('Ended without a finish')).toBeInTheDocument();
  expect(server.sent(route)).toEqual([{ version: CAN_ON_SITE.version, reason: 'Can went home.' }]);
  expect(screen.getByText('Bora Kaya')).toBeInTheDocument();
  expect(screen.queryByText('Time on site')).not.toBeInTheDocument();
});

test('a visit whose work went out of sight says so and offers no step', async () => {
  await openApp(pageOf(HIDDEN_VISIT), field());
  expect(await screen.findByText('The visit ended because the person may not see the work any more.')).toBeInTheDocument();
  expect(screen.getByText('You cannot see this work any more. The visit stays in your list.')).toBeInTheDocument();
  expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
  expect(document.body).not.toHaveTextContent(PUMP_CHECK.title);
});

test('my visits are open or past, and work without place or map is listed', async () => {
  const server = field({ 'GET /me': may('ViewWorkOrders') });
  const app = await openApp('/field-service?tab=mine', server);
  expect(within(await screen.findByRole('list', { name: 'My visits' })).getByRole('link', { name: new RegExp(PUMP_CHECK.title) })).toBeInTheDocument();
  await app.user.click(screen.getByRole('radio', { name: 'Past' }));
  expect(await screen.findByText('Work that you cannot see')).toBeInTheDocument();
  expect(app.address()).toContain('view=Past');
  expect(queryOf(server.asked(`GET ${VISITS}/mine`).at(-1))).toMatchObject({ view: 'Past', page: '1' });
});

test('the day says when it was read and how old a place is, and works without a place and a map', async () => {
  const ask = giveDevice(found);
  const server = field();
  await openApp(`/field-service?tab=day&day=2027-01-20&site=${SITE.id}&team=${NIGHT.id}`, server);
  const people = within(await screen.findByRole('list', { name: 'People' }));
  expect(people.getByText(/^Last place given on arrival, .+ \(3 hr 5 min ago\)$/)).toBeInTheDocument();
  expect(people.getByText(/accurate to 12 m$/)).toBeInTheDocument();
  expect(people.getByText('No place was given')).toBeInTheDocument();
  expect(people.getByText(/^Working on "Check the pump" since /)).toBeInTheDocument();
  expect(people.getByText('No timer is running')).toBeInTheDocument();
  expect(screen.getByText(/^As of /)).toBeInTheDocument();
  // The fault has a place of its own, apart from the places of people.
  expect(within(screen.getByRole('list', { name: 'Visits' })).getByText('Point of the fault: 41.01224 / 28.97602')).toBeInTheDocument();
  expect(document.body).not.toHaveTextContent(/\blive\b/i);
  expect(ask).not.toHaveBeenCalled();
  const question = { facilityId: SITE.id, teamId: NIGHT.id };
  expect(queryOf(server.asked(`GET ${FIELD_DAY}`)[0])).toMatchObject({ ...question, on: '2027-01-20' });
  // Visits, people and open work have the same filter.
  expect(queryOf(server.asked(`GET ${POOL}`)[0])).toMatchObject(question);
});

test('an absence that an outside system sent says so in the day', async () => {
  const absences = [{ ...OUTSIDE_ABSENCE, startsAt: '2027-01-20T05:00:00Z', endsAt: '2027-01-20T14:00:00Z' }];
  const people = DAY.people.map((person) => (person.id === CAN.id ? { ...person, absences } : person));
  await openApp('/field-service?tab=day&day=2027-01-20', field({ [`GET ${FIELD_DAY}`]: () => ({ ...DAY, people }) }));
  const list = within(await screen.findByRole('list', { name: 'People' }));
  expect(list.getByText(/^Away from .*, by an outside system$/)).toBeInTheDocument();
});

test('a day without people and visits says so', async () => {
  await openApp('/field-service?tab=day&day=2027-01-20', field({ [`GET ${FIELD_DAY}`]: () => ({ ...DAY, people: [], visits: [], total: 0 }) }));
  expect(await screen.findByText('No visits on this day.')).toBeInTheDocument();
  expect(screen.getByText('No person who can do work here was found.')).toBeInTheDocument();
});

test('open work gets a person and a time with the keyboard only', async () => {
  const route = `POST ${VISITS}`;
  let isPlanned = false;
  const server = field({
    [`GET ${ORG}/work-orders/${LAMP.work.id}/visit-candidates`]: () => [
      { membershipId: ECE.id, name: ECE.name, earliestStart: '2027-01-20T19:00:00Z', bookedMinutes: 60, distanceKilometers: null, positionAgeMinutes: null },
    ],
    [`GET ${POOL}`]: () => (isPlanned ? { items: [FILTER], total: 1 } : { items: [LAMP, FILTER], total: 2 }),
    [route]: () => {
      isPlanned = true;
      return { ...CAN_ON_SITE, state: 'Planned' };
    },
  });
  const { user } = await openApp('/field-service?tab=day&day=2027-01-20', server);
  const press = async (button: HTMLElement) => {
    button.focus();
    await user.keyboard('{Enter}');
  };
  await press(await screen.findByRole('button', { name: `Plan a visit: ${LAMP.work.title}` }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Plan a visit' }));
  await press(await dialog.findByRole('button', { name: `Choose ${ECE.name}` }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Person/ })).toHaveTextContent(ECE.name));
  // The field stands below the list of people, so the choice leads there.
  expect(dialog.getByRole('button', { name: /^Person/ })).toHaveFocus();
  await press(dialog.getByRole('button', { name: 'Plan a visit' }));
  expect(await screen.findByText(`The visit for "${LAMP.work.title}" is planned.`)).toBeInTheDocument();
  expect(server.sent(route)).toMatchObject([{ workOrderId: LAMP.work.id, workOrderVersion: LAMP.work.version, membershipId: ECE.id, minutes: 60 }]);
  await waitFor(() => expect(screen.queryByRole('button', { name: `Plan a visit: ${LAMP.work.title}` })).not.toBeInTheDocument());
  expect(screen.getByRole('button', { name: `Plan a visit: ${FILTER.work.title}` })).toBeInTheDocument();
});

test('the way from the day into a visit and back keeps the filter', async () => {
  const app = await openApp(`/field-service?tab=day&day=2027-01-20&team=${NIGHT.id}`, field());
  const visits = within(await screen.findByRole('list', { name: 'Visits' }));
  expect(visits.getByText(CAN.name)).toBeInTheDocument();
  await app.user.click(visits.getByRole('link', { name: new RegExp(PUMP_CHECK.title) }));
  await app.user.click(await screen.findByRole('link', { name: 'Back to field service' }));
  await screen.findByRole('list', { name: 'Visits' });
  expect(queryOf(app.address().split('?')[1])).toEqual({ tab: 'day', day: '2027-01-20', team: NIGHT.id });
});
