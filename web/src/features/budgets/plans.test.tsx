// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { ANNUAL_BUDGETS, FIRST_DRAFT, onAnnualBudgets, YEAR_PLAN } from '../../../test/annualBudgets';
import { ELECTRIC_BUDGET, MANAGING_COSTS, onCosts, READING_COSTS } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';

const plans = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onAnnualBudgets(onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: [], total: 0 }),
}))).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const ADD = `POST ${ANNUAL_BUDGETS}`;
const lineOf = (number: number) => within(screen.getByRole('group', { name: `Line ${number}` }));
const save = (app: App) => app.user.click(screen.getByRole('button', { name: 'Save draft' }));

/** Chooses in a list without a search. */
async function choose(app: App, line: number, field: RegExp, option: string) {
  const selector = lineOf(line).getByRole('combobox', { name: field });
  await app.user.click(selector);
  await app.user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

async function fillLine(app: App, line: number, kind: string, amount: string) {
  await chooseEntry(app.user, lineOf(line).getByRole('button', { name: /^Site/ }), SITE.name);
  await choose(app, line, /^Kind of cost/, kind);
  await app.user.type(lineOf(line).getByRole('spinbutton', { name: /^Amount/ }), amount);
}

async function fillHead(app: App) {
  await app.user.type(await screen.findByRole('spinbutton', { name: /^Year/ }), '2028');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
}

test('the budgets of the departments stay the first thing, and the annual plans stand beside them', async () => {
  const app = await openApp('/budgets', plans());
  expect(await screen.findByRole('table', { name: 'Budgets' })).toBeVisible();
  expect(screen.getByText(ELECTRIC_BUDGET.departmentName)).toBeVisible();

  await app.user.click(screen.getByRole('tab', { name: 'Annual plans' }));
  expect(await screen.findByRole('table', { name: 'Annual plans' })).toBeVisible();
  expect(app.address()).toBe('/budgets?tab=annual');

  await app.user.click(screen.getByRole('tab', { name: 'Budgets of the departments' }));
  expect(await screen.findByRole('table', { name: 'Budgets' })).toBeVisible();
});

test('a plan shows its year, currency, sites, state and planned total', async () => {
  await openApp('/budgets?tab=annual', plans());
  const table = within(await screen.findByRole('table', { name: 'Annual plans' }));
  const approved = within(table.getByRole('row', { name: /2027/ }));
  expect(approved.getByText('TRY', { exact: true })).toBeVisible();
  expect(await approved.findByText(`${SITE.name}, ${OTHER_SITE.name}`)).toBeVisible();
  expect(approved.getByText('Approved')).toBeVisible();
  expect(approved.getByText('Draft')).toBeVisible();
  expect(approved.getByText(/TRY\s100,000\.00/)).toBeVisible();

  // Nothing counts yet, so the amount of the draft must not look like a plan.
  const draft = within(table.getByRole('row', { name: /2028/ }));
  expect(draft.getByText('€5,000.00')).toBeVisible();
  expect(draft.getByText('Not approved yet')).toBeVisible();
  expect(draft.queryByText('Approved')).toBeNull();
});

test('the year and the site stand in the address and reach the server', async () => {
  const server = plans();
  const app = await openApp(`/budgets?tab=annual&site=${SITE.id}`, server);
  await app.user.type(await screen.findByRole('spinbutton', { name: 'Year' }), '2027');
  await app.user.tab();
  await waitFor(() => expect(app.address()).toBe(`/budgets?tab=annual&site=${SITE.id}&year=2027`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(`GET ${ANNUAL_BUDGETS}`).at(-1)))).toMatchObject({ year: '2027', facilityId: SITE.id }));
});

test('a new plan names a month only where one was chosen', async () => {
  const server = plans({ [ADD]: () => FIRST_DRAFT });
  const app = await openApp('/budgets/annual/new', server);
  await fillHead(app);
  expect(screen.getByText('An amount without a month is spread evenly over the twelve months.')).toBeVisible();
  await fillLine(app, 1, 'Labour', '12000');
  await app.user.click(screen.getByRole('button', { name: 'Add a line' }));
  await fillLine(app, 2, 'Parts', '500.5');
  await choose(app, 2, /^Month/, 'March');
  await save(app);
  await waitFor(() => expect(server.sent(ADD)).toEqual([{
    year: 2028, currency: 'TRY', lines: [
      { facilityId: SITE.id, kind: 'Labour', month: null, amount: 12_000 },
      { facilityId: SITE.id, kind: 'Part', month: 3, amount: 500.5 },
    ],
  }]));
  await waitFor(() => expect(app.address()).toBe(`/budgets/annual/${FIRST_DRAFT.id}`));
  expect(await screen.findByText(/^Version 1, Draft\. Nothing is approved yet/)).toBeVisible();
});

test('an empty line stops the plan', async () => {
  const server = plans();
  const app = await openApp('/budgets/annual/new', server);
  await fillHead(app);
  await save(app);
  await waitFor(() => expect(lineOf(1).getByRole('spinbutton', { name: /^Amount/ })).toBeInvalid());
  expect(server.sent(ADD)).toEqual([]);
});

test('a refusal keeps the entries, and the wrong line says what is wrong', async () => {
  let answer = problem(409, 'annual_budget.overlaps');
  const server = plans({ [ADD]: () => answer });
  const app = await openApp('/budgets/annual/new', server);
  await fillHead(app);
  await fillLine(app, 1, 'Labour', '12000');
  await app.user.click(screen.getByRole('button', { name: 'Add a line' }));
  await fillLine(app, 2, 'Labour', '100');
  await save(app);
  expect(await screen.findByText('One of these sites already has a plan for this year and this currency.')).toBeVisible();

  answer = problem(400, 'validation.failed', { errors: { 'lines[1].month': ['not_supported'], year: ['not_supported'] } });
  await save(app);
  await waitFor(() => expect(lineOf(2).getByRole('combobox', { name: /^Month/ })).toBeInvalid());
  expect(lineOf(1).getByRole('combobox', { name: /^Month/ })).toBeValid();
  expect(lineOf(2).getAllByText(/^This site already has an amount for this kind in this month\./)[0]).toBeInTheDocument();
  expect(screen.getAllByText('Enter a year from 2000 to 2999.')[0]).toBeInTheDocument();
  expect(lineOf(1).getByRole('spinbutton', { name: /^Amount/ })).toHaveValue('12000');
});

test('whoever only reads costs sees the plans and no way to add one', async () => {
  await openApp('/budgets?tab=annual', plans({}, READING_COSTS));
  expect(await screen.findByRole('table', { name: 'Annual plans' })).toBeVisible();
  expect(screen.getByRole('row', { name: new RegExp(YEAR_PLAN.year.toString()) })).toBeVisible();
  expect(screen.getByRole('link', { name: '2027' })).toHaveAttribute('href', `/budgets/annual/${YEAR_PLAN.id}`);
  expect(screen.queryByRole('link', { name: 'New annual plan' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'New annual plan' })).toBeNull();
});
