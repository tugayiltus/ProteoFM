// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { HALF_ACCEPTED, MOVE, onAssetLife, REFUSED_MOVE, TRANSFERS } from '../../../test/assetLife';
import { BOOSTER } from '../../../test/assets';
import { MANAGING_COSTS, onCosts } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';

const ACCEPT = `POST ${TRANSFERS}/${MOVE.id}/accept`;

const moves = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onAssetLife(onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);
const managing = (site: string) => MANAGING_COSTS.map((scope) => (
  scope.permission === 'ManageAssets' ? { ...scope, facilityIds: [site] } : scope
));

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('a move is asked for with what stays behind said first', async () => {
  const ask = `POST ${TRANSFERS}`;
  const server = moves({ [ask]: () => MOVE });
  const app = await openApp(`/assets/${BOOSTER.id}?tab=life`, server);
  await press(app, 'Ask for a move');
  const dialog = await dialogOf('Ask for a move');
  expect(dialog.getByText(`What stays at ${SITE.name}`)).toBeVisible();
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^New site/ }), OTHER_SITE.name);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'A stronger pump');
  await app.user.click(dialog.getByRole('button', { name: 'Ask for a move' }));
  await closed();
  expect(server.sent(ask)).toEqual([{ assetId: BOOSTER.id, toFacilityId: OTHER_SITE.id, reason: 'A stronger pump' }]);
});

test('the list tells which site still has to accept and why a move was refused', async () => {
  await openApp('/assets/transfers', moves({ [`GET ${TRANSFERS}`]: () => ({ items: [HALF_ACCEPTED, REFUSED_MOVE], total: 2 }) }));
  const table = within(await screen.findByRole('table', { name: 'Moves between sites' }));
  expect(table.getByText(new RegExp(`^${SITE.name} has accepted · Ada Yilmaz`))).toBeVisible();
  expect(table.getByText(`${OTHER_SITE.name} has not accepted yet`)).toBeVisible();
  expect(table.getByText(/^No room for it · Bora Kaya/)).toBeVisible();
});

test('each site accepts only for itself, and only the old site cancels', async () => {
  await openApp('/assets/transfers', moves({}, managing(OTHER_SITE.id)));
  expect(await screen.findByRole('button', { name: `Accept for ${OTHER_SITE.name}: ${BOOSTER.name}` })).toBeVisible();
  expect(screen.getByRole('button', { name: `Refuse the move of ${BOOSTER.name}` })).toBeVisible();
  expect(screen.queryByRole('button', { name: `Accept for ${SITE.name}: ${BOOSTER.name}` })).toBeNull();
  expect(screen.queryByRole('button', { name: `Cancel the move of ${BOOSTER.name}` })).toBeNull();
});

test('the old site reads what stays there before it accepts', async () => {
  const server = moves({ [ACCEPT]: () => HALF_ACCEPTED }, managing(SITE.id));
  const app = await openApp('/assets/transfers', server);
  await press(app, `Accept for ${SITE.name}: ${BOOSTER.name}`);
  const dialog = await dialogOf(`Accept for ${SITE.name}`);
  expect(dialog.getByText(/You see 2 open work orders that stay there\./)).toBeVisible();
  // Only the new site gives the place.
  expect(dialog.queryByRole('combobox')).toBeNull();
  await app.user.click(dialog.getByRole('button', { name: 'Accept the move' }));
  await closed();
  expect(server.sent(ACCEPT)).toEqual([{ facilityId: SITE.id, version: 1 }]);
});

test('a serial number that is already there needs a decision', async () => {
  let answer: Handler = () => problem(409, 'asset_transfer.serial_clash');
  const server = moves({
    [`GET ${TRANSFERS}`]: () => ({ items: [HALF_ACCEPTED], total: 1 }), [ACCEPT]: (...call) => answer(...call),
  });
  const app = await openApp('/assets/transfers', server);
  await press(app, `Accept for ${OTHER_SITE.name}: ${BOOSTER.name}`);
  const dialog = await dialogOf(`Accept for ${OTHER_SITE.name}`);
  expect(dialog.queryByRole('combobox', { name: /^Serial number/ })).toBeNull();
  await app.user.click(dialog.getByRole('button', { name: 'Accept the move' }));
  const choice = await dialog.findByRole('combobox', { name: /^Serial number SN-778 exists twice/ });
  await app.user.click(choice);
  await app.user.click(await listOf(choice).findByRole('option', { name: 'Enter another number', hidden: true }));

  // Without the number the choice says nothing yet.
  await app.user.click(dialog.getByRole('button', { name: 'Accept the move' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Right serial number/ })).toBeInvalid());
  expect(server.sent(ACCEPT)).toHaveLength(1);

  await app.user.type(dialog.getByRole('textbox', { name: /^Right serial number/ }), 'SN-779');
  answer = () => ({ ...HALF_ACCEPTED, status: 'Completed' });
  await app.user.click(dialog.getByRole('button', { name: 'Accept the move' }));
  await closed();
  expect(server.sent(ACCEPT).at(-1)).toEqual({ facilityId: OTHER_SITE.id, version: 2, serialChoice: 'Replace', newSerialNumber: 'SN-779' });
});

test('the same person cannot accept for both sites', async () => {
  const app = await openApp('/assets/transfers', moves({
    [`GET ${TRANSFERS}`]: () => ({ items: [HALF_ACCEPTED], total: 1 }), [ACCEPT]: () => problem(409, 'asset_transfer.second_person'),
  }));
  await press(app, `Accept for ${OTHER_SITE.name}: ${BOOSTER.name}`);
  const dialog = await dialogOf(`Accept for ${OTHER_SITE.name}`);
  await app.user.click(dialog.getByRole('button', { name: 'Accept the move' }));
  expect((await dialog.findAllByText('Somebody else has to accept for the other site.'))[0]).toBeVisible();
});

test.each([['Refuse', 'refuse'], ['Cancel', 'cancel']])('%s needs a reason', async (word, step) => {
  const route = `POST ${TRANSFERS}/${MOVE.id}/${step}`;
  const server = moves({ [route]: () => REFUSED_MOVE });
  const app = await openApp('/assets/transfers', server);
  await press(app, `${word} the move of ${BOOSTER.name}`);
  const dialog = await dialogOf(`${word} the move`);
  await app.user.click(dialog.getByRole('button', { name: `${word} the move` }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(route)).toEqual([]);

  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'No room for it');
  await app.user.click(dialog.getByRole('button', { name: `${word} the move` }));
  await closed();
  expect(server.sent(route)).toEqual([{ version: 1, reason: 'No room for it' }]);
});
