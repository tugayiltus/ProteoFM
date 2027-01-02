// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { ASSETS, BOOSTER, HISTORY, itemOf, MOTOR, SCRAPPED, type AssetDetails } from '../../test/assets';
import { CATEGORIES, FAN, PUMP } from '../../test/categories';
import { FakeApi } from '../../test/fakeApi';
import { drawing, LABEL } from '../../test/labels';
import { BUILDING, details, FLOOR, OTHER_SITE, SITE, TREE, type LocationItem } from '../../test/locations';
import {
  ACTIVE_PLAN, ASSET_MAINTENANCE, DRAFT_PLAN, MOVED_PERIOD, MOVES, onMaintenance, PERIODS, planItem, PLANS, PREVIEW, SUSPENDED_PERIOD, SUSPENDED_PLAN,
} from '../../test/maintenance';
import { openApp } from '../../test/openApp';
import { account, NORTH } from '../../test/people';
import { listOf, rowOf } from '../../test/queries';
import { ACTIVITIES, DASHBOARD } from '../../test/reports';
import { LEAK, WAITING } from '../../test/requests';
import { TEAMS } from '../../test/teams';
import { CLOSURE_CODES, WATER, WORK_TYPES } from '../../test/workCatalog';
import { DRIP, JOB, PUMP_CHECK, sideRoutes, workItem } from '../../test/workOrders';
import type { Permission } from '../api/session';

const ORG = `/orgs/${NORTH.id}`;
const EVERYTHING: Permission[] = [
  'ViewLocations', 'ManageLocations', 'ViewAssets', 'ManageAssets', 'ManageCategories', 'ManageLabels', 'ViewAssetNames', 'ViewTeams', 'ViewMembers',
  'ViewWorkOrders', 'ManageWorkOrders', 'CreateRequests', 'ViewReports',
];
const marked = <T extends object>(record: T) => ({ ...record, isSample: true });
const list = (items: object[]) => ({ items, total: items.length });
const only = <T extends { id: string }>(all: T[], ...samples: { id: string }[]) => (
  all.map((item) => (samples.some(({ id }) => id === item.id) ? marked(item) : item))
);

// The booster pump, its category, one site with a building, and the work on the pump are samples. All other records are real.
const PUMP_NAME = { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: true };
const MARKED_PUMP = 'Booster pump · Sample';
const ALL_ASSETS: AssetDetails[] = only(ASSETS, BOOSTER).map((asset) => (asset.id === MOTOR.id ? { ...asset, parent: PUMP_NAME } : asset));
const PLACES: LocationItem[] = only(TREE, SITE, BUILDING);
const WORK = { ...marked(PUMP_CHECK), asset: PUMP_NAME };
const OWN_JOB = { ...marked(JOB), asset: PUMP_NAME };
const PLAN = { ...ACTIVE_PLAN, asset: PUMP_NAME };
const PERIOD = { ...MOVED_PERIOD, asset: PUMP_NAME };

function server() {
  const api = onMaintenance(new FakeApi({
    'GET /me': account({ permissions: EVERYTHING.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ORG}/locations/tree`]: () => PLACES,
    [`GET ${ORG}/assets`]: () => list(ALL_ASSETS.map(itemOf)),
    [`GET ${ORG}/assets/${BOOSTER.id}/labels/current`]: () => LABEL,
    [`GET ${ORG}/assets/${BOOSTER.id}/labels/current/svg`]: drawing,
    [`GET ${ORG}/asset-categories`]: () => list(only(CATEGORIES, PUMP)),
    [`GET ${ORG}/members`]: () => list([]),
    [`GET ${ORG}/teams`]: () => list(TEAMS),
    [`GET ${ORG}/departments`]: () => list([]),
    [`GET ${ORG}/work-types`]: () => list(WORK_TYPES),
    [`GET ${ORG}/closure-codes`]: () => list(CLOSURE_CODES),
    [`GET ${ORG}/request-categories`]: () => list([WATER]),
    [`GET ${ORG}/work-orders/assignees`]: () => list([]),
    [`GET ${ORG}/work-orders`]: () => list([workItem(WORK), workItem(DRIP)]),
    [`GET ${ORG}/activities`]: () => list(only(ACTIVITIES, ...ACTIVITIES.slice(0, 1))),
    [`GET ${ORG}/dashboard`]: () => ({ ...DASHBOARD, dueToday: [workItem(WORK), workItem(DRIP)], activities: [] }),
    [`GET ${ORG}/approvals`]: () => list([{ ...WAITING, asset: PUMP_NAME }]),
    [`GET ${ORG}/requests/mine/${LEAK.id}`]: () => ({ ...LEAK, asset: PUMP_NAME }),
  })).on({
    [`GET ${PLANS}`]: () => list([PLAN, SUSPENDED_PLAN].map(planItem)),
    [`GET ${PLANS}/${PLAN.id}`]: () => PLAN,
    [`GET ${PLANS}/${PLAN.id}/occurrences/${PERIOD.periodOn}`]: () => ({ occurrence: PERIOD, moves: MOVES }),
    [`GET ${PERIODS}`]: () => list([PERIOD, SUSPENDED_PERIOD]),
  });
  for (const asset of ALL_ASSETS) {
    api.on({
      [`GET ${ORG}/assets/${asset.id}`]: () => asset,
      [`GET ${ORG}/assets/${asset.id}/children`]: () => [],
      [`GET ${ORG}/assets/${asset.id}/history`]: () => list(HISTORY),
      [`GET ${ORG}/assets/${asset.id}/maintenance`]: () => ASSET_MAINTENANCE,
    });
  }
  for (const place of PLACES) {
    api.on({
      [`GET ${ORG}/locations/${place.id}`]: () => details(place),
      [`GET ${ORG}/locations/${place.id}/deactivation-impact`]: () => ({ activeLocations: 0, activeAssets: 0 }),
      [`GET ${ORG}/locations/${place.id}/work`]: () => list([workItem(WORK), workItem(DRIP)]),
      [`GET ${ORG}/locations/${place.id}/labels/current`]: () => LABEL,
      [`GET ${ORG}/locations/${place.id}/labels/current/svg`]: drawing,
    });
  }
  for (const work of [WORK, OWN_JOB, DRIP]) {
    const path = `${ORG}/work-orders/${work.id}`;
    api.on({
      [`GET ${path}`]: () => work, [`GET ${path}/history`]: () => list([]), [`GET ${path}/time-entries`]: () => list([]),
      [`GET ${path}/files`]: () => list([]), ...sideRoutes(path),
    });
  }
  return api;
}

type App = Awaited<ReturnType<typeof openApp>>;

/** What a selector with a search field offers. */
async function choicesOf({ user }: App, name: RegExp) {
  const selector = await screen.findByRole('button', { name });
  await user.click(selector);
  return (await listOf(selector).findAllByRole('option', { hidden: true })).map((option) => option.textContent);
}

test.each([
  ['assets', '/assets', BOOSTER.name, SCRAPPED.name],
  ['asset categories', '/admin/categories', PUMP.name, FAN.name],
  ['locations', '/locations', SITE.name, OTHER_SITE.name],
  ['work orders', '/work-orders', PUMP_CHECK.title, DRIP.title],
  ['activities', '/activity', PUMP_CHECK.title, BOOSTER.name],
  ['assets at a location', `/locations/${OTHER_SITE.id}?tab=assets`, BOOSTER.name, SCRAPPED.name],
  ['open work at a location', `/locations/${OTHER_SITE.id}?tab=openWork`, PUMP_CHECK.title, DRIP.title],
  ['past work at a location', `/locations/${OTHER_SITE.id}?tab=pastWork`, PUMP_CHECK.title, DRIP.title],
])('the list of %s names the sample as one, and only the sample', async (_, address, sample, real) => {
  await openApp(address, server());
  expect((await rowOf(sample)).getByText('Sample')).toBeInTheDocument();
  expect((await rowOf(real)).queryByText('Sample')).toBeNull();
});

test('the mark speaks the language of the person', async () => {
  const who = account({ permissions: EVERYTHING.map((permission) => ({ permission, facilityIds: null })) });
  await openApp('/assets', server().on({ 'GET /me': { ...who, user: { ...who.user, locale: 'de' } } }), 'de');
  expect((await rowOf(BOOSTER.name)).getByText('Beispiel')).toBeInTheDocument();
});

test.each([
  ['asset', `/assets/${BOOSTER.id}`, `/assets/${SCRAPPED.id}`, SCRAPPED.name],
  ['location', `/locations/${SITE.id}`, `/locations/${OTHER_SITE.id}`, OTHER_SITE.name],
  ['work order', `/work-orders/${PUMP_CHECK.id}`, `/work-orders/${DRIP.id}`, DRIP.title],
])('the page of a sample says it, and the page of a real record does not: %s', async (_, sample, real, name) => {
  const first = await openApp(sample, server());
  expect(await screen.findByText('Sample')).toBeInTheDocument();
  first.unmount();

  await openApp(real, server());
  expect(await screen.findByRole('heading', { level: 1, name })).toBeInTheDocument();
  expect(screen.queryByText('Sample')).toBeNull();
});

test('a real part of a sample names its asset as a sample, but not itself', async () => {
  await openApp(`/assets/${MOTOR.id}`, server());
  expect(await screen.findByRole('link', { name: MARKED_PUMP })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(screen.queryByText('Sample')).toBeNull();
});

test('the locations below a sample carry a mark only when they are samples too', async () => {
  const site = await openApp(`/locations/${SITE.id}?tab=below`, server());
  expect((await rowOf(BUILDING.name)).getByText('Sample')).toBeInTheDocument();
  // The page of the site says it above every section.
  expect(screen.getAllByText('Sample')).toHaveLength(2);
  site.unmount();

  await openApp(`/locations/${BUILDING.id}?tab=below`, server());
  expect((await rowOf(FLOOR.name)).queryByText('Sample')).toBeNull();
});

test.each([
  ['asset', `/assets/${BOOSTER.id}/label`], ['site', `/locations/${SITE.id}/label`], ['building', `/locations/${BUILDING.id}/label`],
])('the label page of a sample says it: %s', async (_, address) => {
  await openApp(address, server());
  expect(await screen.findByText('Sample')).toBeInTheDocument();
});

test('the label page of a real location does not call it a sample', async () => {
  await openApp(`/locations/${OTHER_SITE.id}/label`, server());
  expect(await screen.findByRole('button', { name: 'Print' })).toBeInTheDocument();
  expect(screen.queryByText('Sample')).toBeNull();
});

test('the list and the page of the own jobs mark work and asset', async () => {
  const api = server();
  api.on({
    [`GET ${ORG}/work-orders`]: () => {
      const query = new URLSearchParams(api.asked(`GET ${ORG}/work-orders`).at(-1));
      const jobs = [workItem(OWN_JOB), { ...workItem(DRIP), status: JOB.status }];
      return list(query.has('measure') || query.get('status') !== JOB.status ? [] : jobs);
    },
  });
  const app = await openApp('/field/my-jobs', api);
  const jobs = within(await screen.findByRole('group', { name: 'My jobs' }));
  expect(jobs.getAllByText('Sample')).toHaveLength(1);
  expect(jobs.getByText('Booster pump (P-1) · Sample')).toBeInTheDocument();
  app.unmount();

  await openApp(`/field/my-jobs/${JOB.id}`, server());
  expect(await screen.findByText('Sample')).toBeInTheDocument();
});

test('the work of today on the dashboard names the sample as one', async () => {
  await openApp('/dashboard', server());
  const today = within(await screen.findByRole('list', { name: 'Due today' }));
  expect(today.getByText(`${PUMP_CHECK.title} · Sample`)).toBeInTheDocument();
  expect(today.getByText(DRIP.title)).toBeInTheDocument();
});

test.each([
  ['plans', '/maintenance/plans'],
  ['periods', '/maintenance/calendar?view=list&from=2027-01-18&to=2027-01-24'],
  ['week', '/maintenance/calendar?view=week&day=2027-01-20'],
])('maintenance names the asset as a sample, and only that one: %s', async (_, address) => {
  await openApp(address, server());
  expect(await screen.findByRole('link', { name: MARKED_PUMP })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(screen.getByRole('link', { name: MOTOR.name })).toBeInTheDocument();
});

test('the month names the asset as a sample', async () => {
  await openApp('/maintenance/calendar?view=month&day=2027-01-20', server());
  expect(await screen.findByText(MARKED_PUMP)).toBeInTheDocument();
  expect(screen.getByText(MOTOR.name)).toBeInTheDocument();
});

test('the page of a plan, its period and the question for a new day name the sample', async () => {
  const plan = await openApp(`/maintenance/plans/${PLAN.id}`, server());
  expect((await screen.findAllByRole('link', { name: MARKED_PUMP })).length).toBeGreaterThan(0);
  expect(screen.queryByRole('link', { name: BOOSTER.name })).toBeNull();
  plan.unmount();

  const { user } = await openApp(`/maintenance/plans/${PLAN.id}/periods/${PERIOD.periodOn}`, server());
  expect(await screen.findByRole('link', { name: MARKED_PUMP })).toBeInTheDocument();
  await user.click(await screen.findByRole('button', { name: 'Move' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  expect(await dialog.findByText(`Check the pump · ${MARKED_PUMP}`)).toBeInTheDocument();
});

test('the preview of a plan names the sample', async () => {
  const api = server().on({
    [`GET ${PLANS}/${DRAFT_PLAN.id}`]: () => ({ ...DRAFT_PLAN, asset: PUMP_NAME }),
    [`POST ${PLANS}/preview`]: () => ({ ...PREVIEW, asset: PUMP_NAME }),
  });
  const { user } = await openApp(`/maintenance/plans/${DRAFT_PLAN.id}/edit`, api);
  await user.click(await screen.findByRole('button', { name: 'Show the preview' }));
  expect(await screen.findByText(MARKED_PUMP)).toBeInTheDocument();
});

test('a request and the decision on it name the asset as a sample', async () => {
  const own = await openApp(`/portal/requests/${LEAK.id}`, server());
  expect(await screen.findByText('Booster pump (P-1) · Sample')).toBeInTheDocument();
  own.unmount();

  const { user } = await openApp('/operations/approvals', server());
  await user.click((await rowOf(WAITING.title)).getByRole('button', { name: `Decide on ${WAITING.title}` }));
  const dialog = within(await screen.findByRole('dialog', { name: WAITING.title }));
  expect(dialog.getByText('Booster pump (P-1) · Sample')).toBeInTheDocument();
});

test('the choices for site, place, category and asset name the samples', async () => {
  const app = await openApp('/assets/new', server());
  expect(await choicesOf(app, /^Site/)).toEqual(['Main site · Sample', 'West site']);
  await app.user.click(screen.getByRole('option', { name: 'Main site · Sample', hidden: true }));
  // The floor is real. That it lies in a sample does not make it one.
  expect(await choicesOf(app, /^Location in the site/)).toEqual(['Laboratory · Sample', 'Laboratory › Second floor']);

  await app.user.click(screen.getByRole('combobox', { name: /^Category/ }));
  expect(await screen.findByRole('option', { name: 'Pumps · Sample', hidden: true })).toBeInTheDocument();
  expect(screen.getByRole('option', { name: 'Fans', hidden: true })).toBeInTheDocument();

  await app.user.click(screen.getByRole('combobox', { name: /^Part of/ }));
  expect(await screen.findByRole('option', { name: 'Booster pump (P-1) · Sample', hidden: true })).toBeInTheDocument();
  expect(screen.getByRole('option', { name: 'Pump motor (P-1-M)', hidden: true })).toBeInTheDocument();
});

test('a procedure can be written for a sample category, and the choice says that it is one', async () => {
  const { user } = await openApp('/procedures', server().on({ [`GET ${ORG}/procedures`]: () => list([]) }));
  await user.click(await screen.findByRole('button', { name: 'New procedure' }));
  // The list behind the dialog has a filter with the same name.
  const dialog = within(await screen.findByRole('dialog', { name: 'New procedure' }));
  await user.click(await dialog.findByRole('combobox', { name: /^Category/ }));
  expect(await screen.findByRole('option', { name: 'Pumps · Sample', hidden: true })).toBeInTheDocument();
  expect(screen.getByRole('option', { name: 'Fans', hidden: true })).toBeInTheDocument();
});

test('the places that can hold a location name the samples', async () => {
  const app = await openApp(`/locations/${FLOOR.id}`, server());
  await app.user.click(await screen.findByRole('button', { name: 'Edit' }));
  expect(await choicesOf(app, /^Located in/)).toEqual(['Main site · Sample', 'Main site › Laboratory · Sample']);
});

test('work and plans that start with a sample show it in the chosen asset', async () => {
  const work = await openApp(`/work-orders/new?asset=${BOOSTER.id}`, server());
  expect(await screen.findByRole('button', { name: /Booster pump \(P-1\) · Sample/ })).toBeInTheDocument();
  work.unmount();

  await openApp(`/maintenance/plans/new?asset=${BOOSTER.id}`, server());
  expect(await screen.findByRole('button', { name: /Booster pump \(P-1\) · Sample/ })).toBeInTheDocument();
});

test.each([
  ['work orders', '/work-orders'], ['calendar', '/maintenance/calendar'], ['approvals', '/operations/approvals'], ['activities', '/activity'],
])('the filter for sites names the sample: %s', async (_, address) => {
  const app = await openApp(address, server());
  expect(await choicesOf(app, /^Site/)).toEqual(['Main site · Sample', 'West site']);
});
