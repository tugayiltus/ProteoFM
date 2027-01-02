// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { drag, listOf } from '../../../test/queries';
import { screenWith } from '../../../test/screens';
import { NIGHT, TEAMS } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { WORK_TYPES } from '../../../test/workCatalog';
import { CAN, ECE, JOB } from '../../../test/workOrders';
import {
  BOOKINGS, CAN_LOAD, CAPACITY, DISPATCH, ECE_LOAD, FILTER, LAMP, LIFT, NIGHT_BOOKING, OUTSIDE_ABSENCE, PLAN, POLICY, POOL,
  PREVIEW, PUMP_BOOKING, WEDNESDAY_LOAD, onWorkforce,
} from '../../../test/workforce';
import type { Permission } from '../../api/session';

/** Monday is 18 January 2027. */
const WEEK = '/work-schedule?day=2027-01-20';
const MOVE = `POST ${BOOKINGS}/${PUMP_BOOKING.id}/move`;
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });

const schedule = (more: Record<string, Handler | Reply> = {}) => onWorkforce(new FakeApi({
  'GET /me': may('ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: [], total: 0 }),
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
})).on(more);

const board = async (name = 'Days of the week') => within(await screen.findByRole('table', { name }));
/** The cell of a person on a day of the week. */
async function cellOf(day: RegExp, person: string) {
  const table = await board();
  const column = table.getAllByRole('columnheader').findIndex((header) => header.textContent === person);
  const row = table.getAllByRole('row').find((one) => day.test(within(one).queryAllByRole('cell')[0]?.textContent ?? ''));
  const cell = within(row ?? document.body).getAllByRole('cell')[column];
  if (!cell) {
    throw new Error(`No cell for ${person}`);
  }

  return cell;
}
const WEDNESDAY = /Jan 20/;
const THURSDAY = /Jan 21/;
const queryOf = (text: string | undefined) => Object.fromEntries(new URLSearchParams(text));

/** Opens the menu of a piece of work. On a board the work stands in the column of its person. */
async function choose(user: UserEvent, work: string, action: string) {
  const trigger = screen.getByRole('button', { name: `Actions for ${work}` });
  await user.click(trigger);
  // jsdom knows no popover, so the open menu still counts as hidden.
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
}

const linkOf = (cell: HTMLElement, name: string) => within(cell).getByRole('link', { name });
/** Where a drop is taken: the content of the cell. */
const zoneOf = (cell: HTMLElement) => within(cell).getAllByText(/Day|Night|No shift/)[0] ?? cell;

test('the week shows each person with shift, load, absence and work', async () => {
  const server = schedule();
  await openApp(WEEK, server);
  const wednesday = within(await cellOf(WEDNESDAY, CAN.name));
  expect(wednesday.getByText('45 min of 9 hr booked')).toBeInTheDocument();
  expect(wednesday.getByText('8 hr 15 min free')).toBeInTheDocument();
  expect(wednesday.getByRole('link', { name: 'Check the pump' })).toHaveAttribute('href', `/work-orders/${PUMP_BOOKING.work.id}`);
  const thursday = within(await cellOf(THURSDAY, CAN.name));
  // Work that the planner may not see still takes time, and a shift can hold too much.
  expect(thursday.getAllByText('Other work')).toHaveLength(2);
  expect(thursday.queryByRole('button')).toBeNull();
  expect(thursday.getByText('1 hr too much')).toBeInTheDocument();
  expect(within(await cellOf(/Jan 22/, CAN.name)).getByText(/^Away from/)).toBeInTheDocument();
  expect(queryOf(server.asked(`GET ${CAPACITY}`)[0])).toMatchObject({ facilityId: SITE.id, from: '2027-01-18', days: '7' });
});

test('an absence that an outside system sent says so on its day', async () => {
  const items = [{ ...CAN_LOAD, absences: [...CAN_LOAD.absences, OUTSIDE_ABSENCE] }];
  await openApp(WEEK, schedule({
    [`GET ${CAPACITY}`]: () => ({ timeZone: 'Europe/Istanbul', from: '2027-01-18', days: 7, items, total: 1 }),
  }));
  expect(within(await cellOf(THURSDAY, CAN.name)).getByText(/^Away from Jan 21, 2027, 8:00 AM to .*, by an outside system$/)).toBeInTheDocument();
  expect(within(await cellOf(/Jan 22/, CAN.name)).getByText(/^Away from/)).not.toHaveTextContent('outside system');
});

test('work after midnight stands in the night shift of the day before', async () => {
  await openApp(WEEK, schedule());
  expect(linkOf(await cellOf(WEDNESDAY, ECE.name), 'Check the doors')).toBeInTheDocument();
  expect(within(await cellOf(THURSDAY, ECE.name)).queryByRole('link')).toBeNull();
});

test('the day is a timeline that follows a night shift past midnight', async () => {
  await openApp(`${WEEK}&view=day`, schedule());
  const table = await board('Hours of the day');
  const hours = table.getAllByRole('row').slice(2).map((row) => within(row).getAllByRole('cell')[0]?.textContent);
  expect([hours[0], hours.at(-1)]).toEqual(['08:00', '05:00']);
  expect(table.getByText('Check the doors goes on')).toBeInTheDocument();
  expect(table.getByRole('link', { name: 'Check the pump' })).toBeInTheDocument();
});

test('the month shows the load of a day and leads to it', async () => {
  const app = await openApp(`${WEEK}&view=month`, schedule());
  const table = await board('Days of the month');
  expect(table.getByText('1 hr 45 min of 17 hr booked')).toBeInTheDocument();
  await app.user.click(table.getByRole('link', { name: 'Jan 20' }));
  await board('Hours of the day');
  expect(app.address()).toContain('view=day');
});

test('the week and the month begin on the first day of the profile', async () => {
  const preferences = { [`GET /orgs/${NORTH.id}/user-preferences`]: () => ({ dateFormat: 'Language', weekStart: 'Sunday' }) };
  await openApp(`${WEEK}&view=month`, schedule(preferences));
  expect(await screen.findByRole('link', { name: 'Dec 27' })).toBeInTheDocument();
  expect((await board('Days of the month')).getAllByRole('columnheader')[0]).toHaveTextContent('Sunday');
});

test('planned and worked time stand beside each other, and words tell them apart', async () => {
  await openApp(WEEK, schedule());
  const wednesday = within(await cellOf(WEDNESDAY, CAN.name));
  expect(wednesday.getByRole('link', { name: 'Check the pump' })).toBeInTheDocument();
  expect(wednesday.getByRole('link', { name: JOB.title })).toHaveAttribute('href', `/work-orders/${JOB.id}`);
  expect(wednesday.getByText('Planned')).toBeInTheDocument();
  expect(wednesday.getByText('Worked')).toBeInTheDocument();
  expect(wednesday.getByText('09:15 to 09:45')).toBeInTheDocument();
  const thursday = within(await cellOf(THURSDAY, CAN.name));
  expect(thursday.getByText('Since 08:30, still at work')).toBeInTheDocument();
});

test('the schedule of one person asks the server for that person only', async () => {
  const server = schedule();
  const app = await openApp(WEEK, server);
  await board();
  await app.user.click(screen.getByRole('button', { name: /^Person/ }));
  await app.user.click(await screen.findByRole('option', { name: ECE.name, hidden: true }));
  await waitFor(() => expect(app.address()).toContain(`person=${ECE.id}`));
  await waitFor(async () => expect((await board()).queryByRole('columnheader', { name: CAN.name })).not.toBeInTheDocument());
  expect((await board()).getByRole('columnheader', { name: ECE.name })).toBeInTheDocument();
  expect(queryOf(server.asked(`GET ${CAPACITY}`).at(-1))).toMatchObject({ memberId: ECE.id, from: '2027-01-18' });
});

test('people and states show the same work with the same filters', async () => {
  const server = schedule();
  const app = await openApp(`${WEEK}&team=${NIGHT.id}`, server);
  await board();
  await app.user.click(screen.getByRole('radio', { name: 'By state' }));
  const table = await board('Work by state');
  expect(table.getAllByRole('columnheader').map((header) => header.textContent)).toEqual(['Open', 'In progress']);
  expect(table.getByRole('link', { name: 'Check the pump' })).toBeInTheDocument();
  expect(table.getByText(CAN.name)).toBeInTheDocument();
  expect(app.address()).toContain(`team=${NIGHT.id}`);
  for (const query of [...server.asked(`GET ${CAPACITY}`), ...server.asked(`GET ${POOL}`)]) {
    expect(queryOf(query)).toMatchObject({ teamId: NIGHT.id });
  }
});

test('the open work shows what it needs and warns when nobody fits', async () => {
  await openApp(WEEK, schedule());
  await expectAlert('1 piece of work stays without a person.');
  const table = within(await screen.findByRole('table', { name: 'Open work' }));
  expect(table.getByText('Electrical work')).toBeInTheDocument();
  expect(table.getByText('Nobody who fits has enough free time in the next two weeks.')).toBeInTheDocument();
});

test('on a wide screen the open work stands beside the board in one column, except beside a month', async () => {
  screenWith('(min-width: 80rem)');
  const columns = async () => within(await screen.findByRole('table', { name: 'Open work' })).getAllByRole('columnheader').length;
  const app = await openApp(WEEK, schedule());
  expect(await columns()).toBe(1);
  await app.user.click(screen.getByRole('radio', { name: 'Month' }));
  await board('Days of the month');
  expect(await columns()).toBe(4);
});

test('the keyboard moves work to another person and date and shows the load before', async () => {
  const server = schedule({ [MOVE]: () => PUMP_BOOKING });
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the pump', 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  expect(await dialog.findByText('Before: 45 min of 9 hr')).toBeInTheDocument();
  expect(dialog.getByText('After: 0 min of 9 hr')).toBeInTheDocument();
  expect(dialog.getByText('Before: 1 hr of 8 hr')).toBeInTheDocument();
  expect(dialog.getByText('After: 1 hr 45 min of 8 hr')).toBeInTheDocument();
  expect(dialog.getByText('The state of the work stays as it is.')).toBeInTheDocument();
  const people = dialog.getByRole('button', { name: /^Person/ });
  await app.user.click(people);
  await app.user.click(await listOf(people).findByRole('option', { name: ECE.name, hidden: true }));
  await waitFor(() => expect(server.sent(`POST ${BOOKINGS}/preview`).at(-1)).toMatchObject({ membershipId: ECE.id }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  const [sent] = server.sent(MOVE) as { startsAt: string }[];
  // Only person and time go to the server, never a state.
  expect(sent).toEqual({ version: 7, membershipId: ECE.id, startsAt: sent?.startsAt, minutes: 45 });
  expect(Date.parse(sent?.startsAt ?? '')).toBe(Date.parse(PUMP_BOOKING.startsAt));
  expect(screen.getByText('Check the pump was moved.')).toBeInTheDocument();
});

test('work is not moved while its length is no number, and the length before it is not sent', async () => {
  const server = schedule({ [MOVE]: () => PUMP_BOOKING });
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the pump', 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.type(dialog.getByLabelText(/^Length/), 'many');
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(dialog.getByLabelText(/^Length/)).toBeInvalid());
  expect(server.sent(MOVE)).toEqual([]);
});

test('work is not moved while its start cannot be read, and the start before it is not sent', async () => {
  const server = schedule();
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the pump', 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Start/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await expectUnreadRefused();
  expect(server.sent(MOVE)).toEqual([]);
});

test('a start that has passed is told in words, before and after somebody saves', async () => {
  const passed = problem(400, 'validation.failed', { errors: { startsAt: ['not_supported'] } });
  const app = await openApp(WEEK, schedule({ [`POST ${BOOKINGS}/preview`]: passed, [MOVE]: passed }));
  await board();
  await choose(app.user, 'Check the pump', 'Move');
  const words = 'The work must end after now and begin within the next two years.';
  expect(await screen.findByText(words)).toBeInTheDocument();
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(dialog.getAllByText(words)).toHaveLength(2));
});

test('a refused time is told before anybody saves', async () => {
  const app = await openApp(WEEK, schedule({ [`POST ${BOOKINGS}/preview`]: { ...PREVIEW, refusal: 'schedule.overlap' } }));
  await board();
  await choose(app.user, 'Check the pump', 'Move');
  expect(await screen.findByText('The person already has other work at this time.')).toBeInTheDocument();
});

test('a dropped booking stands at its new place and goes back with the reason when the move fails', async () => {
  let answer: (reply: Reply) => void = () => undefined;
  const server = schedule({ [MOVE]: () => new Promise<Reply>((resolve) => { answer = resolve; }) });
  const app = await openApp(WEEK, server);
  const source = linkOf(await cellOf(WEDNESDAY, CAN.name), 'Check the pump');
  drag(source, zoneOf(await cellOf(WEDNESDAY, ECE.name)));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(server.sent(MOVE)).toHaveLength(1));
  // The dialog lies over the board, so the board is hidden from assistive technology for that time.
  const shownAt = (name: string) => screen.queryAllByRole('link', { name: 'Check the pump', hidden: true })
    .filter((link) => link.closest('td') !== null && columnOf(link) === name).length;
  expect([shownAt(CAN.name), shownAt(ECE.name)]).toEqual([0, 1]);

  answer(problem(409, 'schedule.overlap'));
  await expectAlert('The person already has other work at this time.');
  await waitFor(() => expect([shownAt(CAN.name), shownAt(ECE.name)]).toEqual([1, 0]));
  expect(screen.getByRole('dialog', { name: 'Move' })).toBeInTheDocument();
});

/** The person above a link of the board. */
function columnOf(link: HTMLElement) {
  const cell = link.closest('td');
  const index = [...cell?.parentElement?.children ?? []].indexOf(cell ?? link);
  return cell?.closest('table')?.querySelectorAll('th')[index]?.textContent;
}

test('after the change of another person the current row is shown', async () => {
  let isMoved = false;
  const server = schedule({
    [MOVE]: () => {
      isMoved = true;
      return problem(409, 'version.conflict');
    },
  });
  const answer = { ...PUMP_BOOKING, version: 8, startsAt: '2027-01-20T10:00:00Z', endsAt: '2027-01-20T10:45:00Z' };
  const app = await openApp(WEEK, server);
  await cellOf(WEDNESDAY, CAN.name);
  server.on({
    [`GET ${CAPACITY}`]: () => ({
      timeZone: 'Europe/Istanbul', from: '2027-01-18', days: 7, total: 1,
      items: [{ id: CAN.id, name: CAN.name, shifts: [], absences: [], bookings: [isMoved ? answer : PUMP_BOOKING], worked: [] }],
    }),
  });
  await choose(app.user, 'Check the pump', 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(server.sent(MOVE)).toHaveLength(1));
  await app.user.click(await dialog.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(await screen.findByText('13:00 to 13:45')).toBeInTheDocument();
});

test('a cancelled drop goes back', async () => {
  const server = schedule();
  const app = await openApp(WEEK, server);
  drag(linkOf(await cellOf(WEDNESDAY, CAN.name), 'Check the pump'), zoneOf(await cellOf(THURSDAY, CAN.name)));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Cancel' }));
  await waitFor(async () => expect(linkOf(await cellOf(WEDNESDAY, CAN.name), 'Check the pump')).toBeInTheDocument());
  expect(server.sent(MOVE)).toEqual([]);
});

/** In the night of 31 October 2027 the clocks of Berlin show the hour from 2:00 to 3:00 twice. */
const inRepeatedHour = (startsAt: string, endsAt: string) => schedule({
  [`GET ${CAPACITY}`]: {
    timeZone: 'Europe/Berlin', from: '2027-10-31', days: 1, total: 1,
    items: [{
      id: CAN.id, name: CAN.name, absences: [],
      shifts: [{ ...WEDNESDAY_LOAD, on: '2027-10-31', startsAt: '2027-10-30T22:00:00Z', endsAt: '2027-10-31T05:00:00Z', minutes: 420, leftMinutes: 375 }],
      bookings: [{ ...PUMP_BOOKING, shiftOn: '2027-10-31', startsAt, endsAt }], worked: [],
    }],
  },
  [MOVE]: () => PUMP_BOOKING,
});

test('a move that leaves the time alone sends the same instant, also in the hour that comes twice', async () => {
  const server = inRepeatedHour('2027-10-31T01:30:00Z', '2027-10-31T02:15:00Z');
  const app = await openApp('/work-schedule?day=2027-10-31&view=day', server);
  await board('Hours of the day');
  await choose(app.user, 'Check the pump', 'Move');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(server.sent(MOVE)).toHaveLength(1));
  expect(server.sent(MOVE)[0]).toMatchObject({ startsAt: '2027-10-31T01:30:00Z' });
});

test('a drop on an hour of the day takes the instant of that hour, also when it comes twice', async () => {
  const server = inRepeatedHour('2027-10-31T04:00:00Z', '2027-10-31T04:45:00Z');
  const app = await openApp('/work-schedule?day=2027-10-31&view=day', server);
  const table = await board('Hours of the day');
  const [, second] = table.getAllByRole('row').filter((row) => within(row).queryAllByRole('cell')[0]?.textContent === '02:00');
  drag(table.getByRole('link', { name: 'Check the pump' }), within(second ?? document.body).getByText('In the shift'));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await app.user.click(dialog.getByRole('button', { name: 'Move' }));
  await waitFor(() => expect(server.sent(MOVE)).toHaveLength(1));
  const [sent] = server.sent(MOVE) as { startsAt: string }[];
  expect(Date.parse(sent?.startsAt ?? '')).toBe(Date.parse('2027-10-31T01:00:00Z'));
});

test('open work that is dropped on a person starts with the shift', async () => {
  const server = schedule({ [`POST ${BOOKINGS}`]: () => PUMP_BOOKING });
  const app = await openApp(WEEK, server);
  const target = await cellOf(WEDNESDAY, ECE.name);
  drag(await screen.findByRole('link', { name: /Change the lamp/ }), zoneOf(target));
  const dialog = within(await screen.findByRole('dialog', { name: 'Plan' }));
  await app.user.click(dialog.getByRole('button', { name: 'Plan' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  const [sent] = server.sent(`POST ${BOOKINGS}`) as { startsAt: string }[];
  expect(sent).toEqual({ workOrderId: LAMP.work.id, workOrderVersion: 6, membershipId: ECE.id, startsAt: sent?.startsAt, minutes: 60 });
  expect(Date.parse(sent?.startsAt ?? '')).toBe(Date.parse('2027-01-20T19:00:00Z'));
});

test('a handover needs a reason and shows the earlier ones', async () => {
  const route = `POST ${BOOKINGS}/${PUMP_BOOKING.id}/handover`;
  const server = schedule({ [route]: () => PUMP_BOOKING });
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the pump', 'Hand over');
  const dialog = within(await screen.findByRole('dialog', { name: 'Hand over' }));
  expect(await dialog.findByText('The part comes at eight.')).toBeInTheDocument();
  expect(dialog.getByText(`${ECE.name} to ${CAN.name}`)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Hand over' }));
  expect(server.sent(route)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'My shift ends.');
  await app.user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'The key is in the office.');
  await app.user.click(dialog.getByRole('button', { name: 'Hand over' }));
  await waitFor(() => expect(server.sent(route)).toHaveLength(1));
  expect(server.sent(route)[0]).toMatchObject({
    version: 7, membershipId: CAN.id, minutes: 45, teamId: null, reason: 'My shift ends.', note: 'The key is in the office.',
  });
});

test('work is not handed over while its start cannot be read', async () => {
  const server = schedule();
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the pump', 'Hand over');
  const dialog = within(await screen.findByRole('dialog', { name: 'Hand over' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'My shift ends.');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Start/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Hand over' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${BOOKINGS}/${PUMP_BOOKING.id}/handover`)).toEqual([]);
});

test('work can be taken out of the schedule', async () => {
  const route = `POST ${BOOKINGS}/${NIGHT_BOOKING.id}/release`;
  let isReleased = false;
  const server = schedule({
    [route]: () => {
      isReleased = true;
      return undefined;
    },
    [`GET ${CAPACITY}`]: () => ({
      timeZone: 'Europe/Istanbul', from: '2027-01-18', days: 7, total: 2,
      items: [CAN_LOAD, isReleased ? { ...ECE_LOAD, bookings: [] } : ECE_LOAD],
    }),
  });
  const app = await openApp(WEEK, server);
  await board();
  await choose(app.user, 'Check the doors', 'Take out');
  await app.user.click(within(await screen.findByRole('dialog', { name: 'Take out' })).getByRole('button', { name: 'Take out' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 2 }]));
  expect(await screen.findByText('Check the doors is open again.')).toBeInTheDocument();
  // The button that opened the dialog is gone, so the keyboard goes on at the title.
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('proposals show person, load and reason, and each piece of work gets its own answer', async () => {
  const send = `POST ${DISPATCH}`;
  const server = schedule({
    [send]: () => [{ id: LAMP.work.id, isDone: true, code: null }, { id: FILTER.work.id, isDone: false, code: 'version.conflict' }],
  });
  const app = await openApp(WEEK, server);
  const table = within(await screen.findByRole('table', { name: 'Open work' }));
  for (const { work } of [LAMP, FILTER, LIFT]) {
    await app.user.click(await table.findByRole('checkbox', { name: `Choose ${work.title}` }));
  }

  await app.user.click(screen.getByRole('button', { name: 'Propose people (3)' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Proposals' }));
  expect(await dialog.findByText('Has the skills: Electrical work')).toBeInTheDocument();
  expect(dialog.getByText('After: 1 hr 45 min of 9 hr')).toBeInTheDocument();
  expect(dialog.getByText('Nobody who fits has enough free time in the next two weeks.')).toBeInTheDocument();
  // Nobody can choose work without a person.
  expect(dialog.getAllByRole('checkbox')).toHaveLength(2);
  expect(server.sent(send)).toEqual([]);
  await app.user.click(dialog.getByRole('button', { name: 'Assign (2)' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(server.sent(send)).toEqual([{
    facilityId: SITE.id, policyVersion: PLAN.policyVersion,
    items: PLAN.items.slice(0, 2).map(({ workOrderId, version, startsAt, minutes }) => ({ id: workOrderId, version, membershipId: CAN.id, startsAt, minutes })),
  }]);
  const refused = within(await screen.findByRole('list', { name: '1 record was not changed.' }));
  expect(refused.getByText(`${FILTER.work.number} ${FILTER.work.title}`)).toBeInTheDocument();
});

test('a site without the assignment help offers no proposals', async () => {
  await openApp(WEEK, schedule({ [`GET ${POLICY}`]: { facilityId: SITE.id, mode: 'Off', version: 1 } }));
  expect(await screen.findByText('The assignment help is off for this site.')).toBeInTheDocument();
  expect(screen.queryByRole('checkbox')).toBeNull();
  expect(screen.getByRole('link', { name: 'Change the assignment help' })).toHaveAttribute('href', `/workforce?site=${SITE.id}&tab=assignment`);
});
