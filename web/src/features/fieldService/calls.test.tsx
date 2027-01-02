// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CALLER_PHONE, CALLS, CANDIDATES, onFieldService, PUMP_CALL, VISITS } from '../../../test/fieldService';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { DEPARTMENTS, ELECTRIC, TEAMS } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';
import { CAN, ECE, PUMP_CHECK } from '../../../test/workOrders';
import { onWorkforce } from '../../../test/workforce';
import type { Permission } from '../../api/session';
import { saveFile } from '../../shell/saveFile';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

/** A type that comes with the product has no name of its own, only a text in each language. */
const INSPECTION_NAME = 'Inspection';
const ORG = `/orgs/${NORTH.id}`;
const CALL = `${CALLS}/${PUMP_CHECK.id}`;
const CALL_PAGE = `/field-service/calls/${PUMP_CHECK.id}`;
const PLANNER: Permission[] = ['ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders'];
const may = (permissions: Permission[], facilityIds: string[] | null = null) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) })
);
const callCentre = (more: Record<string, Handler | Reply> = {}) => onFieldService(onWorkforce(new FakeApi({
  'GET /me': may(PLANNER),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
}))).on(more);
const queryOf = (text: string | undefined) => Object.fromEntries(new URLSearchParams(text));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('the list tells a call from a request and names caller, opener and delay, but no telephone number', async () => {
  await openApp('/field-service', callCentre());
  const call = await rowOf(PUMP_CHECK.title);
  for (const text of ['Telephone', 'Gül Acar', 'Ada Yılmaz', 'F-114', ELECTRIC.name, 'High', 'Open', 'Late by 2 hr 10 min']) {
    expect(call.getByText(text)).toBeInTheDocument();
  }

  expect((await rowOf('Water on the floor')).getByText('Request in the portal')).toBeInTheDocument();
  expect(document.body).not.toHaveTextContent(CALLER_PHONE);
});

test('the way from the list into a call and back keeps the filters and the page', async () => {
  const list = `/field-service?source=Phone&priority=High&site=${SITE.id}&page=2`;
  const server = callCentre();
  const app = await openApp(list, server);
  await app.user.click(await screen.findByRole('link', { name: PUMP_CHECK.title }));
  await screen.findByRole('heading', { level: 1, name: PUMP_CHECK.title });
  await app.user.click(screen.getByRole('link', { name: 'Back to field service' }));
  await rowOf(PUMP_CHECK.title);
  const [path, query] = app.address().split('?');
  expect(path).toBe('/field-service');
  expect(queryOf(query)).toEqual({ source: 'Phone', priority: 'High', site: SITE.id, page: '2' });
  expect(queryOf(server.asked(`GET ${CALLS}`).at(-1))).toMatchObject({ source: 'Phone', priority: 'High', facilityId: SITE.id, page: '2' });
});

test('the filters that are needed less often are folded, and their button counts those that are set', async () => {
  const { user } = await openApp('/field-service?priority=High', callCentre());
  await rowOf(PUMP_CHECK.title);
  expect(screen.queryByRole('combobox', { name: /^Priority/ })).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'More filters (1)' }));
  expect(screen.getByRole('combobox', { name: /^Priority/ })).toHaveTextContent('High');
});

test('the filter can be cleared in one step', async () => {
  const app = await openApp(`/field-service?source=Phone&search=pump&site=${SITE.id}`, callCentre());
  await rowOf(PUMP_CHECK.title);
  await app.user.click(screen.getByRole('button', { name: 'Clear the filter' }));
  await waitFor(() => expect(app.address()).toMatch(/^\/field-service\??$/));
  expect(screen.queryByRole('button', { name: 'Clear the filter' })).not.toBeInTheDocument();
});

test('the call centre of one site is offered only its site', async () => {
  const { user } = await openApp('/field-service/calls/new', callCentre({ 'GET /me': may(PLANNER, [SITE.id]) }));
  await user.click(await screen.findByRole('button', { name: /^Site/ }));
  expect(await screen.findByRole('option', { name: SITE.name, hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: OTHER_SITE.name, hidden: true })).not.toBeInTheDocument();
});

test('the Excel file has the same question as the list', async () => {
  const route = `GET ${CALLS}/export`;
  const server = callCentre({
    [route]: () => new Response('content', { headers: { 'Content-Type': 'application/octet-stream', 'Content-Disposition': 'attachment; filename=calls.xlsx' } }),
  });
  const { user } = await openApp(`/field-service?source=Phone&site=${SITE.id}&page=2`, server);
  await rowOf(PUMP_CHECK.title);
  const menu = screen.getByRole('button', { name: 'More actions' });
  await user.click(menu);
  await user.click(await listOf(menu).findByRole('menuitem', { name: 'Export as Excel file', hidden: true }));
  expect(await screen.findByText('The file calls.xlsx was handed to the browser.')).toBeInTheDocument();
  expect(queryOf(server.asked(route)[0])).toEqual({ source: 'Phone', facilityId: SITE.id, format: 'Xlsx', language: 'en' });
});

test('whoever does not plan work sees only the own visits', async () => {
  const server = callCentre({ 'GET /me': may(['ViewWorkOrders']) });
  await openApp('/field-service?tab=calls', server);
  expect(await screen.findByRole('list', { name: 'My visits' })).toBeInTheDocument();
  expect(screen.queryByRole('tab')).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Take a call' })).not.toBeInTheDocument();
  expect(server.asked(`GET ${CALLS}`)).toEqual([]);
});

test('a call is taken with its caller, the way there and the work', async () => {
  const route = `POST ${CALLS}`;
  const server = callCentre({ [route]: () => PUMP_CALL });
  const app = await openApp(`/field-service/calls/new?site=${SITE.id}`, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Name of the caller/ }), ' Gül Acar ');
  await app.user.type(screen.getByRole('textbox', { name: /^Telephone number of the caller/ }), CALLER_PHONE);
  await app.user.type(screen.getByRole('textbox', { name: /^How to find the place/ }), 'Behind the canteen');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Check the pump');
  await app.user.type(screen.getByRole('textbox', { name: /^Description/ }), 'It is loud.');
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Work type/ }), INSPECTION_NAME);
  await app.user.click(screen.getByRole('button', { name: 'Take a call' }));
  await waitFor(() => expect(app.address()).toContain(CALL_PAGE));
  expect(server.sent(route)).toMatchObject([{
    channel: 'Phone', callerName: 'Gül Acar', callerPhone: CALLER_PHONE, departmentId: null, documentNumber: null, placeNote: 'Behind the canteen', point: null,
    work: { facilityId: SITE.id, title: 'Check the pump', description: 'It is loud.', workTypeId: INSPECTION.id },
  }]);
});

test('a call without a caller is not sent, and what the server refuses stands beside its field', async () => {
  const route = `POST ${CALLS}`;
  const server = callCentre({ [route]: () => problem(400, 'validation.failed', { errors: { callerPhone: ['phone_number'] } }) });
  const { user } = await openApp(`/field-service/calls/new?site=${SITE.id}`, server);
  const caller = await screen.findByRole('textbox', { name: /^Name of the caller/ });
  await user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Check the pump');
  await user.type(screen.getByRole('textbox', { name: /^Description/ }), 'It is loud.');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Work type/ }), INSPECTION_NAME);
  await user.click(screen.getByRole('button', { name: 'Take a call' }));
  await waitFor(() => expect(caller).toBeInvalid());
  expect(server.sent(route)).toEqual([]);

  await user.type(caller, 'Gül Acar');
  const phone = screen.getByRole('textbox', { name: /^Telephone number of the caller/ });
  await user.type(phone, '12');
  await user.click(screen.getByRole('button', { name: 'Take a call' }));
  await waitFor(() => expect(phone).toBeInvalid());
  expect(caller).toBeValid();
  expect(server.sent(route)).toHaveLength(1);
});

test('the opened call shows the telephone number, and says so when the person may not see it', async () => {
  const app = await openApp(CALL_PAGE, callCentre());
  expect(await screen.findByRole('link', { name: CALLER_PHONE })).toHaveAttribute('href', `tel:${CALLER_PHONE}`);
  expect(screen.getByText('41.01224 / 28.97602')).toBeInTheDocument();
  app.unmount();

  await openApp(CALL_PAGE, callCentre({ [`GET ${CALL}`]: () => ({ ...PUMP_CALL, call: { ...PUMP_CALL.call, callerPhone: null } }) }));
  expect(await screen.findByText('There is a number. You need the right to plan work to see it.')).toBeInTheDocument();
});

test('the work goes to somebody else only with a reason', async () => {
  const route = `POST ${CALL}/reassign`;
  const server = callCentre({ [route]: () => PUMP_CALL });
  const { user } = await openApp(CALL_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Give to somebody else' }));
  const dialog = await dialogOf('Give to somebody else');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await user.click(dialog.getByRole('button', { name: 'Give to somebody else' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(route)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can is ill.');
  await user.click(dialog.getByRole('button', { name: 'Give to somebody else' }));
  await expectClosed();
  expect(server.sent(route)).toMatchObject([{ version: PUMP_CHECK.version, assigneeId: ECE.id, reason: 'Can is ill.' }]);
});

test('work is paused with a reason, and paused work goes on without a new start', async () => {
  const [hold, goOn] = [`POST ${CALL}/hold`, `POST ${CALL}/continue`];
  let isPaused = false;
  const server = callCentre({
    [`GET ${CALL}`]: () => (isPaused ? { ...PUMP_CALL, work: { ...PUMP_CHECK, status: 'OnHold', version: 5 }, canHold: false, canContinue: true } : PUMP_CALL),
    [hold]: () => {
      isPaused = true;
      return PUMP_CALL;
    },
    [goOn]: () => {
      isPaused = false;
      return PUMP_CALL;
    },
  });
  const { user } = await openApp(CALL_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Pause the work' }));
  const dialog = await dialogOf('Pause the work');
  expect(dialog.getByText(/^A running timer of the technician stops\./)).toBeInTheDocument();
  await user.click(dialog.getByRole('combobox', { name: /^Reason/ }));
  await user.click(await screen.findByRole('option', { name: 'Waiting for parts', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Pause the work' }));
  await expectClosed();
  expect(server.sent(hold)).toEqual([{ version: 4, reason: 'Parts', note: null }]);

  await user.click(await screen.findByRole('button', { name: 'Continue the work' }));
  await waitFor(() => expect(server.sent(goOn)).toEqual([{ version: 5 }]));
  expect(await screen.findByRole('button', { name: 'Pause the work' })).toBeInTheDocument();
});

test('closed work is reopened with a reason, and nothing else is offered for it', async () => {
  const route = `POST ${ORG}/work-orders/${PUMP_CHECK.id}/reopen`;
  const closed = { ...PUMP_CHECK, status: 'Closed' as const, canReview: true, canCancel: false, canAssign: false };
  const server = callCentre({
    [`GET ${CALL}`]: () => ({ ...PUMP_CALL, work: closed, canHold: false }),
    [route]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Assigned', version: 5 }),
  });
  const { user } = await openApp(CALL_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Reopen the work' }));
  for (const name of ['Pause the work', 'Continue the work', 'Plan a visit']) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }

  const dialog = await dialogOf('Reopen the work');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It drips again.');
  await user.click(dialog.getByRole('button', { name: 'Reopen the work' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 4, reason: 'It drips again.' }]));
});

test('a visit is planned from the proposals, which say how old the place of a person is', async () => {
  const route = `POST ${VISITS}`;
  const server = callCentre({ [route]: () => problem(409, 'schedule.overlap') });
  const { user } = await openApp(CALL_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Plan a visit' }));
  const dialog = await dialogOf('Plan a visit');
  expect(await dialog.findByText('1.4 km from the last place given, 3 hr 5 min ago')).toBeInTheDocument();
  expect(dialog.getByText('Distance not known')).toBeInTheDocument();
  // Where the distance comes from and when. Only one of the two people ever gave a place.
  expect(dialog.getAllByText(/^Last place given/)).toHaveLength(1);
  expect(dialog.getByText('Last place given on arrival, Jan 20, 2027, 9:05 AM (3 hr 5 min ago)')).toBeInTheDocument();
  expect(dialog.getByText(/^Is somebody missing here/)).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: `Choose ${CAN.name}` }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Person/ })).toHaveTextContent(CAN.name));
  await user.click(dialog.getByRole('button', { name: 'Plan a visit' }));
  expect(await dialog.findByText('The person already has other work at this time.')).toBeInTheDocument();
  const [sent] = server.sent(route) as { startsAt: string }[];
  expect(sent).toMatchObject({ workOrderId: PUMP_CHECK.id, workOrderVersion: 4, membershipId: CAN.id, minutes: 45 });
  expect(Date.parse(sent?.startsAt ?? '')).toBe(Date.parse(CANDIDATES[0]?.earliestStart ?? ''));
});

test('a visit is not planned while its start cannot be read', async () => {
  const server = callCentre();
  const { user } = await openApp(CALL_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Plan a visit' }));
  const dialog = await dialogOf('Plan a visit');
  await user.click(await dialog.findByRole('button', { name: `Choose ${CAN.name}` }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Person/ })).toHaveTextContent(CAN.name));
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Start/ }));
  await user.click(dialog.getByRole('button', { name: 'Plan a visit' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${VISITS}`)).toEqual([]);
});
