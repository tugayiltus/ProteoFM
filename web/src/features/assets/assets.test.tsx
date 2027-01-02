// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, HISTORY, itemOf, MOTOR, SCRAPPED, type AssetDetails } from '../../../test/assets';
import { CATEGORIES, DRIVE, FAN, POWER, PUMP } from '../../../test/categories';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf, typeOver } from '../../../test/queries';
import { HEALTH_OF_PUMP } from '../../../test/risks';
import type { Permission } from '../../api/session';
import en from '../../i18n/locales/en.json';

const ORG = `/orgs/${NORTH.id}`;
const ROOT = `${ORG}/assets`;
const MANAGER: Permission[] = ['ViewAssets', 'ManageAssets', 'ViewLocations', 'ViewMembers', 'ViewTeams'];

const person = (permissions: Permission[]) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });

function assets(more: Record<string, Handler | Reply> = {}, permissions = MANAGER) {
  const server = new FakeApi({
    'GET /me': person(permissions),
    [`GET ${ROOT}`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/asset-categories`]: () => ({ items: CATEGORIES.filter(({ isActive }) => isActive), total: 2 }),
    [`GET ${ORG}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
  });
  for (const category of CATEGORIES) {
    server.on({ [`GET ${ORG}/asset-categories/${category.id}`]: () => category });
  }
  for (const asset of ASSETS) {
    server.on({
      [`GET ${ROOT}/${asset.id}`]: () => asset,
      [`GET ${ROOT}/${asset.id}/children`]: () => [],
      [`GET ${ROOT}/${asset.id}/history`]: () => ({ items: HISTORY, total: HISTORY.length }),
    });
  }
  return server.on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

const field = (name: RegExp) => screen.findByRole('textbox', { name });
const save = ({ user }: App) => user.click(screen.getByRole('button', { name: 'Save' }));

async function choose({ user }: App, name: RegExp, option: string) {
  await user.click(await screen.findByRole('combobox', { name }));
  await user.click(await screen.findByRole('option', { name: option, hidden: true }));
}

async function chooseCategory({ user }: App, name: string) {
  const input = await screen.findByRole('combobox', { name: /^Category/ });
  await user.clear(input);
  await user.type(input, name);
  await user.click(await screen.findByRole('option', { name, hidden: true }));
}

const change = (asset: AssetDetails) => ({
  version: asset.version, code: asset.code, name: asset.name, categoryId: asset.categoryId, brand: asset.brand, model: asset.model,
  serialNumber: asset.serialNumber, locationId: asset.locationId, parentId: null, criticality: asset.criticality, installedOn: asset.installedOn,
  warrantyStartsOn: asset.warrantyStartsOn, warrantyEndsOn: asset.warrantyEndsOn, departmentId: null, responsibleId: asset.responsible?.id ?? null,
  maintainerId: null, inspectorId: null,
  attributes: asset.attributes.map(({ definitionId, value, unit }) => ({ definitionId, value, unit })),
});

test('the filters of the address go to the server, and the list shows place and status', async () => {
  const server = assets();
  await openApp(`/assets?search=pump&category=${PUMP.id}&site=${SITE.id}&status=Running&criticality=High&state=active&page=2`, server);
  const row = await rowOf('Booster pump');
  expect(row.getByText('Main site › Laboratory')).toBeInTheDocument();
  expect(row.getByText('Running')).toBeInTheDocument();
  expect(row.getByRole('link', { name: 'Booster pump' })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect((await rowOf('Old pump')).getByText('Out of use')).toBeInTheDocument();
  expect(server.asked(`GET ${ROOT}`)).toEqual([
    `search=pump&categoryId=${PUMP.id}&facilityId=${SITE.id}&operatingStatus=Running&criticality=High&active=true&page=2&pageSize=25`,
  ]);
});

test('a chosen filter stands in the address, and an unknown one is left out', async () => {
  const server = assets();
  const app = await openApp('/assets?status=Broken&page=3', server);
  await choose(app, /^Criticality/, 'Critical');
  await waitFor(() => expect(app.address()).toBe('/assets?status=Broken&criticality=Critical'));
  await waitFor(() => expect(server.asked(`GET ${ROOT}`)).toEqual(['page=3&pageSize=25', 'criticality=Critical&page=1&pageSize=25']));
});

test('a category chosen as a filter keeps the focus, also while the server has not named it yet', async () => {
  const server = assets({ [`GET ${ORG}/asset-categories/${PUMP.id}`]: () => new Promise<Reply>(() => undefined) });
  const app = await openApp('/assets', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Category/ }), PUMP.name);
  await waitFor(() => expect(app.address()).toBe(`/assets?category=${PUMP.id}`));
  // Without the choice the field is empty again and can be typed in at once.
  await app.user.keyboard('{Backspace}');
  await waitFor(() => expect(app.address()).toBe('/assets'));
  const field = screen.getByRole('combobox', { name: /^Category/ });
  expect(field).toHaveFocus();
  await app.user.keyboard('Fan');
  expect(field).toHaveValue('Fan');
});

test('the critical assets have a list of their own', async () => {
  const server = assets({ [`GET ${ROOT}/critical`]: () => ({ items: [itemOf(BOOSTER)], total: 1 }) });
  await openApp('/assets/critical?status=Running', server);
  await rowOf('Booster pump');
  expect(screen.queryByRole('combobox', { name: /^Criticality/ })).toBeNull();
  expect(server.asked(`GET ${ROOT}/critical`)).toEqual(['operatingStatus=Running&page=1&pageSize=25']);
});

test('a new asset is saved with its place and the values of its category', async () => {
  const server = assets({ [`POST ${ROOT}`]: () => Response.json(BOOSTER, { status: 201 }) });
  const app = await openApp('/assets/new', server);
  await app.user.type(await field(/^Name/), 'Booster pump');
  await app.user.type(await field(/^Code/), ' P-1 ');
  await chooseCategory(app, 'Pumps');
  await app.user.click(screen.getByRole('button', { name: /^Site/ }));
  await app.user.click(await screen.findByRole('option', { name: 'Main site', hidden: true }));
  await save(app);
  // A required field of the category is checked like any other.
  expect(await screen.findByText('Fill in this field.')).toBeInTheDocument();
  expect(server.sent(`POST ${ROOT}`)).toEqual([]);

  await app.user.type(screen.getByRole('textbox', { name: /^Power/ }), '5.5');
  await choose(app, /^Drive/, 'Direct');
  await save(app);
  await waitFor(() => expect(app.address()).toBe(`/assets/${BOOSTER.id}`));
  expect(server.sent(`POST ${ROOT}`)).toEqual([{
    facilityId: SITE.id, copyOf: null, code: 'P-1', name: 'Booster pump', categoryId: PUMP.id, brand: null, model: null, serialNumber: null,
    locationId: null, parentId: null, criticality: 'Medium', installedOn: null, warrantyStartsOn: null, warrantyEndsOn: null, departmentId: null,
    responsibleId: null, maintainerId: null, inspectorId: null,
    attributes: [{ definitionId: POWER.id, value: '5.5', unit: 'kW' }, { definitionId: DRIVE.id, value: 'Direct', unit: null }],
  }]);
});

test('every refused field tells why', async () => {
  const fields = { warrantyEndsOn: ['asset.warranty_range'], responsibleId: ['asset.person_scope'], [`attributes.${DRIVE.id}`]: ['not_supported'] };
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, assets({ [`PUT ${ROOT}/${BOOSTER.id}`]: () => problem(400, 'validation', { fields, errors: fields }) }));
  await field(/^Name/);
  await save(app);
  expect(await screen.findByText('The end is before the start.')).toBeInTheDocument();
  expect(screen.getByText('This person has no role at the site.')).toBeInTheDocument();
  expect(screen.getByText('Choose a value from the list.')).toBeInTheDocument();
});

test('a new site says which entries it has taken away', async () => {
  const app = await openApp(`/assets/new?parent=${BOOSTER.id}`, assets());
  const site = await screen.findByRole('button', { name: /^Site/ });
  expect(site).not.toHaveAccessibleDescription(/Reset because/);
  await app.user.click(site);
  await app.user.click(await screen.findByRole('option', { name: OTHER_SITE.name, hidden: true }));
  await waitFor(() => expect(site).toHaveAccessibleDescription('Reset because the site has changed: Location in the site, Part of'));
});

test.each([
  ['Installed on', { installedOn: '2026-02-03' }],
  ['Warranty from', { warrantyStartsOn: '2026-02-03' }],
  ['Warranty until', { warrantyEndsOn: '2026-02-03' }],
  ['Last overhaul', { attributes: [{ definitionId: 'overhaul', value: '2026-02-03', unit: null }] }],
])('a text that is no day in "%s" stops the form, so the day before it is not saved', async (label, saved) => {
  const overhaul = { ...DRIVE, id: 'overhaul', key: 'overhaul', label: 'Last overhaul', type: 'Date' as const, options: [] };
  const asset = { ...BOOSTER, attributes: [{ definitionId: overhaul.id, group: overhaul.group, label: overhaul.label, type: overhaul.type, unit: null, value: '2026-01-15' }] };
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const server = assets({
    [`GET ${ROOT}/${BOOSTER.id}`]: () => asset,
    [`GET ${ORG}/asset-categories/${PUMP.id}`]: () => ({ ...PUMP, attributes: [overhaul] }),
    [route]: () => asset,
  });
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  const day = await screen.findByLabelText<HTMLInputElement>(new RegExp(`^${label}`));
  await typeOver(app.user, day, 'no day');
  await save(app);
  await waitFor(() => expect(day).toHaveAccessibleDescription(/Check this value\./));
  expect(day).toBeInvalid();
  expect(server.sent(route)).toEqual([]);

  await typeOver(app.user, day, '2026-02-03');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([{ ...change(asset), ...saved }]));
});

test('another category shows first which values do not fit, and does not send them', async () => {
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const server = assets({ [route]: () => BOOSTER });
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  await chooseCategory(app, 'Fans');
  const preview = within(await screen.findByRole('status', { name: 'Values that do not fit the new category' }));
  expect(preview.getByText('Power: 5.5 kW')).toBeInTheDocument();
  expect(preview.getByText('Drive: Belt')).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /^Power/ })).toBeNull();
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([{ ...change(BOOSTER), categoryId: FAN.id, attributes: [] }]));
});

test('back in an earlier category the kept values are there again', async () => {
  const fan: AssetDetails = { ...BOOSTER, categoryId: FAN.id, categoryName: FAN.name, attributes: [], otherAttributes: BOOSTER.attributes };
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const server = assets({ [`GET ${ROOT}/${BOOSTER.id}`]: () => fan, [route]: () => BOOSTER });
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  await chooseCategory(app, 'Pumps');
  expect(await screen.findByRole('textbox', { name: /^Power/ })).toHaveValue('5.5');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([change(BOOSTER)]));
});

test('a number is written the way the language writes it', async () => {
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const who = person(MANAGER);
  const fields = { [`attributes.${POWER.id}`]: ['not_supported'] };
  const server = assets({ 'GET /me': { ...who, user: { ...who.user, locale: 'de' } }, [route]: () => problem(400, 'validation', { fields, errors: fields }) });
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server, 'de');
  const power = await field(/^Power/);
  expect(power).toHaveValue('5,5');
  await app.user.clear(power);
  await app.user.type(power, '1.234');
  await app.user.click(screen.getByRole('button', { name: 'Speichern' }));
  // A point is no decimal sign here, so the server gets something that it refuses, and not another number.
  await waitFor(() => expect(server.sent(route)).toEqual([expect.objectContaining({
    attributes: expect.arrayContaining([{ definitionId: POWER.id, value: '1,234', unit: 'kW' }]) as unknown,
  })]));
  expect(await screen.findByText('Geben Sie eine Zahl ein.')).toBeInTheDocument();
});

test('a copy starts without code and serial number', async () => {
  const server = assets({ [`POST ${ROOT}`]: () => problem(409, 'asset.code_taken') });
  const app = await openApp(`/assets/new?copyOf=${BOOSTER.id}`, server);
  expect(await field(/^Name/)).toHaveValue('Booster pump');
  expect(await field(/^Code/)).toHaveValue('');
  expect(await field(/^Serial number/)).toHaveValue('');
  await save(app);
  expect(server.sent(`POST ${ROOT}`)).toEqual([]);

  await app.user.type(await field(/^Code/), 'P-1');
  await save(app);
  await expectAlert('This code is already in use.');
  const { version: _version, ...card } = change(BOOSTER);
  expect(server.sent(`POST ${ROOT}`)).toEqual([{ ...card, serialNumber: null, facilityId: SITE.id, copyOf: BOOSTER.id }]);
});

test('a new part starts at the place of its asset', async () => {
  const server = assets({ [`POST ${ROOT}`]: () => Response.json(MOTOR, { status: 201 }) });
  const app = await openApp(`/assets/new?parent=${BOOSTER.id}`, server);
  await app.user.type(await field(/^Name/), 'Pump motor');
  await app.user.type(await field(/^Code/), 'P-1-M');
  await chooseCategory(app, 'Fans');
  await save(app);
  await waitFor(() => expect(server.sent(`POST ${ROOT}`)).toEqual([
    expect.objectContaining({ facilityId: SITE.id, locationId: BUILDING.id, parentId: BOOSTER.id }),
  ]));
});

test('without the right to see members the people stay as they are', async () => {
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const server = assets({ [route]: () => BOOSTER }, ['ViewAssets', 'ManageAssets', 'ViewLocations', 'ViewTeams']);
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  await app.user.type(await field(/^Name/), ' 2');
  expect(screen.getByText(BORA.displayName)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: `Remove ${BORA.displayName}` })).toBeNull();
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([{ ...change(BOOSTER), name: 'Booster pump 2' }]));
});

test('a person who lost the role can be taken off without the right to see members', async () => {
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  const fields = { responsibleId: ['asset.person_scope'] };
  const server = assets({ [route]: () => problem(400, 'validation', { errors: fields, fields }) }, ['ViewAssets', 'ManageAssets', 'ViewLocations', 'ViewTeams']);
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  await field(/^Name/);
  await save(app);
  expect(await screen.findByText('This person has no role at the site.')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: `Remove ${BORA.displayName}` }));
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([change(BOOSTER), { ...change(BOOSTER), responsibleId: null }]));
});

test('a changed form asks before it is left, and a conflict loads the current version', async () => {
  const route = `PUT ${ROOT}/${BOOSTER.id}`;
  let current = BOOSTER;
  const server = assets({ [`GET ${ROOT}/${BOOSTER.id}`]: () => current, [route]: () => problem(409, 'version.conflict') });
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, server);
  await app.user.type(await field(/^Name/), ' 2');
  await app.user.click(screen.getByRole('link', { name: 'Back to the asset' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Leave without saving?' }));
  await app.user.click(question.getByRole('button', { name: 'Cancel' }));
  expect(app.address()).toBe(`/assets/${BOOSTER.id}/edit`);

  await save(app);
  current = { ...BOOSTER, name: 'Fire pump', version: 4 };
  await app.user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  // The entries would be gone, so nothing is read before the answer.
  const reload = within(await screen.findByRole('alertdialog', { name: 'Load the current version' }));
  expect(reload.getByText('Your changes on this page will be lost.')).toBeInTheDocument();
  expect(await field(/^Name/)).toHaveValue('Booster pump 2');
  await app.user.click(reload.getByRole('button', { name: 'Load the current version' }));
  await waitFor(async () => expect(await field(/^Name/)).toHaveValue('Fire pump'));
});

test.each(['Pacific/Auckland', 'America/Los_Angeles'])('days are the same for a person in %s', async (timeZone) => {
  const who = person(MANAGER);
  const server = assets({ 'GET /me': { ...who, user: { ...who.user, timeZone } } });
  await openApp(`/assets/${BOOSTER.id}?tab=service`, server);
  expect(await screen.findAllByText('Jan 1, 2026')).toHaveLength(2);
  expect(screen.getByText('Dec 31, 2027')).toBeInTheDocument();
});

test('the operating status changes, but not for an asset out of use', async () => {
  const status = (asset: AssetDetails) => `POST ${ROOT}/${asset.id}/operating-status`;
  const server = assets({ [status(BOOSTER)]: () => BOOSTER, [status(SCRAPPED)]: () => SCRAPPED });
  const app = await openApp(`/assets/${BOOSTER.id}`, server);
  await choose(app, /^Operating status/, 'In maintenance');
  await app.user.click(screen.getByRole('button', { name: 'Save the status' }));
  await waitFor(() => expect(server.sent(status(BOOSTER))).toEqual([{ version: 3, status: 'InMaintenance' }]));

  await app.router.navigate(`/assets/${SCRAPPED.id}`);
  await screen.findByRole('heading', { level: 1, name: 'Old pump' });
  const selector = screen.getByRole('combobox', { name: /^Operating status/ });
  await app.user.click(selector);
  expect(listOf(selector).queryAllByRole('option')).toHaveLength(0);
  await app.user.click(screen.getByRole('button', { name: 'Save the status' }));
  expect(server.sent(status(SCRAPPED))).toEqual([]);
  expect(screen.queryByRole('button', { name: 'Take out of use' })).toBeNull();
});

test('a status that is not saved yet is not lost without a question', async () => {
  const app = await openApp(`/assets/${BOOSTER.id}`, assets());
  await app.user.type(await screen.findByRole('textbox', { name: /^Reason/ }), 'Belt broke');
  await app.user.click(screen.getByRole('tab', { name: 'History' }));
  expect(await screen.findByRole('alertdialog', { name: 'Leave without saving?' })).toBeInTheDocument();
  expect(app.address()).toBe(`/assets/${BOOSTER.id}`);
});

test('an asset out of use is put back where it was taken out of use', async () => {
  const app = await openApp(`/assets/${SCRAPPED.id}`, assets());
  await app.user.click(await screen.findByRole('button', { name: 'Put back into use' }));
  expect(await screen.findByRole('dialog', { name: 'Put back into use' })).toBeInTheDocument();
});

test('the search for a person has the focus once it is open', async () => {
  const app = await openApp(`/assets/${BOOSTER.id}/edit`, assets());
  await app.user.click(await screen.findByRole('button', { name: `Choose: ${en.assets.responsible}` }));
  await waitFor(() => expect(screen.getByRole('searchbox', { name: 'Search for a person' })).toHaveFocus());
});

test('an asset with active parts tells what stands in the way of taking it out of use', async () => {
  const server = assets({ [`GET ${ROOT}/${BOOSTER.id}/children`]: () => [itemOf(MOTOR), itemOf(SCRAPPED)] });
  await openApp(`/assets/${BOOSTER.id}`, server);
  expect(await screen.findByText('1 active part has to be taken out of use first.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Take out of use' })).toBeNull();
});

test('taking an asset out of use asks first', async () => {
  const route = `POST ${ROOT}/${BOOSTER.id}/deactivate`;
  const server = assets({ [route]: () => ({ ...BOOSTER, isActive: false, version: 4 }) });
  const app = await openApp(`/assets/${BOOSTER.id}`, server);
  await app.user.click(await screen.findByRole('button', { name: 'Take out of use' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(server.sent(route)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Take out of use' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 3 }]));
});

test('a problem is reported from the page of an asset in use, with the right to ask for work', async () => {
  const app = await openApp(`/assets/${BOOSTER.id}`, assets({}, ['ViewAssets', 'CreateRequests']));
  expect(await screen.findByRole('link', { name: 'Report a problem' })).toHaveAttribute('href', `/portal/requests/new?asset=${BOOSTER.id}`);
  await app.router.navigate(`/assets/${SCRAPPED.id}`);
  await screen.findByRole('heading', { level: 1, name: 'Old pump' });
  expect(screen.queryByRole('link', { name: 'Report a problem' })).toBeNull();
});

test('a technician reads the card and its history, and changes nothing', async () => {
  const app = await openApp(`/assets/${BOOSTER.id}`, assets({}, ['ViewAssets', 'ViewLocations']));
  expect(await screen.findByText('5.5 kW')).toBeInTheDocument();
  for (const name of ['Edit', 'Copy', 'Report a problem']) {
    expect(screen.queryByRole('link', { name })).toBeNull();
  }
  for (const name of ['Save the status', 'Take out of use']) {
    expect(screen.queryByRole('button', { name })).toBeNull();
  }
  await app.user.click(screen.getByRole('tab', { name: 'History' }));
  expect(app.address()).toBe(`/assets/${BOOSTER.id}?tab=history`);
  expect((await rowOf('Card changed')).getByText('Ada Yılmaz')).toBeInTheDocument();
  expect(await rowOf('Created')).toBeDefined();
});

test('the page of an asset says how it is, when its maintenance comes and how much work is open', async () => {
  const work = `GET ${ORG}/work-orders`;
  const one = `GET ${ROOT}/${BOOSTER.id}`;
  const server = assets({
    [`${one}/health`]: () => HEALTH_OF_PUMP,
    [`${one}/maintenance`]: () => ({ lastDoneAt: null, nextDueAt: '2027-01-20T05:00:00Z', plans: [] }),
    [work]: () => ({ items: [], total: 4 }),
  }, [...MANAGER, 'ViewWorkOrders']);
  const { unmount } = await openApp(`/assets/${BOOSTER.id}`, server);

  expect(await screen.findByText(en.health.stateWatch)).toBeVisible();
  expect(await screen.findByText(/Jan 20, 2027/)).toBeVisible();
  expect(await screen.findByRole('link', { name: '4' })).toHaveAttribute('href', `/work-orders?measure=Open&asset=${BOOSTER.id}`);
  const asked = new URLSearchParams(server.asked(work).at(-1));
  expect([asked.get('assetId'), asked.get('measure')]).toEqual([BOOSTER.id, 'Open']);
  unmount();

  const withoutWork = assets();
  await openApp(`/assets/${BOOSTER.id}`, withoutWork);
  expect(await screen.findByText(en.health.stateUnknown)).toBeVisible();
  expect(screen.queryByText('Open work orders')).toBeNull();
  expect(withoutWork.asked(work)).toEqual([]);
});
