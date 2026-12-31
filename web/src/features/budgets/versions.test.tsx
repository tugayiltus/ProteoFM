// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { ANNUAL_BUDGETS, APPROVED, DRAFT, DRAFT_LINES, FIRST_DRAFT, onAnnualBudgets, YEAR, YEAR_PLAN } from '../../../test/annualBudgets';
import { MANAGING_COSTS, onCosts, READING_COSTS } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { foldedOf } from './planContent';

const VERSIONS = `/budgets/annual/${YEAR_PLAN.id}?tab=versions`;
const EDIT = `/budgets/annual/${YEAR_PLAN.id}/edit`;
const WRITE = `PUT ${YEAR}/draft`;
const APPROVE = `POST ${YEAR}/approve`;
const LIST = `GET ${ANNUAL_BUDGETS}`;
const plan = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onAnnualBudgets(onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);
const listed = (budget: typeof YEAR_PLAN) => ({ [LIST]: () => ({ items: [FIRST_DRAFT, budget], total: 2 }) });

type App = Awaited<ReturnType<typeof openApp>>;
const lineOf = (number: number) => within(screen.getByRole('group', { name: `Line ${number}` }));
const amountOf = (number: number) => lineOf(number).getByRole('spinbutton', { name: /^Amount/ });
const opened = () => screen.findByRole('group', { name: 'Line 1' });
const save = (app: App) => app.user.click(screen.getByRole('button', { name: 'Save draft' }));

async function changeAmount(app: App, line: number, amount: string) {
  await app.user.clear(amountOf(line));
  await app.user.type(amountOf(line), amount);
  await app.user.tab();
}

test('each version can be read with its reason, its dates and its amounts', async () => {
  const app = await openApp(VERSIONS, plan({}, READING_COSTS));
  const versions = within(await screen.findByRole('table', { name: 'Versions' }));
  const draft = within(versions.getByRole('row', { name: /Version 2/ }));
  expect(draft.getByText('Draft')).toBeVisible();
  expect(draft.getByText('A second pump')).toBeVisible();
  const approved = within(versions.getByRole('row', { name: /Version 1/ }));
  expect(approved.getByText('The first version')).toBeVisible();
  expect(approved.getByText(/^Approved on /)).toBeVisible();

  // An amount that is spread evenly stands in one line, as somebody has typed it.
  const amounts = within(await screen.findByRole('table', { name: 'Amounts of version 2' }));
  const labour = within(amounts.getByRole('row', { name: /Labour/ }));
  expect(labour.getByText('The whole year')).toBeVisible();
  expect(labour.getByText(/^TRY\s12,000\.00$/)).toBeVisible();
  expect(within(amounts.getByRole('row', { name: /Parts/ })).getByText('March')).toBeVisible();

  await app.user.click(versions.getByRole('link', { name: 'Version 1' }));
  expect(await screen.findByRole('table', { name: 'Amounts of version 1' })).toBeVisible();
  expect(app.address()).toBe(`${VERSIONS}&version=1`);
  expect(screen.queryByRole('link', { name: 'Change the draft' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Approve version 2' })).toBeNull();
});

test('only the spread of one amount becomes one line', () => {
  const months = (amounts: number[]) => amounts.map((amount, index) => ({ facilityId: SITE.id, kind: 'Other' as const, month: index + 1, amount }));
  // 100 in twelve parts: the server rounds the sum up to each month, so the parts differ by a cent.
  const hundred = [8.33, 8.34, 8.33, 8.33, 8.34, 8.33, 8.33, 8.34, 8.33, 8.33, 8.34, 8.33];
  expect(foldedOf(months(hundred))).toEqual([{ facilityId: SITE.id, kind: 'Other', month: null, amount: 100 }]);
  const uneven = months([8.34, 8.33, ...hundred.slice(2)]);
  expect(foldedOf(uneven)).toEqual(uneven);
  expect(foldedOf(months([50, 50]))).toHaveLength(2);
});

test('the draft is changed with its reason and with the version that the person has read', async () => {
  const server = plan({ [WRITE]: () => YEAR_PLAN });
  const app = await openApp(EDIT, server);
  await opened();
  expect(screen.getByRole('textbox', { name: /^Reason/ })).toHaveValue('A second pump');
  await changeAmount(app, 1, '24000');
  await save(app);
  await waitFor(() => expect(server.sent(WRITE)).toEqual([{
    version: 3, reason: 'A second pump', lines: [
      { facilityId: SITE.id, kind: 'Labour', month: null, amount: 24_000 },
      { facilityId: SITE.id, kind: 'Part', month: 3, amount: 108_000 },
    ],
  }]));
  await waitFor(() => expect(app.address()).toBe(VERSIONS));
});

test('a change of an approved plan starts a new version and asks for its reason', async () => {
  const server = plan({ [WRITE]: () => YEAR_PLAN, ...listed({ ...YEAR_PLAN, versions: [APPROVED] }) });
  const app = await openApp(EDIT, server);
  await opened();
  expect(screen.getByText('Saving starts a new version')).toBeVisible();
  await save(app);
  const reason = screen.getByRole('textbox', { name: /^Reason/ });
  await waitFor(() => expect(reason).toBeInvalid());
  expect(server.sent(WRITE)).toEqual([]);
  await app.user.type(reason, 'A second pump');
  await save(app);
  await waitFor(() => expect(server.sent(WRITE)).toMatchObject([{ version: 3, reason: 'A second pump' }]));
});

test('when somebody else was faster, nothing that was typed is lost', async () => {
  let version = 3;
  const server = plan({
    [LIST]: () => ({ items: [{ ...YEAR_PLAN, version }], total: 1 }),
    [WRITE]: () => (version === 3 ? problem(409, 'version.conflict') : YEAR_PLAN),
  });
  const app = await openApp(EDIT, server);
  await opened();
  await changeAmount(app, 1, '24000');
  await app.user.click(screen.getByRole('button', { name: 'Remove line 2' }));
  await save(app);
  const keep = await screen.findByRole('button', { name: 'Keep my entries and go on' });
  version = 4;
  await app.user.click(keep);
  expect(await screen.findByText('Your entries are kept')).toBeVisible();
  expect(amountOf(1)).toHaveValue('24000');
  expect(screen.queryByRole('group', { name: 'Line 2' })).toBeNull();
  await save(app);
  await waitFor(() => expect(server.sent(WRITE).at(-1)).toEqual({
    version: 4, reason: 'A second pump', lines: [{ facilityId: SITE.id, kind: 'Labour', month: null, amount: 24_000 }],
  }));
});

test('a site that already has a plan is refused and the entries stay', async () => {
  const app = await openApp(EDIT, plan({ [WRITE]: () => problem(409, 'annual_budget.overlaps') }));
  await opened();
  await changeAmount(app, 1, '24000');
  await save(app);
  expect(await screen.findByText('One of these sites already has a plan for this year and this currency.')).toBeVisible();
  expect(amountOf(1)).toHaveValue('24000');
});

test('a draft counts only after a confirmation', async () => {
  let budget = YEAR_PLAN;
  const server = plan({
    [LIST]: () => ({ items: [budget], total: 1 }),
    [APPROVE]: () => {
      budget = { ...YEAR_PLAN, version: 4, planned: 120_000, versions: [{ ...DRAFT, state: 'Approved' }, { ...APPROVED, state: 'Replaced' }] };
      return budget;
    },
  });
  const app = await openApp(VERSIONS, server);
  await app.user.click(await screen.findByRole('button', { name: 'Approve version 2' }));
  const dialog = within(await screen.findByRole('alertdialog'));
  expect(dialog.getByText(/^Version 2 with TRY\s120,000\.00 counts from now on\./)).toBeVisible();
  expect(server.sent(APPROVE)).toEqual([]);
  await app.user.click(dialog.getByRole('button', { name: 'Approve version 2' }));
  await waitFor(() => expect(server.sent(APPROVE)).toEqual([{ version: 3 }]));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Approve version 2' })).toBeNull());
  expect(within(screen.getByRole('row', { name: /Version 1/ })).getByText('Replaced')).toBeVisible();
  // The button has gone with the draft. The keyboard goes on at the versions.
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Versions' })).toHaveFocus());
});

test('a draft that somebody else has already approved says so, also when its button is gone', async () => {
  let budget = YEAR_PLAN;
  const app = await openApp(VERSIONS, plan({
    [LIST]: () => ({ items: [budget], total: 1 }),
    [APPROVE]: () => {
      budget = { ...YEAR_PLAN, version: 4, versions: [APPROVED] };
      return problem(409, 'annual_budget.no_draft');
    },
  }));
  await app.user.click(await screen.findByRole('button', { name: 'Approve version 2' }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Approve version 2' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Approve version 2' })).toBeNull());
  expect(await screen.findByText('This plan has no draft. Change the plan first.')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Write a new version' })).toHaveAttribute('href', EDIT);
});

test('the lines of a draft fit what the plan holds', () => {
  expect(foldedOf(DRAFT_LINES).reduce((sum, { amount }) => sum + amount, 0)).toBe(YEAR_PLAN.versions[0]?.planned);
});
