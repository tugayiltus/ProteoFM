// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { COST_SUMMARY, COSTS, CRANE, FILTER, LABOUR, MANAGING_COSTS, onCosts, READING_COSTS, SUMMARY_WITHOUT_LABOUR } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { COMPLETED, SUBMITTED } from '../../../test/vendors';
import { JOB, sideRoutes } from '../../../test/workOrders';
import { priceOfHours } from './costs';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const none = () => ({ items: [], total: 0 });

const work = (more: Record<string, Handler | Reply> = {}, permissions = READING_COSTS) => onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET ${ONE}`]: () => JOB,
  [`GET ${ONE}/history`]: none,
  [`GET ${ONE}/time-entries`]: none,
  [`GET ${ONE}/files`]: none,
  ...sideRoutes(ONE),
})).on({ [`GET ${COSTS}`]: () => ({ items: [LABOUR, FILTER, CRANE], total: 3, isWithoutLabour: false }), ...more });

test('a work order shows time, parts and extra costs as lines of their own', async () => {
  await openApp(`/work-orders/${JOB.id}`, work());
  const lines = within(await screen.findByRole('table', { name: 'Costs' }));
  expect(lines.getByText('120 min at TRY 300.00 an hour')).toBeVisible();
  expect(lines.getByText('1 at TRY 500.00 per unit')).toBeVisible();
  expect(lines.getByText('Crane for one day')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Every cost of this work' })).toHaveAttribute('href', `/costs?work=${JOB.id}`);
});

test('labour that the reader may not see is named as left out', async () => {
  await openApp(`/work-orders/${JOB.id}`, work({
    [`GET ${COSTS}`]: () => ({ items: [FILTER], total: 1, isWithoutLabour: true }),
    [`GET ${COST_SUMMARY}`]: () => SUMMARY_WITHOUT_LABOUR,
  }));
  const lines = within(await screen.findByRole('table', { name: 'Costs' }));
  expect(await screen.findByText('Labour is left out')).toBeVisible();
  expect(lines.queryByText(/an hour/)).toBeNull();
});

test('without the right to costs the work order asks for none and shows none', async () => {
  const server = work({}, READING_COSTS.filter(({ permission }) => permission !== 'ViewStockCosts'));
  await openApp(`/work-orders/${JOB.id}`, server);
  await screen.findByRole('heading', { name: 'Comments' });
  expect(screen.queryByRole('heading', { name: 'Costs' })).toBeNull();
  expect(server.calls.some(({ route }) => route.startsWith(`GET ${COSTS}`))).toBe(false);
});

const ADD = `POST ${COSTS}`;
const JOBS = `GET ${ONE}/vendor-jobs`;
const SECOND = { ...COMPLETED, id: '0199b3a0-0000-7000-8000-00000000f499', instructions: 'Clean the filter.' };

/** Opens the dialog and fills in what hours and an invoice have in common. */
async function openService(server: FakeApi) {
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Add outside service' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add outside service' }));
  await chooseEntry(user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  await user.type(dialog.getByLabelText(/^Day/), '2026-12-26{Enter}');
  await user.type(dialog.getByRole('textbox', { name: /^What was it for/ }), 'New seal');
  const send = () => user.click(dialog.getByRole('button', { name: 'Add outside service' }));
  return { user, dialog, send };
}

test('the hours of a vendor are sent with the job, the price of an hour and the amount that comes out', async () => {
  const server = work({ [JOBS]: () => [SUBMITTED], [ADD]: () => CRANE }, MANAGING_COSTS);
  const { user, dialog, send } = await openService(server);
  await user.type(dialog.getByRole('spinbutton', { name: /^Working time/ }), '90');
  await user.type(dialog.getByRole('spinbutton', { name: /^Price of one hour/ }), '300');
  await user.tab();
  expect(await dialog.findByText('Amount: TRY 450.00')).toBeVisible();
  await send();
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(server.sent(ADD)).toEqual([{
    facilityId: JOB.facilityId, workOrderId: JOB.id, kind: 'OutsideService', vendorId: SUBMITTED.vendor.id, vendorJobId: SUBMITTED.id,
    costOn: '2026-12-26', currency: 'TRY', description: 'New seal', amount: 450, minutes: 90, hourlyRate: 300,
  }]);
});

test('an invoice names its job but no hours, and a job that is already counted is refused with a reason', async () => {
  const server = work({ [JOBS]: () => [SECOND, SUBMITTED], [ADD]: () => problem(409, 'cost.already_counted') }, MANAGING_COSTS);
  const { user, dialog, send } = await openService(server);
  const job = dialog.getByRole('combobox', { name: /^Job of the vendor/ });
  await user.click(job);
  await user.click(await listOf(job).findByRole('option', { name: `${SUBMITTED.vendor.name} · ${SUBMITTED.instructions}`, hidden: true }));
  const basis = dialog.getByRole('combobox', { name: /^How is it charged/ });
  await user.click(basis);
  await user.click(await listOf(basis).findByRole('option', { name: 'By invoice', hidden: true }));
  expect(dialog.queryByRole('spinbutton', { name: /^Working time/ })).toBeNull();
  await user.type(dialog.getByRole('spinbutton', { name: /^Amount/ }), '450');
  await send();
  expect((await dialog.findAllByText('The cost of this job of a vendor is already counted.'))[0]).toBeVisible();
  const [sent] = server.sent(ADD);
  expect(sent).toMatchObject({ vendorJobId: SUBMITTED.id, amount: 450 });
  expect(sent).not.toHaveProperty('minutes');
  expect(sent).not.toHaveProperty('hourlyRate');
});

test('without a time nothing is sent', async () => {
  const server = work({ [JOBS]: () => [SUBMITTED] }, MANAGING_COSTS);
  const { dialog, send } = await openService(server);
  await send();
  await waitFor(() => expect(dialog.getByRole('spinbutton', { name: /^Working time/ })).toBeInvalid());
  expect(server.sent(ADD)).toEqual([]);
});

test('an outside service can be added neither without a job nor without the right to write costs', async () => {
  await openApp(`/work-orders/${JOB.id}`, work({ [JOBS]: () => [SUBMITTED] }));
  await screen.findByRole('table', { name: 'Costs' });
  expect(screen.queryByRole('button', { name: 'Add outside service' })).toBeNull();
});

test('hours from outside show their time and price like labour', async () => {
  await openApp(`/work-orders/${JOB.id}`, work({
    [`GET ${COSTS}`]: () => ({ items: [{ ...CRANE, minutes: 90, unitPrice: 300, amount: 450 }], total: 1, isWithoutLabour: false }),
  }));
  expect(within(await screen.findByRole('table', { name: 'Costs' })).getByText('90 min at TRY 300.00 an hour')).toBeVisible();
});

test.each([[90, 300, 450], [1, 0.3, 0.01], [50, 99.99, 83.33], [7, 1.1, 0.13], [20, 0.015, 0.01]])('%i minutes at %d an hour cost %d', (minutes, rate, amount) => {
  expect(priceOfHours(minutes, rate)).toBe(amount);
});
