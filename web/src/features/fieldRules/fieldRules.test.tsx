// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { AT_SITE, CAMERA_PICTURE, CATEGORY_FAULT, conflictOf, ONE_TEAM, RULES, rulesAnswers } from '../../../test/fieldRules';
import { details, SITE, TREE } from '../../../test/locations';
import { MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { chooseAction, listOf } from '../../../test/queries';
import { DEPARTMENTS, TEAMS } from '../../../test/teams';
import { CLEANING, INSPECTION, REQUEST_CATEGORIES, WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const PATH = `${ORG}/work-types/${CLEANING.id}/field-rules`;
const PAGE = `/admin/work-types/${CLEANING.id}/rules`;
const CENTER = `${ORG}/locations/${SITE.id}/center`;

const rulesServer = (more: Record<string, Handler | Reply> = {}, answers = rulesAnswers(CLEANING.id)) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
  [`GET ${ORG}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  ...answers,
  ...more,
});

afterEach(() => {
  Reflect.deleteProperty(navigator, 'geolocation');
});

type User = Awaited<ReturnType<typeof openApp>>['user'];

async function choose(user: User, field: HTMLElement, option: string) {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name: option, hidden: true }));
}

const openCondition = async (user: User, name: string, action: string) => {
  const trigger = await screen.findByRole('button', { name: `Actions for ${name}` });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
};

const publish = async (user: User) => {
  await user.click(screen.getByRole('button', { name: 'Publish the rules' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Publish the rules' }));
  expect(question.getByText(/^The rules count for work that is created from now on/)).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Publish the rules' }));
};

test('the work types lead to their rules, which stand stage by stage', async () => {
  const app = await openApp('/admin/work-types', rulesServer());
  await chooseAction(app.user, 'Cleaning', 'Field rules');
  expect(await screen.findByRole('heading', { level: 1, name: 'Field rules: Cleaning' })).toBeInTheDocument();
  expect(app.address()).toBe(PAGE);

  const start = within(await screen.findByRole('list', { name: 'Start' }));
  expect(await start.findByText('Night shift')).toBeInTheDocument();
  expect(start.getByText('At most 300 m from the center of the site')).toBeInTheDocument();
  expect(start.getByText('The position is kept for 30 days.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Hand-in' })).getByText('Picture with the camera')).toBeInTheDocument();
  expect(screen.getAllByText('Nothing is asked for.')).toHaveLength(2);
  expect(await screen.findByText('Version 1 counts for new work.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Publish the rules' })).toHaveAttribute('aria-disabled', 'true');
});

test('a new condition goes into the draft and counts after it is published', async () => {
  const server = rulesServer();
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add a condition: Hand-in' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a condition' }));
  const kind = dialog.getByRole('combobox', { name: /^Condition/ });
  await choose(user, kind, 'Final measurement');
  await choose(user, await dialog.findByRole('combobox', { name: /^Quantity/ }), 'Temperature');
  await choose(user, dialog.getByRole('combobox', { name: /^Unit/ }), '°F');
  await user.type(dialog.getByRole('spinbutton', { name: /^Highest normal value/ }), '104.5');
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Temperature in °F · up to 104.5')).toBeInTheDocument();
  const added = { id: expect.any(String) as string, stage: 'HandIn', kind: 'FinalMeasurement', quantity: 'Temperature', unit: 'Fahrenheit', least: null, most: 104.5 };
  expect(server.sent(`PUT ${PATH}/draft`)).toEqual([{ version: 1, conditions: [...RULES, added] }]);
  expect(await screen.findByText('The draft has changes. Version 1 still counts for new work.')).toBeInTheDocument();
  expect(server.sent(`POST ${PATH}/publish`)).toEqual([]);

  await publish(user);
  expect(await screen.findByText('Version 2 counts for new work.')).toBeInTheDocument();
  expect(server.sent(`POST ${PATH}/publish`)).toEqual([{ version: 2 }]);
  expect(screen.getByText('The rules are published. They count for work that is created from now on.')).toBeInTheDocument();
});

test('a stage offers only what can be asked for there', async () => {
  const { user } = await openApp(PAGE, rulesServer());
  await user.click(await screen.findByRole('button', { name: 'Add a condition: New work' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add a condition' }));
  const kind = dialog.getByRole('combobox', { name: /^Condition/ });
  await user.click(kind);
  const names = (await listOf(kind).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent);
  expect(names).toEqual(['Allowed teams and departments', 'One authorized person', 'Being at the place', 'Document read', 'Video watched']);
});

test('the radius of a place is changed, and another condition is removed after a question', async () => {
  const server = rulesServer();
  const { user } = await openApp(PAGE, server);
  await openCondition(user, 'Being at the place', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Being at the place' }));
  const radius = dialog.getByRole('spinbutton', { name: /^Radius/ });
  await user.clear(radius);
  await user.type(radius, '450');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('At most 450 m from the center of the site')).toBeInTheDocument();

  await openCondition(user, 'Picture with the camera', 'Remove');
  const question = within(await screen.findByRole('alertdialog', { name: 'Remove Picture with the camera?' }));
  await user.click(question.getByRole('button', { name: 'Remove' }));
  await waitFor(() => expect(screen.getAllByText('Nothing is asked for.')).toHaveLength(3));
  const place = { ...AT_SITE, radiusMeters: 450 };
  expect(server.sent(`PUT ${PATH}/draft`)).toEqual([
    { version: 1, conditions: [ONE_TEAM, place, CAMERA_PICTURE] },
    { version: 2, conditions: [ONE_TEAM, place] },
  ]);
});

test('a number that cannot be read is not saved as the number before it', async () => {
  const server = rulesServer();
  const { user } = await openApp(PAGE, server);
  await openCondition(user, 'Being at the place', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Being at the place' }));
  const radius = dialog.getByRole('spinbutton', { name: /^Radius/ });
  await user.clear(radius);
  await user.type(radius, '4x0');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(radius).toBeInvalid();
  expect(server.sent(`PUT ${PATH}/draft`)).toEqual([]);
  await user.clear(radius);
  await user.type(radius, '400');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('At most 400 m from the center of the site')).toBeInTheDocument();
});

test('the page says that the rules of a step need an inspection', async () => {
  await openApp(PAGE, rulesServer());
  expect(await screen.findByText(/works only with an inspection/)).toBeInTheDocument();
});

test('a rule that contradicts a category cannot be published, and the page names the category', async () => {
  const published = rulesAnswers(CLEANING.id, [CATEGORY_FAULT]);
  await openApp(PAGE, rulesServer({}, published));
  expect(await screen.findByText('1 thing has to be corrected before the rules can be published.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Hand-in' })).getByText(/^The category Water takes any photo/)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Publish the rules' })).toHaveAttribute('aria-disabled', 'true');
});

test('a contradiction that appears while the page is open stops the publishing', async () => {
  const server = rulesServer({ [`POST ${PATH}/publish`]: () => problem(409, 'field_rule.conflicts') });
  const { user } = await openApp(PAGE, server);
  await openCondition(user, 'Being at the place', 'Remove');
  const question = within(await screen.findByRole('alertdialog', { name: 'Remove Being at the place?' }));
  await user.click(question.getByRole('button', { name: 'Remove' }));
  await screen.findByText('The draft has changes. Version 1 still counts for new work.');
  await publish(user);
  await waitFor(() => expect(alertText()).not.toBe(''));
  expect(screen.queryByText(/^The rules are published/)).toBeNull();
  expect(screen.getByText('The draft has changes. Version 1 still counts for new work.')).toBeInTheDocument();
});

test('an error about an old version goes away with the current one', async () => {
  const server = rulesServer({ [`PUT ${PATH}/draft`]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(PAGE, server);
  await openCondition(user, 'Being at the place', 'Remove');
  const question = within(await screen.findByRole('alertdialog', { name: 'Remove Being at the place?' }));
  await user.click(question.getByRole('button', { name: 'Remove' }));
  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Load the current version' })).not.toBeInTheDocument());
  expect(alertText()).toBe('');
});

test('a published version stays readable', async () => {
  const { user } = await openApp(PAGE, rulesServer());
  await user.click(await screen.findByRole('button', { name: 'Show version 1' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Version 1' }));
  expect(await dialog.findByText('At most 300 m from the center of the site')).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: /^Actions for/ })).toBeNull();
});

test.each(['/admin/work-types', '/admin/request-categories'])('%s tells that published rules do not fit any more', async (page) => {
  const conflicts = () => [conflictOf(CLEANING), { ...conflictOf(INSPECTION), faults: [{ kind: 'UnknownTarget', conditionId: ONE_TEAM.id }] }];
  await openApp(page, rulesServer({ [`GET ${ORG}/field-rules/conflicts`]: conflicts }));
  const list = within(await screen.findByRole('list', { name: 'Published field rules do not fit any more' }));
  expect(list.getByRole('link', { name: 'Cleaning' })).toHaveAttribute('href', PAGE);
  expect(list.getByText('These categories ask for another kind of photo: Water')).toBeInTheDocument();
  expect(list.getByRole('link', { name: 'Inspection' })).toBeInTheDocument();
  expect(list.getByText('A team, a department or a person in them is not active any more.')).toBeInTheDocument();
});

type Answer = Parameters<Geolocation['getCurrentPosition']>;

/** A device that answers once when it is asked for its place. */
function stubPosition(answer: (...parts: Answer) => void) {
  const getCurrentPosition = vi.fn(answer);
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  return getCurrentPosition;
}

const siteServer = (more: Record<string, Handler | Reply> = {}) => rulesServer({
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/locations/${SITE.id}`]: () => details(SITE),
  ...more,
});

test('the center of a site is set from the position of the device, which is asked for only then', async () => {
  let center = { latitude: null as number | null, longitude: null as number | null, version: 0 };
  const server = siteServer({
    [`GET ${CENTER}`]: () => center,
    [`PUT ${CENTER}`]: (body) => {
      center = { ...(body as typeof center), version: 1 };
      return center;
    },
  });
  const measure = stubPosition((onSuccess) => onSuccess({
    coords: { latitude: 10.123456789, longitude: 20.5, accuracy: 11.2 }, timestamp: Date.parse('2026-12-26T10:00:00Z'),
  } as GeolocationPosition));
  const { user } = await openApp(`/locations/${SITE.id}`, server);
  expect(await screen.findByText(/^No center is set/)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Set the center' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Set the center' }));
  expect(measure).not.toHaveBeenCalled();
  await user.click(dialog.getByRole('button', { name: 'Use my position' }));
  expect(await dialog.findByText('The device measured this place to 12 m.')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Latitude 10.123457, longitude 20.5')).toBeInTheDocument();
  expect(server.sent(`PUT ${CENTER}`)).toEqual([{ version: 0, latitude: 10.123457, longitude: 20.5 }]);
});

test('a refused position changes nothing, and the center can be typed', async () => {
  const server = siteServer({ [`PUT ${CENTER}`]: (body) => ({ ...(body as object), version: 1 }) });
  stubPosition((_, onError) => onError?.({ code: 1 } as GeolocationPositionError));
  const { user } = await openApp(`/locations/${SITE.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Set the center' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Set the center' }));
  await user.click(dialog.getByRole('button', { name: 'Use my position' }));
  await expectAlert('The browser may not use the place.');
  expect(dialog.getByRole('spinbutton', { name: /^Latitude/ })).toHaveValue('');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(dialog.getByRole('spinbutton', { name: /^Latitude/ })).toBeInvalid();
  expect(dialog.getByRole('spinbutton', { name: /^Longitude/ })).toBeInvalid();
  expect(server.sent(`PUT ${CENTER}`)).toEqual([]);
  await user.type(dialog.getByRole('spinbutton', { name: /^Latitude/ }), '-10.5');
  await user.type(dialog.getByRole('spinbutton', { name: /^Longitude/ }), '20');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`PUT ${CENTER}`)).toEqual([{ version: 0, latitude: -10.5, longitude: 20 }]));
});

test('a coordinate that cannot be read is not saved as the one before it', async () => {
  const server = siteServer({
    [`GET ${CENTER}`]: () => ({ latitude: 10.5, longitude: 20, version: 1 }),
    [`PUT ${CENTER}`]: (body) => ({ ...(body as object), version: 2 }),
  });
  const { user } = await openApp(`/locations/${SITE.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Set the center' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Set the center' }));
  const latitude = dialog.getByRole('spinbutton', { name: /^Latitude/ });
  await user.clear(latitude);
  await user.type(latitude, '11,x');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(latitude).toBeInvalid();
  expect(server.sent(`PUT ${CENTER}`)).toEqual([]);
});

test('who may only read a site sees no center', async () => {
  await openApp(`/locations/${SITE.id}`, siteServer({ 'GET /me': account({ permissions: [{ permission: 'ViewLocations', facilityIds: null }] }) }));
  expect(await screen.findByRole('heading', { level: 1, name: SITE.name })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Set the center' })).toBeNull();
});
