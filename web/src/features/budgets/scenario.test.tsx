// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { COMPARED, onAnnualBudgets, onScenario, PLAIN_SCENARIO, SCENARIO } from '../../../test/annualBudgets';
import { onCosts, PLANNING_COSTS, READING_COSTS } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { ACTIVE_PLAN, onMaintenance } from '../../../test/maintenance';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';

const ASK = `GET ${SCENARIO}`;
const DAYS = 'from=2027-02-01&to=2028-01-31';
const PAGE = `/budgets/scenario?${DAYS}`;
const COMPARING = `${PAGE}&plan=${ACTIVE_PLAN.id}&every=4&unit=Month`;
const planning = (more: Record<string, Handler | Reply> = {}, permissions = PLANNING_COSTS) => onScenario(onMaintenance(onAnnualBudgets(onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))))).on(more);
const lastQuestion = (server: FakeApi) => Object.fromEntries(new URLSearchParams(server.asked(ASK).at(-1)));

test('the days, the site, the plan and the other distance stand in the address and go to the server', async () => {
  const server = planning();
  await openApp(`${COMPARING}&site=${SITE.id}`, server);
  expect(await screen.findByRole('table', { name: 'Both distances' })).toBeVisible();
  expect(lastQuestion(server)).toEqual({
    from: '2027-02-01', to: '2028-01-31', facilityId: SITE.id, planId: ACTIVE_PLAN.id, every: '4', unit: 'Month',
  });
});

test('three and four months are compared over the same days, and the difference is said in words', async () => {
  await openApp(COMPARING, planning());
  const both = within(await screen.findByRole('table', { name: 'Both distances' }));
  const now = within(both.getByRole('row', { name: /3 months/ }));
  expect(now.getByText('As the plan is now')).toBeVisible();
  expect(now.getByText('4')).toBeVisible();
  expect(now.getByText(/^TRY\s4,000\.00$/)).toBeVisible();
  const tried = within(both.getByRole('row', { name: /4 months/ }));
  expect(tried.getByText('3')).toBeVisible();
  expect(tried.getByText(/^TRY\s3,000\.00$/)).toBeVisible();
  expect(screen.getByText('1 work fewer')).toBeVisible();
  expect(screen.getByText(/^TRY\s1,000\.00 less$/)).toBeVisible();
  expect(screen.getByText('A scenario changes no plan')).toBeVisible();
});

test('a plan and its distance are chosen on the page, and half a question compares nothing', async () => {
  const server = planning();
  const app = await openApp(PAGE, server);
  await screen.findByRole('table', { name: 'Maintenance of the period' });
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Maintenance plan/ }), `Check the pump · ${ACTIVE_PLAN.asset.name}`);
  expect(app.address()).toBe(`${PAGE}&plan=${ACTIVE_PLAN.id}`);
  expect(lastQuestion(server)).toEqual({ from: '2027-02-01', to: '2028-01-31' });
  expect(screen.queryByRole('table', { name: 'Both distances' })).toBeNull();

  await app.user.type(screen.getByRole('spinbutton', { name: 'Length of the interval' }), '4');
  await app.user.tab();
  expect(await screen.findByRole('table', { name: 'Both distances' })).toBeVisible();
  expect(lastQuestion(server)).toMatchObject({ planId: ACTIVE_PLAN.id, every: '4', unit: 'Month' });
  // Trying writes nothing.
  expect(server.calls.filter(({ route }) => /^(PUT|POST|DELETE) .*(maintenance-plans|annual-budgets|budget-scenarios)/.test(route))).toEqual([]);
});

test('a distance that no plan can have is refused at the field', async () => {
  const server = planning();
  await openApp(COMPARING.replace('every=4', 'every=400'), server);
  await screen.findByRole('table', { name: 'Maintenance of the period' });
  expect(screen.getByRole('spinbutton', { name: 'Length of the interval' })).toBeInvalid();
  expect(server.asked(ASK).join()).not.toContain('every');
});

test('currencies are never added, and a plan without closed work has no cost instead of 0', async () => {
  await openApp(PAGE, planning());
  const plans = within(await screen.findByRole('table', { name: 'Maintenance of the period' }));
  const unknown = within(plans.getByRole('row', { name: /Clean the tank/ }));
  expect(unknown.getByText('Not known yet')).toBeVisible();
  expect(unknown.queryByText(/0\.00/)).toBeNull();
  const earlier = within(screen.getByRole('table', { name: 'Spent a year before' }));
  expect(earlier.getByText(/^TRY\s2,500\.00$/)).toBeVisible();
  expect(earlier.getByText(/^€90\.00$/)).toBeVisible();
});

test('a comparison without known costs says so, and so does missing labour', async () => {
  const comparison = {
    ...COMPARED, worksDifference: 0, costDifference: [], current: { ...COMPARED.current, costs: [] }, alternative: { ...COMPARED.alternative, costs: [] },
  };
  await openApp(COMPARING, planning({ [ASK]: () => ({ ...PLAIN_SCENARIO, comparison, isWithoutLabour: true }) }));
  await screen.findByRole('table', { name: 'Both distances' });
  expect(screen.getByText('As many works as now')).toBeVisible();
  expect(screen.getByText('The costs leave out labour that you may not see.')).toBeVisible();
});

test('a period that is too long is explained at its end', async () => {
  await openApp(PAGE.replace('2028-01-31', '2029-01-31'), planning({
    [ASK]: () => problem(400, 'validation.failed', { errors: { to: ['maintenance.range'] } }),
  }));
  await waitFor(() => expect(screen.getByLabelText(/^Last day/)).toBeInvalid());
});

test('the scenario is offered only to a person who plans the maintenance and sees the costs', async () => {
  await openApp('/budgets', planning());
  expect(await screen.findByRole('link', { name: 'Maintenance scenario' })).toHaveAttribute('href', '/budgets/scenario');
});

test('a person who only reads costs is not led to the scenario', async () => {
  await openApp('/budgets', planning({}, READING_COSTS));
  await screen.findByRole('heading', { level: 1, name: 'Budgets' });
  expect(screen.queryByRole('link', { name: 'Maintenance scenario' })).toBeNull();
});
