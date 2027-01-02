// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, MANUAL } from '../../../test/files';
import { BUILDING, details, FLOOR, LOCATION_HISTORY, OTHER_SITE, ROOM, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { DRIP, PUMP_CHECK, workItem } from '../../../test/workOrders';
import type { Permission } from '../../api/session';

const ROOT = `/orgs/${NORTH.id}/locations`;
const BUILDING_ROUTE = `${ROOT}/${BUILDING.id}`;

function person(facilityIds: string[] | null, permissions: Permission[] = ['ViewLocations', 'ManageLocations']) {
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

function locations(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET ${ROOT}/tree`]: () => TREE,
    ...Object.fromEntries<Handler>(TREE.flatMap((item) => [
      [`GET ${ROOT}/${item.id}`, () => details(item)],
      [`GET ${ROOT}/${item.id}/deactivation-impact`, () => ({ activeLocations: 2, activeAssets: 1 })],
    ])),
    ...more,
  });
}

const at = (item: { id: string }) => `/locations/${item.id}`;
const inMenu = (name: string) => screen.findByRole('menuitem', { name, hidden: true });
/** The inputs of an existing place stay closed until somebody asks for them. */
const openInputs = async ({ user }: Pick<Awaited<ReturnType<typeof openApp>>, 'user'>) => (
  user.click(await screen.findByRole('button', { name: 'Edit' }))
);
const nameField = () => screen.findByRole('textbox', { name: /^Name/ });

test('the tree shows every location with its code, and the search keeps the way to a hit', async () => {
  const app = await openApp('/locations', locations());
  const tree = await screen.findByRole('table', { name: 'Locations' });
  expect(within(tree).getByRole('link', { name: /Main site/ })).toHaveAttribute('href', at(SITE));
  expect(within(tree).getByRole('link', { name: /West site/ })).toBeInTheDocument();
  expect(within(tree).getByRole('cell', { name: 'B1' })).toBeInTheDocument();
  expect(within(tree).queryByRole('link', { name: /Second floor/ })).toBeNull();

  await app.user.type(screen.getByRole('searchbox', { name: 'Search by name or code' }), 'r204');
  const found = await screen.findByRole('link', { name: /Cold room/ });
  expect(found).toHaveAttribute('href', at(ROOM));
  expect(screen.getByRole('link', { name: /Laboratory/ })).toBeInTheDocument();
  expect(screen.getByText('Inactive')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: /West site/ })).toBeNull();
  await waitFor(() => expect(app.address()).toBe('/locations?search=r204'));
  expect(screen.getByRole('searchbox')).toHaveFocus();
});

test('a search without a hit says so', async () => {
  await openApp('/locations?search=nothing', locations());
  expect(await screen.findByText('No location matches this search.')).toBeInTheDocument();
});

test('only a person with rights in the whole organization can add a site', async () => {
  const everywhere = await openApp('/locations', locations());
  expect(await screen.findByRole('link', { name: 'Add a site' })).toHaveAttribute('href', '/locations/new');
  everywhere.unmount();

  await openApp('/locations', locations({}, person([SITE.id])));
  await screen.findByRole('table', { name: 'Locations' });
  expect(screen.queryByRole('link', { name: 'Add a site' })).toBeNull();
});

test('the navigation shows the locations to a person who may see them in one site', async () => {
  const seeing = await openApp('/menu', locations({}, person([SITE.id], ['ViewLocations'])));
  expect((await screen.findAllByRole('link', { name: 'Locations' }))[0]).toHaveAttribute('href', '/locations');
  seeing.unmount();

  await openApp('/menu', new FakeApi({ 'GET /me': account() }));
  await screen.findAllByRole('link', { name: 'Profile' });
  expect(screen.queryByRole('link', { name: 'Locations' })).toBeNull();
});

test('a floor is added below a building', async () => {
  const server = locations({ [`POST ${ROOT}`]: () => details(FLOOR) });
  const app = await openApp(`/locations/new?parent=${BUILDING.id}`, server);
  await app.user.type(await nameField(), ' Second floor ');
  await app.user.type(screen.getByRole('textbox', { name: /^Code/ }), 'B1-2');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(app.address()).toBe(at(FLOOR)));
  expect(server.sent(`POST ${ROOT}`)).toEqual([
    { kind: 'Floor', parentId: BUILDING.id, code: 'B1-2', name: 'Second floor', timeZone: null },
  ]);
});

test('a code that is already in use is explained', async () => {
  const server = locations({ [`POST ${ROOT}`]: problem(409, 'location.code_taken') });
  const app = await openApp('/locations/new', server);
  await app.user.type(await nameField(), 'East site');
  await app.user.type(screen.getByRole('textbox', { name: /^Code/ }), 'MAIN');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('This code is already in use.');
  expect(server.sent(`POST ${ROOT}`)).toEqual([
    { kind: 'Facility', parentId: null, code: 'MAIN', name: 'East site', timeZone: NORTH.timeZone },
  ]);
});

test('a change is saved with the version that was read', async () => {
  const server = locations({ [`PUT ${BUILDING_ROUTE}`]: () => ({ ...details(BUILDING), name: 'Research', version: 2 }) });
  const app = await openApp(at(BUILDING), server);
  await openInputs(app);
  const name = await nameField();
  await app.user.clear(name);
  await app.user.type(name, 'Research');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(server.sent(`PUT ${BUILDING_ROUTE}`)).toEqual([
    { parentId: SITE.id, code: 'B1', name: 'Research', timeZone: null, version: 1 },
  ]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  await app.user.type(await nameField(), ' 2');
  expect(screen.queryByText('Your changes are saved.')).toBeNull();
});

test('a place shows its facts first, and its inputs close again after a question', async () => {
  const { user } = await openApp(at(SITE), locations());
  expect(await screen.findByText('Europe/Istanbul')).toBeVisible();
  expect(screen.getByText(SITE.code)).toBeVisible();
  expect(screen.queryByRole('textbox')).toBeNull();

  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Close without saving?' }));
  expect(screen.getByRole('textbox', { name: /^Name/, hidden: true })).toHaveValue(`${SITE.name} 2`);
  await user.click(question.getByRole('button', { name: 'Keep editing' }));
  expect(await nameField()).toHaveValue(`${SITE.name} 2`);

  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Close without saving' }));
  await waitFor(() => expect(screen.queryByRole('textbox')).toBeNull());
  await openInputs({ user });
  expect(await nameField()).toHaveValue(SITE.name);

  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('textbox')).toBeNull());
  await waitFor(() => expect(screen.getByRole('button', { name: 'Edit' })).toHaveFocus());
});

test('a location can only move to a place where it fits', async () => {
  const app = await openApp(at(FLOOR), locations());
  await openInputs(app);
  await app.user.click(await screen.findByRole('button', { name: /^Located in/ }));
  const choices = (await screen.findAllByRole('option', { hidden: true })).map((option) => option.textContent);
  expect(choices).toEqual(['Main site', 'Main site › Laboratory']);
});

test('a site in UTC shows its time zone, which the list of a browser may lack', async () => {
  const server = locations({ [`GET ${ROOT}/${SITE.id}`]: () => ({ ...details(SITE), timeZone: 'UTC' }) });
  const app = await openApp(at(SITE), server);
  await openInputs(app);
  const zone = await screen.findByRole('button', { name: /^Time zone/ });
  expect(zone).toHaveTextContent('UTC');
  await app.user.click(zone);
  const zones = (await screen.findAllByRole('option', { hidden: true })).map((option) => option.textContent);
  expect(zones.filter((name) => name === 'UTC')).toHaveLength(1);
  expect(zones).toContain('Europe/Istanbul');
});

test('leaving with unsaved changes asks first', async () => {
  const app = await openApp(at(BUILDING), locations());
  await openInputs(app);
  await app.user.type(await nameField(), ' 2');
  await app.user.click(screen.getByRole('link', { name: 'All locations' }));

  const question = await screen.findByRole('alertdialog', { name: 'Leave without saving?' });
  expect(app.address()).toBe(at(BUILDING));
  await app.user.click(within(question).getByRole('button', { name: 'Cancel' }));
  expect(await nameField()).toHaveValue('Laboratory 2');

  await app.user.click(screen.getByRole('link', { name: 'All locations' }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Leave' }));
  await waitFor(() => expect(app.address()).toBe('/locations'));
});

test('the effect of deactivating is shown before it happens', async () => {
  const server = locations({ [`POST ${BUILDING_ROUTE}/deactivate`]: () => ({ ...details(BUILDING), isActive: false, version: 2 }) });
  const app = await openApp(at(BUILDING), server);
  await app.user.click(await screen.findByRole('button', { name: 'Deactivate' }));
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('2 active locations below it are deactivated as well.');
  expect(question).toHaveTextContent('1 active asset stays in use there.');
  expect(server.sent(`POST ${BUILDING_ROUTE}/deactivate`)).toEqual([]);
  await app.user.click(within(question).getByRole('button', { name: 'Deactivate' }));
  await waitFor(() => expect(server.sent(`POST ${BUILDING_ROUTE}/deactivate`)).toEqual([{ version: 1 }]));
});

test('text that is not saved survives a new state and is saved with the new version', async () => {
  let building = details(BUILDING);
  const server = locations({
    [`GET ${BUILDING_ROUTE}`]: () => building,
    [`POST ${BUILDING_ROUTE}/deactivate`]: () => { building = { ...building, isActive: false, version: 2 }; return building; },
    [`PUT ${BUILDING_ROUTE}`]: () => building,
  });
  const { user } = await openApp(at(BUILDING), server);
  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  await user.click(screen.getByRole('button', { name: 'Deactivate' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Deactivate' }));
  await screen.findByRole('button', { name: 'Activate' });
  expect(await nameField()).toHaveValue('Laboratory 2');
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`PUT ${BUILDING_ROUTE}`)).toEqual([expect.objectContaining({ name: 'Laboratory 2', version: 2 })]));
});

test('a change by another person is not overwritten', async () => {
  let building = details(BUILDING);
  const server = locations({
    [`GET ${BUILDING_ROUTE}`]: () => building,
    [`POST ${BUILDING_ROUTE}/deactivate`]: problem(409, 'version.conflict'),
    [`PUT ${BUILDING_ROUTE}`]: problem(409, 'version.conflict'),
  });
  const { user } = await openApp(at(BUILDING), server);
  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  building = { ...building, name: 'Workshop', version: 2 };
  await user.click(screen.getByRole('button', { name: 'Deactivate' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Deactivate' }));
  await screen.findByRole('heading', { level: 1, name: 'Workshop' });
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`PUT ${BUILDING_ROUTE}`)).toEqual([expect.objectContaining({ name: 'Laboratory 2', version: 1 })]));
});

test('after a conflict the current version is loaded after a question, and can then be saved', async () => {
  let building = details(BUILDING);
  let tries = 0;
  const server = locations({
    [`GET ${BUILDING_ROUTE}`]: () => building,
    [`PUT ${BUILDING_ROUTE}`]: () => {
      tries += 1;
      return tries === 1 ? problem(409, 'version.conflict') : { ...building, name: 'Workshop 3', version: 3 };
    },
  });
  const { user } = await openApp(at(BUILDING), server);
  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  building = { ...building, name: 'Workshop', version: 2 };
  await user.click(screen.getByRole('button', { name: 'Save' }));

  const reload = async (answer: string) => {
    await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: answer }));
  };
  await reload('Cancel');
  expect(await nameField()).toHaveValue('Laboratory 2');
  await reload('Load the current version');
  await waitFor(async () => expect(await nameField()).toHaveValue('Workshop'));
  await user.type(await nameField(), ' 3');
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`PUT ${BUILDING_ROUTE}`)).toEqual([
    expect.objectContaining({ name: 'Laboratory 2', version: 1 }),
    expect.objectContaining({ name: 'Workshop 3', version: 2 }),
  ]));
});

test('an inactive location is activated again', async () => {
  const route = `POST ${ROOT}/${ROOM.id}/activate`;
  const server = locations({ [route]: problem(409, 'location.inactive') });
  const app = await openApp(at(ROOM), server);
  await app.user.click(await screen.findByRole('button', { name: 'Activate' }));
  await expectAlert('The location above is inactive. Activate it first.');
  expect(server.sent(route)).toEqual([{ version: 1 }]);
  expect(screen.queryByRole('link', { name: 'Add a location below' })).toBeNull();
});

test('a person who may only see locations gets no inputs', async () => {
  await openApp(at(BUILDING), locations({}, person([SITE.id], ['ViewLocations'])));
  expect(await screen.findByRole('link', { name: 'Main site' })).toHaveAttribute('href', at(SITE));
  expect(screen.queryByRole('textbox')).toBeNull();
  expect(screen.queryByRole('button', { name: /Edit|Save|Deactivate/ })).toBeNull();
});

test('rights in one site give no inputs in another', async () => {
  const who = account({
    permissions: [{ permission: 'ViewLocations', facilityIds: null }, { permission: 'ManageLocations', facilityIds: [SITE.id] }],
  });
  await openApp(at(OTHER_SITE), locations({}, who));
  await screen.findByRole('heading', { name: 'West site' });
  expect(screen.queryByRole('button', { name: 'Save' })).toBeNull();
});

test('an unknown location is explained', async () => {
  const missing = `${ROOT}/${NORTH.id}`;
  await openApp(`/locations/${NORTH.id}`, locations({ [`GET ${missing}`]: problem(404, 'not_found') }));
  await expectAlert('This item does not exist any more.');
});

const empty = () => ({ items: [], total: 0 });
const WORK = `GET ${BUILDING_ROUTE}/work`;
const ASSETS_HERE = `GET /orgs/${NORTH.id}/assets`;

test('the sections of a location show what is below it, its assets, its work and its history', async () => {
  const server = locations({
    [ASSETS_HERE]: () => ({ items: [itemOf(BOOSTER)], total: 1 }),
    [WORK]: () => ({ items: [workItem(server.asked(WORK).at(-1)?.includes('open=true') ? PUMP_CHECK : DRIP)], total: 1 }),
    [`GET ${BUILDING_ROUTE}/history`]: () => ({ items: LOCATION_HISTORY, total: 3 }),
  }, person(null, ['ViewLocations', 'ViewAssets']));
  const { user, address } = await openApp(at(BUILDING), server);
  const open = async (name: string) => user.click(await screen.findByRole('tab', { name }));

  await open('Locations below');
  const below = await screen.findByRole('table', { name: 'Locations below' });
  expect(within(below).getByRole('link', { name: FLOOR.name })).toHaveAttribute('href', at(FLOOR));
  expect(within(below).queryByRole('link', { name: ROOM.name })).toBeNull();

  await open('Assets here');
  expect(await screen.findByRole('link', { name: BOOSTER.name })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(server.asked(ASSETS_HERE)[0]).toContain(`locationId=${BUILDING.id}`);

  await open('Open work');
  expect(await screen.findByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  await open('Past work');
  expect(await screen.findByRole('link', { name: DRIP.title })).toBeInTheDocument();
  expect(server.asked(WORK).at(-1)).toContain('open=false');
  expect(screen.queryByRole('link', { name: PUMP_CHECK.title })).toBeNull();
  expect(address()).toBe(`${at(BUILDING)}?tab=pastWork`);

  await open('History');
  const history = await screen.findByRole('table', { name: 'History' });
  expect(within(history).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[0]?.textContent))
    .toEqual(['Label created', 'Details changed', 'Created']);
});

test.each([
  ['below', 'There is no location below this one.'],
  ['assets', 'There are no assets here.'],
  ['openWork', 'There is no open work here.'],
  ['pastWork', 'No work has ended here yet.'],
  ['files', 'No files yet'],
])('an empty section says so (%s)', async (tab, text) => {
  const route = `${ROOT}/${OTHER_SITE.id}`;
  await openApp(`${at(OTHER_SITE)}?tab=${tab}`, locations(
    { [ASSETS_HERE]: empty, [`GET ${route}/work`]: empty, [`GET ${route}/files`]: empty }, person(null, ['ViewLocations', 'ViewAssets']),
  ));
  expect(await screen.findByText(text)).toBeInTheDocument();
});

test.each([
  ['assets', ASSETS_HERE], ['openWork', WORK], ['files', `GET ${BUILDING_ROUTE}/files`], ['history', `GET ${BUILDING_ROUTE}/history`],
])('a section that cannot be read says so, and the others stay open (%s)', async (tab, route) => {
  await openApp(`${at(BUILDING)}?tab=${tab}`, locations({ [route]: problem(403, 'auth.forbidden') }, person(null, ['ViewLocations', 'ViewAssets'])));
  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('tab', { name: 'Details' })).toBeInTheDocument();
});

test('a person who may not see assets has no section for them', async () => {
  await openApp(`${at(BUILDING)}?tab=assets`, locations({}, person(null, ['ViewLocations'])));
  expect(await screen.findByRole('tab', { name: 'Details' })).toHaveAttribute('aria-selected', 'true');
  expect(screen.queryByRole('tab', { name: 'Assets here' })).toBeNull();
});

test('a file is added by a person who manages the location, and read by everybody else', async () => {
  let items: (typeof MANUAL)[] = [];
  const route = `POST ${BUILDING_ROUTE}/files`;
  const server = locations({
    [`GET ${BUILDING_ROUTE}/files`]: () => ({ items, total: items.length }),
    [route]: () => { items = [MANUAL]; return MANUAL; },
  });
  const { user, unmount } = await openApp(`${at(BUILDING)}?tab=files`, server);
  await screen.findByText('No files yet');
  await user.upload(screen.getByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('manual.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByRole('link', { name: /manual\.pdf/ })).toBeInTheDocument();
  expect(server.asked(route)).toEqual(['name=manual.pdf']);
  unmount();

  await openApp(`${at(BUILDING)}?tab=files`, locations(
    { [`GET ${BUILDING_ROUTE}/files`]: () => ({ items, total: 1 }) }, person(null, ['ViewLocations']),
  ));
  await screen.findByRole('link', { name: /manual\.pdf/ });
  expect(screen.queryByLabelText(/^Photo or document/)).toBeNull();
  expect(screen.queryByRole('button', { name: /^Delete/ })).toBeNull();
});

test('another section takes unsaved text away only after a question', async () => {
  const { user } = await openApp(at(BUILDING), locations());
  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  await user.click(screen.getByRole('tab', { name: 'Locations below' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).getByRole('button', { name: 'Cancel' }));
  expect(await nameField()).toHaveValue('Laboratory 2');
});

test('an active location leads to new work and its label, an inactive one only to its label', async () => {
  const planner = person(null, ['ViewLocations', 'CreateRequests', 'ManageWorkOrders']);
  const { unmount, user } = await openApp(at(BUILDING), locations({}, planner));
  expect(await screen.findByRole('link', { name: 'New work order' })).toHaveAttribute('href', `/work-orders/new?location=${BUILDING.id}`);
  await user.click(screen.getByRole('button', { name: `Actions for ${BUILDING.name}` }));
  expect(await inMenu('Report a problem')).toHaveAttribute('href', `/portal/requests/new?location=${BUILDING.id}`);
  expect(await inMenu('Label')).toHaveAttribute('href', `${at(BUILDING)}/label`);
  unmount();

  const closed = await openApp(at(ROOM), locations({}, planner));
  expect(await screen.findByText(/^This location is inactive/)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'New work order' })).toBeNull();
  await closed.user.click(screen.getByRole('button', { name: `Actions for ${ROOM.name}` }));
  expect(await inMenu('Label')).toBeInTheDocument();
  expect(screen.queryByRole('menuitem', { name: 'Report a problem', hidden: true })).toBeNull();
});

test('a click on the open section asks nothing about unsaved text', async () => {
  const { user, address } = await openApp(at(BUILDING), locations());
  await openInputs({ user });
  await user.type(await nameField(), ' 2');
  await user.click(screen.getByRole('tab', { name: 'Details' }));
  // A question would come a moment later.
  await expect(screen.findByRole('alertdialog')).rejects.toThrow();
  expect(address()).toBe(at(BUILDING));
  expect(await nameField()).toHaveValue('Laboratory 2');
});

test('the history of a location speaks of it in Spanish with the right gender', async () => {
  const who = person(null);
  const server = locations(
    { [`GET ${BUILDING_ROUTE}/history`]: () => ({ items: LOCATION_HISTORY, total: 3 }) },
    // The language of the person counts as soon as the account is known.
    { ...who, user: { ...who.user, locale: 'es' } },
  );
  await openApp(`${at(BUILDING)}?tab=history`, server, 'es');
  expect(await screen.findByRole('cell', { name: 'Creada' })).toBeInTheDocument();
});

const COPY = `POST ${BUILDING_ROUTE}/copy`;
const COPIED = {
  ...BUILDING, id: '0199b3a0-0000-7000-8000-000000000079', facilityId: OTHER_SITE.id, parentId: OTHER_SITE.id, code: 'B2', name: 'Second laboratory',
};

/** A server whose tree holds the copy as soon as it was made. */
function copying(answer?: Handler, who = person(null)) {
  let tree = TREE;
  return locations({
    [`GET ${ROOT}/tree`]: () => tree,
    [`GET ${ROOT}/${COPIED.id}`]: () => details(COPIED),
    [`GET ${ROOT}/${COPIED.id}/deactivation-impact`]: () => ({ activeLocations: 2, activeAssets: 0 }),
    [COPY]: (...request) => {
      tree = [...TREE, COPIED];
      return answer ? answer(...request) : Response.json(details(COPIED), { status: 201 });
    },
  }, who);
}

async function expectNoCopy(server: FakeApi, item: typeof BUILDING) {
  const { user } = await openApp(at(item), server);
  await user.click(await screen.findByRole('button', { name: `Actions for ${item.name}` }));
  expect(await inMenu('Label')).toBeInTheDocument();
  expect(screen.queryByRole('menuitem', { name: 'Copy this location', hidden: true })).toBeNull();
}

async function openCopy(server: FakeApi, item = BUILDING) {
  const app = await openApp(at(item), server);
  await app.user.click(await screen.findByRole('button', { name: `Actions for ${item.name}` }));
  await app.user.click(await inMenu('Copy this location'));
  const dialog = within(await screen.findByRole('dialog', { name: 'Copy this location' }));
  await dialog.findByRole('textbox', { name: /^Name/ });
  return { ...app, dialog };
}

test('a location is copied to another site, and the copy opens with the focus on its title', async () => {
  const server = copying();
  const { user, dialog, address } = await openCopy(server);
  expect(dialog.getByText('2 locations below it are copied as well and get new codes.')).toBeInTheDocument();
  const name = dialog.getByRole('textbox', { name: /^Name/ });
  expect(name).toHaveValue(BUILDING.name);
  await user.clear(name);
  await user.type(name, ` ${COPIED.name} `);
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), COPIED.code);
  const place = dialog.getByRole('button', { name: /^Located in/ });
  expect(place).toHaveTextContent('Main site');
  await chooseEntry(user, place, 'West site');
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(address()).toBe(at(COPIED)));
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: COPIED.name })).toHaveFocus());
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(server.sent(COPY)).toEqual([{ parentId: OTHER_SITE.id, code: COPIED.code, name: COPIED.name }]);
});

test.each([
  ['location.code_taken', 409, 'textbox', /^Code/, 'This code is already in use.'],
  ['location.inactive', 409, 'button', /^Located in/, 'This place is inactive. Choose another one.'],
  ['location.parent_kind', 400, 'button', /^Located in/, 'This kind of location does not fit there. Choose another place.'],
])('the refusal %s stands beside its field, and the entries stay', async (code, status, role, field, text) => {
  const { user, dialog, address } = await openCopy(copying(() => problem(status, code)));
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), COPIED.code);
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(dialog.getByRole(role, { name: field })).toHaveAccessibleDescription(new RegExp(text)));
  expect(dialog.getByRole('textbox', { name: /^Code/ })).toHaveValue(COPIED.code);
  expect(address()).toBe(at(BUILDING));
});

test('nothing is sent without a code', async () => {
  const server = copying();
  const { user, dialog } = await openCopy(server);
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Code/ })).toHaveFocus());
  expect(server.sent(COPY)).toEqual([]);
});

test('after a lost answer the second try makes no second copy and opens the first one', async () => {
  const keys: (string | null | undefined)[] = [];
  const server = copying(() => {
    keys.push(server.calls.at(-1)?.headers.get('Idempotency-Key'));
    if (keys.length === 1) {
      throw new TypeError('The connection is lost');
    }
    return problem(409, 'idempotency.replayed');
  });
  const { user, dialog, address } = await openCopy(server);
  await user.type(dialog.getByRole('textbox', { name: /^Code/ }), COPIED.code);
  await chooseEntry(user, dialog.getByRole('button', { name: /^Located in/ }), 'West site');
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(keys).toHaveLength(1));
  await waitFor(() => expect(dialog.getByRole('button', { name: 'Copy' })).not.toHaveAttribute('aria-disabled', 'true'));
  await user.click(dialog.getByRole('button', { name: 'Copy' }));
  await waitFor(() => expect(address()).toBe(at(COPIED)));
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toBe(keys[0]);
});

test('a copy goes only to active places that hold its kind, in sites that the person manages', async () => {
  const { user, dialog } = await openCopy(copying(undefined, person([SITE.id])), ROOM);
  expect(dialog.getByText('There is no location below it.')).toBeInTheDocument();
  const place = dialog.getByRole('button', { name: /^Located in/ });
  await user.click(place);
  const places = await listOf(place).findAllByRole('option', { hidden: true });
  expect(places.map(({ textContent }) => textContent)).toEqual([
    'Main site', 'Main site › Laboratory', 'Main site › Laboratory › Second floor',
  ]);
});

test('a whole site is copied only by somebody with rights in the whole organization', async () => {
  const whole = await openCopy(copying(), SITE);
  expect(whole.dialog.queryByRole('button', { name: /^Located in/ })).not.toBeInTheDocument();
  whole.unmount();

  await expectNoCopy(copying(undefined, person([SITE.id])), SITE);
});

test('somebody who only sees a location is offered no copy', async () => {
  await expectNoCopy(copying(undefined, person(null, ['ViewLocations'])), BUILDING);
});
