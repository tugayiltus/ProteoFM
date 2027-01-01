// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { DEPRECIATION, EVENTS, onAssetLife, PLAIN_PURCHASE, PURCHASE, PUT_BACK, SCENARIO, WARRANTY } from '../../../test/assetLife';
import { BOOSTER, SCRAPPED } from '../../../test/assets';
import { COST_SUMMARY, MANAGING_COSTS, onCosts, SUMMARY_WITHOUT_LABOUR } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';

const ROOT = `/orgs/${NORTH.id}/assets`;
const LIFE = `/assets/${BOOSTER.id}?tab=life`;

const life = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onAssetLife(onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  ...Object.fromEntries([BOOSTER, SCRAPPED].map((asset) => [`GET ${ROOT}/${asset.id}`, () => asset])),
}))).on(more);
const VIEWING = MANAGING_COSTS.filter(({ permission }) => permission === 'ViewAssets');

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('the life shows each step with its days, amount and vendor', async () => {
  await openApp(LIFE, life());
  const table = within(await screen.findByRole('table', { name: 'Steps in the life' }));
  expect(table.getByText('Purchase')).toBeVisible();
  expect(table.getByText(/12,000\.00/)).toBeVisible();
  expect(table.getByText('INV-42')).toBeVisible();
  expect(table.getByText('Jan 1, 2026 to Dec 31, 2027')).toBeVisible();
});

test('without the right to costs there is neither spending nor a calculation', async () => {
  await openApp(LIFE, life({ [`GET ${EVENTS}`]: () => ({ items: [PLAIN_PURCHASE], total: 1 }) }, VIEWING));
  expect(await screen.findByRole('table', { name: 'Steps in the life' })).toBeVisible();
  expect(screen.queryByRole('heading', { name: 'Spending' })).toBeNull();
  expect(screen.queryByRole('heading', { name: 'Loss of value' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add a step' })).toBeNull();
});

test('the spending of the asset says when labour is left out', async () => {
  const server = life({ [`GET ${COST_SUMMARY}`]: () => SUMMARY_WITHOUT_LABOUR });
  await openApp(LIFE, server);
  expect(await screen.findByText('Labour is left out')).toBeVisible();
  expect(server.calls.find(({ route }) => route === `GET ${COST_SUMMARY}`)?.query).toContain(`assetId=${BOOSTER.id}`);
  expect(screen.getByRole('link', { name: 'Show every cost of this asset' })).toHaveAttribute('href', `/costs?asset=${BOOSTER.id}`);
});

test('a warranty is added with its last day and the version of the asset', async () => {
  const add = `POST ${EVENTS}`;
  const server = life({ [add]: () => WARRANTY });
  const app = await openApp(LIFE, server);
  await press(app, 'Add a step');
  const dialog = await dialogOf('Add a step');
  const kind = dialog.getByRole('combobox', { name: /^Step/ });
  await app.user.click(kind);
  // A move, a retirement and putting back into use come only from their own actions.
  expect(await listOf(kind).findAllByRole('option', { hidden: true })).toHaveLength(7);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Warranty', hidden: true }));
  await app.user.type(dialog.getByLabelText(/^First day/), '2028-01-01{Enter}');
  await app.user.type(dialog.getByLabelText(/^Last day/), '2028-12-31{Enter}');
  await app.user.click(dialog.getByRole('button', { name: 'Add a step' }));
  await closed();
  expect(server.sent(add)).toEqual([{ kind: 'Warranty', occurredOn: '2028-01-01', endsOn: '2028-12-31', version: BOOSTER.version }]);
});

test.each(['First day', 'Last day'])('a step with "%s" that cannot be read is not added', async (name) => {
  const add = `POST ${EVENTS}`;
  const server = life({ [add]: () => WARRANTY });
  const app = await openApp(LIFE, server);
  await press(app, 'Add a step');
  const dialog = await dialogOf('Add a step');
  const kind = dialog.getByRole('combobox', { name: /^Step/ });
  await app.user.click(kind);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Warranty', hidden: true }));
  await app.user.type(dialog.getByLabelText(/^First day/), '2028-01-01{Enter}');
  await app.user.type(dialog.getByLabelText(/^Last day/), '2028-12-31{Enter}');
  const day = dialog.getByLabelText<HTMLInputElement>(new RegExp(`^${name}`));
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Add a step' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('an amount needs its currency', async () => {
  const add = `POST ${EVENTS}`;
  const server = life({ [add]: () => PURCHASE });
  const app = await openApp(LIFE, server);
  await press(app, 'Add a step');
  const dialog = await dialogOf('Add a step');
  const kind = dialog.getByRole('combobox', { name: /^Step/ });
  await app.user.click(kind);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Purchase', hidden: true }));
  await app.user.type(dialog.getByLabelText(/^Day/), '2026-12-01{Enter}');
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Amount/ }), '900');
  await app.user.click(dialog.getByRole('button', { name: 'Add a step' }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Currency/ })).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('an asset out of use comes back for a reason', async () => {
  const back = `POST ${PUT_BACK}`;
  const server = life({ [back]: () => ({ ...SCRAPPED, isActive: true }) });
  const app = await openApp(`/assets/${SCRAPPED.id}?tab=life`, server);
  await press(app, 'Put back into use');
  const dialog = await dialogOf('Put back into use');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Repaired');
  await app.user.click(dialog.getByRole('button', { name: 'Put back into use' }));
  await closed();
  expect(server.sent(back)).toEqual([{ version: SCRAPPED.version, reason: 'Repaired' }]);
});

test('the loss of value is marked as a calculation and hides when a number changes', async () => {
  const server = life();
  const app = await openApp(LIFE, server);
  expect(await screen.findByText('A calculation for planning, not accounting')).toBeVisible();
  const price = screen.getByRole('spinbutton', { name: /^Price of the asset/ });
  await app.user.type(price, '12000');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Currency/ }), 'EUR · Euro');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Planned use in months/ }), '48');
  await press(app, 'Calculate');
  expect(await screen.findByRole('table', { name: 'Calculated loss of value' })).toBeVisible();
  const asked = new URLSearchParams(server.calls.find(({ route }) => route === `GET ${DEPRECIATION}`)?.query);
  expect(Object.fromEntries(asked)).toEqual({
    method: 'StraightLine', period: 'Year', cost: '12000', residual: '0', currency: 'EUR', months: '48', startsOn: BOOSTER.installedOn,
  });

  // The table would answer another question now.
  await app.user.type(price, '0');
  await app.user.tab();
  expect(screen.queryByRole('table', { name: 'Calculated loss of value' })).toBeNull();
});

test('a wrong number of the calculation is said beside its field', async () => {
  let answer: Handler = () => problem(400, 'validation.failed', { errors: { residual: ['not_supported'] } });
  const app = await openApp(LIFE, life({ [`GET ${DEPRECIATION}`]: (...call) => answer(...call) }));
  await app.user.type(await screen.findByRole('spinbutton', { name: /^Price of the asset/ }), '100');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Currency/ }), 'EUR · Euro');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Planned use in months/ }), '12');
  await press(app, 'Calculate');
  const residual = screen.getByRole('spinbutton', { name: /^Value at the end/ });
  await waitFor(() => expect(residual).toBeInvalid());
  answer = () => SCENARIO;
  await press(app, 'Calculate');
  expect(await screen.findByText(/^Calculated value on Dec 27, 2026/)).toBeVisible();
});

test('a day that cannot be read stops the calculation', async () => {
  const server = life();
  const app = await openApp(LIFE, server);
  await app.user.type(await screen.findByRole('spinbutton', { name: /^Price of the asset/ }), '100');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Currency/ }), 'EUR · Euro');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Planned use in months/ }), '12');
  const day = screen.getByLabelText<HTMLInputElement>(/^Counted from/);
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await press(app, 'Calculate');
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.calls.filter(({ route }) => route === `GET ${DEPRECIATION}`)).toEqual([]);
});
