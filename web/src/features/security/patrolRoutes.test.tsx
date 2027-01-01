// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PROCEDURES, PUMP_ROUND } from '../../../test/procedures';
import { listOf, rowOf } from '../../../test/queries';
import { NIGHT_ROUTE, onSecurity, PATROL_ROUTES, WAITING_PATROL } from '../../../test/security';
import { TEAMS } from '../../../test/teams';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const PAGE = `/security/routes/${NIGHT_ROUTE.id}`;
const ONE = `${PATROL_ROUTES}/${NIGHT_ROUTE.id}`;
const CREATE = `POST ${PATROL_ROUTES}`;
const CHANGE = `PUT ${ONE}`;
const START = `POST ${ONE}/rounds`;
const { patrol, program: { terms } } = NIGHT_ROUTE;
const PLANNER = account({ permissions: (['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const)
  .map((permission) => ({ permission, facilityIds: null })) });

const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': PLANNER,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND], total: 1 }),
})).on(more);

test('the list shows the routes with their shift, and a new one starts at the chosen site', async () => {
  const api = server();
  await openApp(`/security/routes?site=${SITE.id}`, api);
  expect((await rowOf('Night patrol')).getByRole('link', { name: 'Night patrol' })).toHaveAttribute('href', PAGE);
  expect((await rowOf('Weekend patrol')).getByText(/Day/)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'New route' })).toHaveAttribute('href', `/security/routes/new?site=${SITE.id}`);
  expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${PATROL_ROUTES}`)[0]))).toMatchObject({ facilityId: SITE.id });
});

test('a person who does not plan reads a route and is offered no change', async () => {
  await openApp(PAGE, server({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    [`GET ${ONE}`]: () => ({ ...NIGHT_ROUTE, program: { ...NIGHT_ROUTE.program, canChange: false, canStart: false } }),
  }));
  const list = within(await screen.findByRole('list', { name: 'Points' }));
  expect(list.getAllByRole('listitem')).toHaveLength(3);
  expect(list.getByText('Check the back door.')).toBeInTheDocument();
  expect(screen.getByText('Night')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Start a patrol' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Change the route' })).not.toBeInTheDocument();
});

test('a patrol by hand starts once, also when the answer of the server is lost', async () => {
  let attempts = 0;
  const api = server({ [START]: () => {
    attempts += 1;
    if (attempts === 1) {
      throw new TypeError('Failed to fetch');
    }

    return { id: WAITING_PATROL.id };
  } });
  const { user, address } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Start a patrol' });
  await user.click(button);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(button);
  await waitFor(() => expect(address()).toBe(`/security/patrols/${WAITING_PATROL.id}`));
  const keys = api.calls.filter(({ route }) => route === START).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(keys).toEqual([keys[0], keys[0]]);
});

test('a new route needs its site first and then a point', async () => {
  const api = server({ [CREATE]: () => NIGHT_ROUTE });
  const { user, address } = await openApp('/security/routes/new', api);
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), ' Night patrol ');
  await user.type(screen.getByRole('textbox', { name: /^Shift/ }), ' Night ');
  await user.type(screen.getByLabelText(/^First day/), '2027-01-01{Enter}');
  expect(screen.getByRole('button', { name: 'Add a place' })).toHaveAttribute('aria-disabled', 'true');

  const site = screen.getByRole('button', { name: /^Site/ });
  await user.click(site);
  await user.click(await listOf(site).findByRole('option', { name: SITE.name, hidden: true }));
  const save = screen.getByRole('button', { name: 'Save the route' });
  await user.click(save);
  expect(api.sent(CREATE)).toEqual([]);

  await user.click(screen.getByRole('button', { name: 'Add a place' }));
  const dialog = within(await screen.findByRole('dialog'));
  const place = dialog.getByRole('button', { name: /^Location/ });
  await user.click(place);
  await user.click(await listOf(place).findByRole('option', { name: BUILDING.name, hidden: true }));
  for (const [field, option] of [[/^Procedure/, 'PMP-1 Pump round'], [/^Visited by/, CAN.name]] as const) {
    await user.click(dialog.getByRole('combobox', { name: field }));
    await user.click(await screen.findByRole('option', { name: option, hidden: true }));
    await waitFor(() => expect(dialog.getByRole('button', { name: new RegExp(option) })).toHaveFocus());
  }

  await user.click(dialog.getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await user.click(save);
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(CREATE)).toEqual([{
    facilityId: SITE.id,
    patrol: { shift: 'Night' },
    terms: expect.objectContaining({
      name: 'Night patrol', startsOn: '2027-01-01', windowMinutes: 60, timeZone: 'Europe/Istanbul',
      checkpoints: [{ locationId: BUILDING.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: null }],
    }) as unknown,
  }]);
});

test('a change sends the version, and a place can stand twice in a route', async () => {
  const api = server({ [CHANGE]: () => NIGHT_ROUTE });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  const list = within(await screen.findByRole('list', { name: 'Places' }));
  expect(list.getAllByRole('listitem')).toHaveLength(3);
  const shift = screen.getByRole('textbox', { name: /^Shift/ });
  await user.clear(shift);
  await user.type(shift, 'Late');
  await user.click(screen.getByRole('button', { name: 'Save the route' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(CHANGE)).toEqual([{ version: 3, terms, patrol: { ...patrol, shift: 'Late' } }]);
});

test('the current version is loaded only after a question, because it takes the changes away', async () => {
  const api = server({ [CHANGE]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(`${PAGE}/edit`, api);
  const shift = await screen.findByRole('textbox', { name: /^Shift/ });
  await user.clear(shift);
  await user.type(shift, 'Late');
  await user.click(screen.getByRole('button', { name: 'Save the route' }));
  const name = 'Load the current version';
  await user.click(await screen.findByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name: 'Cancel' }));
  expect(screen.getByRole('textbox', { name: /^Shift/ })).toHaveValue('Late');

  await user.click(screen.getByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Shift/ })).toHaveValue('Night'));
});

test.each([
  ['First day', { startsOn: '2027-01-02' }, '2027-01-02'],
  ['Time at the site', { localMinute: 1350 }, '10:30 PM'],
  ['Time for the patrol', { windowMinutes: 45 }, '45'],
] as const)('a route is not saved while "%s" cannot be read', async (name, corrected, text) => {
  const api = server({ [CHANGE]: () => NIGHT_ROUTE });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  const field = await screen.findByLabelText<HTMLInputElement>(new RegExp(`^${name}`));
  // The text takes the place of the old value at once, so the field is never empty.
  const write = async (entry: string) => {
    await user.type(field, entry, { initialSelectionStart: 0, initialSelectionEnd: field.value.length });
    await user.tab();
  };
  const save = () => user.click(screen.getByRole('button', { name: 'Save the route' }));
  await write('sometime');
  await save();
  await waitFor(() => expect(field).toBeInvalid());
  expect(api.sent(CHANGE)).toEqual([]);

  await write(text);
  await save();
  await waitFor(() => expect(address()).toBe(PAGE));
  // Only the corrected value was ever sent.
  expect(api.sent(CHANGE)).toEqual([{ version: 3, terms: { ...terms, ...corrected }, patrol }]);
});
