// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import {
  BUDGET_WITHOUT_LABOUR, BUDGETS, ELECTRIC_BUDGET, MANAGING_COSTS, onCosts, RATES, READING_COSTS, SITE_RATE,
} from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { DEPARTMENTS, ELECTRIC } from '../../../test/teams';

const costs = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('a rate shows every digit that was entered', async () => {
  await openApp('/costs/rates', costs({ [`GET ${RATES}`]: () => ({ items: [{ ...SITE_RATE, hourlyRate: 12.3456 }], total: 1 }) }));
  expect(within(await screen.findByRole('table', { name: 'Hourly rates' })).getByText('TRY 12.3456')).toBeVisible();
});

test('the list of rates keeps the old ones and marks the one that counts today', async () => {
  await openApp('/costs/rates', costs());
  const table = within(await screen.findByRole('table', { name: 'Hourly rates' }));
  expect(table.getByText('TRY 420.00')).toBeVisible();
  expect(table.getByText('TRY 300.00')).toBeVisible();
  const earlier = within(table.getByRole('row', { name: /TRY\s250\.00/ }));
  expect(earlier.queryByText('Counts today')).toBeNull();
  expect(table.getAllByText('Counts today')).toHaveLength(2);
});

test('a new rate of a site counts from a day on', async () => {
  const add = `POST ${RATES}`;
  const server = costs({ [add]: () => SITE_RATE });
  const app = await openApp('/costs/rates', server);
  await press(app, 'Add a rate');
  const dialog = await dialogOf('Add a rate');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Price of one hour/ }), '330.5');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  await app.user.click(dialog.getByRole('button', { name: 'Add a rate' }));
  // Without its first day the rate is none.
  expect(server.sent(add)).toEqual([]);

  await app.user.type(dialog.getByLabelText(/^Counts from/), '2027-01-01{Enter}');
  await app.user.click(dialog.getByRole('button', { name: 'Add a rate' }));
  await closed();
  expect(server.sent(add)).toEqual([{ facilityId: SITE.id, hourlyRate: 330.5, currency: 'TRY', startsOn: '2027-01-01' }]);
});

test('a first day that cannot be read stops the rate', async () => {
  const add = `POST ${RATES}`;
  const server = costs({ [add]: () => SITE_RATE });
  const app = await openApp('/costs/rates', server);
  await press(app, 'Add a rate');
  const dialog = await dialogOf('Add a rate');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Price of one hour/ }), '330.5');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  const day = dialog.getByLabelText<HTMLInputElement>(/^Counts from/);
  await app.user.type(day, '2027-01-01{Enter}');
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Add a rate' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('whoever keeps the costs of one site is offered only the rate of a site', async () => {
  const permissions = MANAGING_COSTS.map((scope) => (scope.permission === 'ManageCosts' ? { ...scope, facilityIds: [SITE.id] } : scope));
  const app = await openApp('/costs/rates', costs({}, permissions));
  await press(app, 'Add a rate');
  const owner = (await dialogOf('Add a rate')).getByRole('combobox', { name: /^Rate of/ });
  await app.user.click(owner);
  expect(await listOf(owner).findAllByRole('option', { hidden: true })).toHaveLength(1);
});

test('a budget stands beside the real spending and says when more was spent', async () => {
  const app = await openApp('/budgets', costs());
  const table = within(await screen.findByRole('table', { name: 'Budgets' }));
  expect(table.getByText('TRY 1,350.00')).toBeVisible();
  expect(table.getByText('-TRY 150.00')).toBeVisible();
  expect(table.getByText('More than planned')).toBeVisible();
  expect(table.getByText('There are costs in other currencies too.')).toBeVisible();
  await press(app, 'Earlier plans');
  expect(await table.findByText(/^2\. TRY 1,200\.00 .* A second pump$/)).toBeVisible();
});

test('what is left is explained and never shown as zero when labour is left out', async () => {
  await openApp('/budgets', costs({ [`GET ${BUDGETS}`]: () => ({ items: [BUDGET_WITHOUT_LABOUR], total: 1 }) }, READING_COSTS));
  const table = within(await screen.findByRole('table', { name: 'Budgets' }));
  expect(table.getByText('Not shown, because you may not see all labour')).toBeVisible();
  expect(table.getByText('Sum without all labour')).toBeVisible();
  expect(table.queryByText(/\D0\.00/)).toBeNull();
  expect(screen.queryByRole('button', { name: /^(Add|Change)/ })).toBeNull();
});

test('a budget is added for a department, and an overlap stays in the dialog', async () => {
  const add = `POST ${BUDGETS}`;
  let answer: Handler = () => problem(409, 'budget.overlaps');
  const server = costs({ [add]: (...call) => answer(...call) });
  const app = await openApp('/budgets', server);
  await press(app, 'Add a budget');
  const dialog = await dialogOf('Add a budget');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Department/ }), 'Operations › Electric');
  await app.user.type(dialog.getByLabelText(/^First day/), '2027-01-01{Enter}');
  await app.user.type(dialog.getByLabelText(/^Last day/), '2027-12-31{Enter}');
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Planned/ }), '5000');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  await app.user.click(dialog.getByRole('button', { name: 'Add a budget' }));
  expect((await dialog.findAllByText('This department already has a budget for part of this time.'))[0]).toBeVisible();

  answer = () => ELECTRIC_BUDGET;
  await app.user.click(dialog.getByRole('button', { name: 'Add a budget' }));
  await closed();
  expect(server.sent(add).at(-1)).toEqual({
    facilityId: SITE.id, departmentId: ELECTRIC.id, startsOn: '2027-01-01', endsOn: '2027-12-31', amount: 5000, currency: 'TRY',
  });
});

test.each(['First day', 'Last day'])('a budget with "%s" that cannot be read is not added', async (name) => {
  const add = `POST ${BUDGETS}`;
  const server = costs({ [add]: () => ELECTRIC_BUDGET });
  const app = await openApp('/budgets', server);
  await press(app, 'Add a budget');
  const dialog = await dialogOf('Add a budget');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Department/ }), 'Operations › Electric');
  await app.user.type(dialog.getByLabelText(/^First day/), '2027-01-01{Enter}');
  await app.user.type(dialog.getByLabelText(/^Last day/), '2027-12-31{Enter}');
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Planned/ }), '5000');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  const day = dialog.getByLabelText<HTMLInputElement>(new RegExp(`^${name}`));
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Add a budget' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('a new plan with an amount that is no number is not saved', async () => {
  const change = `PUT ${BUDGETS}/${ELECTRIC_BUDGET.id}`;
  const server = costs({ [change]: () => ELECTRIC_BUDGET });
  const app = await openApp('/budgets', server);
  await press(app, `Change the plan of ${ELECTRIC.name}`);
  const dialog = await dialogOf('Change the plan');
  const planned = dialog.getByRole<HTMLInputElement>('spinbutton', { name: /^Planned/ });
  await app.user.type(planned, 'ten', { initialSelectionStart: 0, initialSelectionEnd: planned.value.length });
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The crane was dear');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(planned).toBeInvalid());
  expect(server.sent(change)).toEqual([]);
});

test('a new plan needs a reason and carries the version', async () => {
  const change = `PUT ${BUDGETS}/${ELECTRIC_BUDGET.id}`;
  const server = costs({ [change]: () => ELECTRIC_BUDGET });
  const app = await openApp('/budgets', server);
  await press(app, `Change the plan of ${ELECTRIC.name}`);
  const dialog = await dialogOf('Change the plan');
  const planned = dialog.getByRole('spinbutton', { name: /^Planned/ });
  await app.user.clear(planned);
  await app.user.type(planned, '1500');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(change)).toEqual([]);

  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The crane was dear');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await closed();
  expect(server.sent(change)).toEqual([{ amount: 1500, reason: 'The crane was dear', version: 2 }]);
});
