// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { ASSETS, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { INSPECTIONS } from '../../../test/inspections';
import { BUILDING, FLOOR, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PUMP_ROUND } from '../../../test/procedures';
import { rowOf } from '../../../test/queries';
import { inspectionRounds, MORNING, PROGRAMS, WAITING_ROUND } from '../../../test/rounds';
import { TEAMS } from '../../../test/teams';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const CREATE = `POST ${PROGRAMS}`;
const CHANGE = `PUT ${PROGRAMS}/${MORNING.id}`;
const START = `POST ${PROGRAMS}/${MORNING.id}/rounds`;
const PAGE = `/inspection-programs/${MORNING.id}`;
const VIEWER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: (['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders', 'ViewReports'] as const)
  .map((permission) => ({ permission, facilityIds: null })) });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': PLANNER,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  [`GET ${INSPECTIONS}/procedures`]: () => ({ items: [{ id: PUMP_ROUND.id, code: PUMP_ROUND.code, title: PUMP_ROUND.title, number: 2 }], total: 1 }),
  ...inspectionRounds(),
  ...more,
});

type User = Awaited<ReturnType<typeof openApp>>['user'];
const stops = () => within(screen.getByRole('list', { name: 'Checkpoints' }));

async function addStop(user: User, person: string) {
  await user.click(screen.getByRole('button', { name: 'Add a checkpoint' }));
  const dialog = within(await screen.findByRole('dialog'));
  // The list behind the dialog names the same entries, so each choice is looked for in the dialog.
  for (const [field, option] of [[/^Procedure/, 'PMP-1 Pump round'], [/^Filled in by/, person]] as const) {
    await user.click(dialog.getByRole('combobox', { name: field }));
    await user.click(await screen.findByRole('option', { name: option, hidden: true }));
    await waitFor(() => expect(dialog.getByRole('button', { name: new RegExp(option) })).toHaveFocus());
  }

  await user.click(dialog.getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
}

test('the list says how often a program comes and when next', async () => {
  await openApp('/inspection-programs', server());
  const row = await rowOf('Morning round');
  expect(row.getByRole('link', { name: 'Morning round' })).toHaveAttribute('href', PAGE);
  expect(row.getByText('Active')).toBeInTheDocument();
  expect(row.getByText('Jan 5, 2027, 9:00 AM')).toBeInTheDocument();
  expect((await rowOf('Night round')).getByText('Paused')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'New program' })).toBeInTheDocument();
});

test('a person who does not plan reads a program and is offered no change', async () => {
  const { user } = await openApp('/inspection-programs', server({
    'GET /me': VIEWER, [`GET ${PROGRAMS}/${MORNING.id}`]: () => ({ ...MORNING, canChange: false, canStart: false }),
  }));
  await user.click((await rowOf('Morning round')).getByRole('link', { name: 'Morning round' }));
  const list = within(await screen.findByRole('list', { name: 'Checkpoints' }));
  expect(list.getAllByRole('listitem')).toHaveLength(2);
  expect(list.getByText('The key hangs at the reception.')).toBeInTheDocument();
  for (const name of ['Start a round', 'Change the program']) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }

  expect(screen.queryByRole('link', { name: 'Weekly inspections', hidden: true })).not.toBeInTheDocument();
});

test('a round by hand starts once, also when the answer of the server is lost', async () => {
  let attempts = 0;
  const api = server({ [START]: () => {
    attempts += 1;
    if (attempts === 1) {
      throw new TypeError('Failed to fetch');
    }

    return { id: WAITING_ROUND.id };
  } });
  const { user, address } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Start a round' });
  await user.click(button);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(button);
  await waitFor(() => expect(address()).toBe(`/inspection-rounds/${WAITING_ROUND.id}`));
  const keys = api.calls.filter(({ route }) => route === START).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(keys).toEqual([keys[0], keys[0]]);
});

test('a new program needs a checkpoint, and keeps the order in which they were added', async () => {
  const api = server({ [CREATE]: () => MORNING });
  const { user, address } = await openApp(`/inspection-programs/new?site=${SITE.id}`, api);
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), ' Morning round ');
  await user.type(screen.getByLabelText(/^First day/), '2027-01-31{Enter}');
  const save = screen.getByRole('button', { name: 'Save the program' });
  await user.click(save);
  expect(api.sent(CREATE)).toEqual([]);

  await addStop(user, ECE.name);
  await addStop(user, CAN.name);
  expect(stops().getAllByRole('listitem')).toHaveLength(2);
  await user.click(save);
  await waitFor(() => expect(address()).toBe(PAGE));
  const stop = { locationId: null, assetId: null, procedureId: PUMP_ROUND.id, hint: null };
  expect(api.sent(CREATE)).toEqual([expect.objectContaining({
    facilityId: SITE.id,
    terms: expect.objectContaining({
      name: 'Morning round', startsOn: '2027-01-31', timeZone: 'Europe/Istanbul', windowMinutes: 120, isActive: true,
      checkpoints: [{ ...stop, assigneeId: ECE.id }, { ...stop, assigneeId: CAN.id }],
    }) as unknown,
  })]);
});

test('a change sends the version, and a removed checkpoint leaves the others in their order', async () => {
  const api = server({ [CHANGE]: () => MORNING });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Checkpoints' });
  await user.click(screen.getByRole('button', { name: /^Remove checkpoint 1: / }));
  expect(screen.getByRole('button', { name: 'Add a checkpoint' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(CHANGE)).toEqual([{ version: 3, terms: { ...MORNING.terms, checkpoints: [MORNING.terms.checkpoints[1]] } }]);
});

test('what the server says about a checkpoint stands at that checkpoint until the list changes', async () => {
  const api = server({ [CHANGE]: () => problem(400, 'validation.failed', { errors: { 'checkpoints[1].assigneeId': ['not_found'] } }) });
  const { user } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Checkpoints' });
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  const fault = await stops().findByText(/^Filled in by: /);
  expect(within(stops().getAllByRole('listitem')[1] as HTMLElement).getByText(/^Filled in by: /)).toBe(fault);
  await user.click(screen.getByRole('button', { name: /^Remove checkpoint 1: / }));
  expect(stops().queryByText(/^Filled in by: /)).not.toBeInTheDocument();
});

test('a checkpoint is changed in its dialog and stays in its place', async () => {
  const api = server({ [CHANGE]: () => MORNING });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Checkpoints' });
  await user.click(stops().getByRole('button', { name: /^2\. / }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByRole('textbox', { name: /^Hint/ }), 'Take the stairs.');
  await user.click(dialog.getByRole('button', { name: 'Use this' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  const [first, second] = MORNING.terms.checkpoints;
  expect(first?.locationId).toBe(BUILDING.id);
  expect(second?.locationId).toBe(FLOOR.id);
  expect(api.sent(CHANGE)).toEqual([{ version: 3, terms: { ...MORNING.terms, checkpoints: [first, { ...second, hint: 'Take the stairs.' }] } }]);
});
