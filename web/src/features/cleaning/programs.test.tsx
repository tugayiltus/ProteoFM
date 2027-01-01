// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { CLEANING_PROGRAMS, CLEANING_TREE, HALL, MORNING_CLEANING, onCleaning, WAITING_CLEANING } from '../../../test/cleaning';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, FLOOR, OTHER_SITE, SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PROCEDURES, PUMP_ROUND } from '../../../test/procedures';
import { listOf } from '../../../test/queries';
import { TEAMS } from '../../../test/teams';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const CREATE = `POST ${CLEANING_PROGRAMS}`;
const CHANGE = `PUT ${CLEANING_PROGRAMS}/${MORNING_CLEANING.id}`;
const START = `POST ${CLEANING_PROGRAMS}/${MORNING_CLEANING.id}/rounds`;
const PAGE = `/cleaning/programs/${MORNING_CLEANING.id}`;
const { cleaning, program: { terms } } = MORNING_CLEANING;
const VIEWER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: (['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const)
  .map((permission) => ({ permission, facilityIds: null })) });

const server = (more: Record<string, Handler | Reply> = {}) => onCleaning(new FakeApi({
  'GET /me': PLANNER,
  [`GET ${ORG}/locations/tree`]: () => CLEANING_TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND], total: 1 }),
})).on(more);

type User = Awaited<ReturnType<typeof openApp>>['user'];
const places = () => within(screen.getByRole('list', { name: 'Places' }));

async function choose(user: User, field: HTMLElement, name: string) {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name, hidden: true }));
}

async function addPlace(user: User, place: string, person: string) {
  await user.click(screen.getByRole('button', { name: 'Add a place' }));
  const dialog = within(await screen.findByRole('dialog'));
  await choose(user, dialog.getByRole('button', { name: /^Location/ }), place);
  for (const [field, option] of [[/^Procedure/, 'PMP-1 Pump round'], [/^Cleaned by/, person]] as const) {
    await user.click(dialog.getByRole('combobox', { name: field }));
    await user.click(await screen.findByRole('option', { name: option, hidden: true }));
    await waitFor(() => expect(dialog.getByRole('button', { name: new RegExp(option) })).toHaveFocus());
  }

  await user.click(dialog.getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
}

test('a person who does not plan reads a program and is offered no change', async () => {
  await openApp(PAGE, server({
    'GET /me': VIEWER,
    [`GET ${CLEANING_PROGRAMS}/${MORNING_CLEANING.id}`]: () => (
      { ...MORNING_CLEANING, program: { ...MORNING_CLEANING.program, canChange: false, canStart: false } }
    ),
  }));
  const list = within(await screen.findByRole('list', { name: 'Places' }));
  expect(list.getAllByRole('listitem')).toHaveLength(3);
  expect(list.getByText('The key hangs at the reception.')).toBeInTheDocument();
  expect(screen.getByText('Floor cleaner, Glass cleaner')).toBeInTheDocument();
  expect(screen.getByText('Morning')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Start a round' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Change the program' })).not.toBeInTheDocument();
});

test('a round by hand starts once, also when the answer of the server is lost', async () => {
  let attempts = 0;
  const api = server({ [START]: () => {
    attempts += 1;
    if (attempts === 1) {
      throw new TypeError('Failed to fetch');
    }

    return { id: WAITING_CLEANING.id };
  } });
  const { user, address } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Start a round' });
  await user.click(button);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(button);
  await waitFor(() => expect(address()).toBe(`/cleaning/rounds/${WAITING_CLEANING.id}`));
  const keys = api.calls.filter(({ route }) => route === START).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys[0]).toBeTruthy();
  expect(keys).toEqual([keys[0], keys[0]]);
});

test('a new program needs its zone first and then a place, and keeps the order of the places', async () => {
  const api = server({ [CREATE]: () => MORNING_CLEANING });
  const { user, address } = await openApp(`/cleaning/programs/new?site=${SITE.id}`, api);
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), ' Laboratory cleaning ');
  await user.type(screen.getByRole('textbox', { name: /^Shift/ }), 'Morning');
  await user.type(screen.getByRole('textbox', { name: /^Products/ }), 'Floor cleaner{Enter}{Enter} Glass cleaner ');
  await user.type(screen.getByRole('textbox', { name: /^Equipment/ }), 'Mop');
  await user.type(screen.getByLabelText(/^First day/), '2027-01-31{Enter}');
  expect(screen.getByText('Choose the zone first.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Add a place' })).toHaveAttribute('aria-disabled', 'true');

  await choose(user, screen.getByRole('button', { name: /^Zone/ }), 'Laboratory');
  const save = screen.getByRole('button', { name: 'Save the program' });
  await user.click(save);
  expect(api.sent(CREATE)).toEqual([]);

  await addPlace(user, 'Laboratory › Entrance hall', ECE.name);
  await addPlace(user, 'Laboratory', CAN.name);
  expect(places().getAllByRole('listitem')).toHaveLength(2);
  await user.click(save);
  await waitFor(() => expect(address()).toBe(PAGE));
  const place = { assetId: null, procedureId: PUMP_ROUND.id, hint: null };
  expect(api.sent(CREATE)).toEqual([{
    facilityId: SITE.id,
    terms: expect.objectContaining({
      name: 'Laboratory cleaning', startsOn: '2027-01-31', timeZone: 'Europe/Istanbul', windowMinutes: 120, isActive: true,
      checkpoints: [{ ...place, locationId: HALL.id, assigneeId: ECE.id }, { ...place, locationId: BUILDING.id, assigneeId: CAN.id }],
    }) as unknown,
    cleaning,
  }]);
});

test('another site asks first, because it takes the zone and the places away', async () => {
  const { user } = await openApp(`/cleaning/programs/new?site=${SITE.id}`, server());
  const site = await screen.findByRole('button', { name: /^Site/ });
  await choose(user, screen.getByRole('button', { name: /^Zone/ }), 'Laboratory');
  await addPlace(user, 'Laboratory', CAN.name);

  await choose(user, site, OTHER_SITE.name);
  const question = within(await screen.findByRole('alertdialog', { name: 'Change the site' }));
  await user.click(question.getByRole('button', { name: 'Cancel' }));
  expect(site).toHaveTextContent(SITE.name);
  expect(places().getAllByRole('listitem')).toHaveLength(1);

  await choose(user, site, OTHER_SITE.name);
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Change the site' })).getByRole('button', { name: 'Change the site' }));
  await waitFor(() => expect(site).toHaveTextContent(OTHER_SITE.name));
  expect(screen.queryByRole('list', { name: 'Places' })).not.toBeInTheDocument();
  expect(screen.getByText('Choose the zone first.')).toBeInTheDocument();

  // Nothing is left that could be lost, so the way back asks nothing.
  await choose(user, site, SITE.name);
  await waitFor(() => expect(site).toHaveTextContent(SITE.name));
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
});

test('a site of samples is not offered, because real cleaning does not belong there', async () => {
  const { user } = await openApp('/cleaning/programs/new', server({
    [`GET ${ORG}/locations/tree`]: () => CLEANING_TREE.map((item) => (item.id === OTHER_SITE.id ? { ...item, isSample: true } : item)),
  }));
  const field = await screen.findByRole('button', { name: /^Site/ });
  await user.click(field);
  const names = (await listOf(field).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual([SITE.name]);
});

test('only free places inside the zone are offered', async () => {
  const [, ...rest] = terms.checkpoints;
  const { user } = await openApp(`${PAGE}/edit`, server({
    [`GET ${CLEANING_PROGRAMS}/${MORNING_CLEANING.id}`]: () => ({
      ...MORNING_CLEANING, program: { ...MORNING_CLEANING.program, terms: { ...terms, checkpoints: rest }, labels: MORNING_CLEANING.program.labels.slice(1) },
    }),
  }));
  await user.click(await screen.findByRole('button', { name: 'Add a place' }));
  const field = within(await screen.findByRole('dialog')).getByRole('button', { name: /^Location/ });
  await user.click(field);
  // The site is outside the zone, the cold room is not in use, and the two others are in the round already.
  const names = (await listOf(field).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual([BUILDING.name]);
});

test('another zone says which places do not belong to it', async () => {
  const { user } = await openApp(`${PAGE}/edit`, server());
  const zone = await screen.findByRole('button', { name: /^Zone/ });
  const wrong = 'Outside the zone. Choose another place or remove this one.';
  expect(screen.queryByText(wrong)).not.toBeInTheDocument();
  await choose(user, zone, 'Laboratory › Entrance hall');
  expect(await screen.findByText('2 places are outside this zone. Change them before you save.')).toBeInTheDocument();
  expect(places().getAllByText(wrong)).toHaveLength(2);

  await choose(user, zone, 'Laboratory');
  await waitFor(() => expect(screen.queryByText(wrong)).not.toBeInTheDocument());
});

test('a change sends the version, and a removed place leaves the others in their order', async () => {
  const api = server({ [CHANGE]: () => MORNING_CLEANING });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Places' });
  await user.click(screen.getByRole('button', { name: /^Remove place 1: / }));
  expect(screen.getByRole('button', { name: 'Add a place' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(CHANGE)).toEqual([{ version: 3, terms: { ...terms, checkpoints: terms.checkpoints.slice(1) }, cleaning }]);
});

test('what the server says about a place stands at that place until the list changes', async () => {
  const api = server({ [CHANGE]: () => problem(400, 'validation.failed', { errors: { 'checkpoints[1].procedureId': ['cleaning.no_photos'] } }) });
  const { user } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Places' });
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  const text = 'Procedure: Choose a procedure that asks for a photo before the work and one after it.';
  const fault = await places().findByText(text);
  expect(within(places().getAllByRole('listitem')[1] as HTMLElement).getByText(text)).toBe(fault);
  await user.click(screen.getByRole('button', { name: /^Remove place 1: / }));
  expect(places().queryByText(text)).not.toBeInTheDocument();
});

test('a place is changed in its dialog and stays where it is in the order', async () => {
  const api = server({ [CHANGE]: () => MORNING_CLEANING });
  const { user, address } = await openApp(`${PAGE}/edit`, api);
  await screen.findByRole('list', { name: 'Places' });
  await user.click(places().getByRole('button', { name: /^3\. / }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByRole('textbox', { name: /^Hint/ }), 'Take the stairs.');
  await user.click(dialog.getByRole('button', { name: 'Use this' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await user.click(screen.getByRole('button', { name: 'Save the program' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  const [first, second, third] = terms.checkpoints;
  expect(third?.locationId).toBe(FLOOR.id);
  expect(api.sent(CHANGE)).toEqual([
    { version: 3, terms: { ...terms, checkpoints: [first, second, { ...third, hint: 'Take the stairs.' }] }, cleaning },
  ]);
});
