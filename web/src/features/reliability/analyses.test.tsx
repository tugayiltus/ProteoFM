// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, MOTOR } from '../../../test/assets';
import { CATEGORIES, PUMP } from '../../../test/categories';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { reliabilityAnswers, SEAL_LEAK } from '../../../test/reliability';
import { ANALYSES, BLOCK_OF_PUMPS, LEAK_OF_PUMP, riskAnswers } from '../../../test/risks';
import type { Permission } from '../../api/session';

const PAGE = '/reliability/analyses';
const LIST = `GET ${ANALYSES}`;
const CREATE = `POST ${ANALYSES}`;
const CHANGE = `PUT ${ANALYSES}/${LEAK_OF_PUMP.id}`;
const LEAK = `${LEAK_OF_PUMP.failureMode}, ${BOOSTER.name}`;
const BLOCK = `${BLOCK_OF_PUMPS.failureMode}, All of the category ${PUMP.name}`;

/** A person who reads everywhere. `sites` are those where the person manages assets, and null stands for all of them. */
function analyses(more: Record<string, Handler | Reply> = {}, sites: string[] | null = null) {
  return new FakeApi({
    'GET /me': account({
      permissions: [
        ...(['ViewAssets', 'ViewLocations'] satisfies Permission[]).map((permission) => ({ permission, facilityIds: null })),
        { permission: 'ManageAssets', facilityIds: sites },
      ],
    }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/assets`]: () => ({ items: [BOOSTER, MOTOR], total: 2 }),
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
    [`GET /orgs/${NORTH.id}/asset-categories`]: () => ({ items: CATEGORIES, total: CATEGORIES.length }),
    [`GET /orgs/${NORTH.id}/asset-categories/${PUMP.id}`]: () => PUMP,
    ...reliabilityAnswers(),
    ...riskAnswers(),
    ...more,
  });
}

/** The open menu of one analysis. */
async function menuOf(user: UserEvent, name: string) {
  const trigger = await screen.findByRole('button', { name: `Actions for ${name}` });
  await user.click(trigger);
  await listOf(trigger).findByRole('menuitem', { name: 'History', hidden: true });
  return listOf(trigger);
}

async function act(user: UserEvent, name: string, action: string) {
  await user.click(await (await menuOf(user, name)).findByRole('menuitem', { name: action, hidden: true }));
}

const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
type Dialog = Awaited<ReturnType<typeof dialogOf>>;

/** Chooses in a selector that has no value yet. */
async function choose(user: UserEvent, dialog: Dialog, field: RegExp, option: string) {
  const selector = dialog.getByRole('combobox', { name: field });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

async function fill(user: UserEvent, dialog: Dialog) {
  await chooseEntry(user, dialog.getByRole('button', { name: /^Failure mode/ }), SEAL_LEAK.name);
  await user.type(dialog.getByRole('textbox', { name: /^Effect/ }), 'Water on the floor');
  await user.type(dialog.getByRole('textbox', { name: /^Cause/ }), 'The seal is worn');
  await choose(user, dialog, /^Severity/, '6');
  await choose(user, dialog, /^Occurrence/, '5');
  await choose(user, dialog, /^Detection/, '10');
}

const RATING = { effect: 'Water on the floor', cause: 'The seal is worn', control: null, severity: 6, occurrence: 5, detection: 10 };

test('the list names failure, effect, control and the three ratings, and calls their product no probability', async () => {
  await openApp(PAGE, analyses());

  const leak = await rowOf(LEAK_OF_PUMP.failureMode);
  expect(leak.getByText('Water on the floor')).toBeVisible();
  expect(leak.getByText('Look at the seal each month')).toBeVisible();
  expect(leak.getByText('120')).toBeVisible();
  expect(leak.getByText('Severity 6, occurrence 5, detection 4')).toBeVisible();
  const block = await rowOf(BLOCK_OF_PUMPS.failureMode);
  expect(block.getByText(`All of the category ${PUMP.name}`)).toBeVisible();
  expect(block.getByText('No control')).toBeVisible();
  expect(screen.getByText(/only puts the entries in order and is no probability/)).toBeVisible();
});

test('the filters of the address reach the server', async () => {
  const server = analyses();
  await openApp(`${PAGE}?asset=${BOOSTER.id}&category=${PUMP.id}&site=${BOOSTER.facilityId}&state=inactive`, server);

  await rowOf(LEAK_OF_PUMP.failureMode);
  const query = new URLSearchParams(server.asked(LIST).at(-1));
  expect(['assetId', 'categoryId', 'facilityId', 'isActive'].map((name) => query.get(name))).toEqual([BOOSTER.id, PUMP.id, BOOSTER.facilityId, 'false']);
});

test('an asset and a category chosen as filters keep the focus and stand in the address', async () => {
  const { user, address } = await openApp(PAGE, analyses());
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Category/ }), PUMP.name);
  await waitFor(() => expect(address()).toBe(`${PAGE}?asset=${BOOSTER.id}&category=${PUMP.id}`));
});

test('a list without a match says so', async () => {
  await openApp(PAGE, analyses({ [LIST]: () => ({ items: [], total: 0 }) }));

  expect(await screen.findByText('No analysis matches these filters.')).toBeVisible();
});

test('an analysis of an asset is added, and the list is read again', async () => {
  const server = analyses({ [CREATE]: () => LEAK_OF_PUMP });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add an analysis' }));
  const dialog = await dialogOf('Add an analysis');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(server.sent(CREATE)).toEqual([]);

  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await fill(user, dialog);
  const read = server.asked(LIST).length;
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(CREATE)).toEqual([{ assetId: BOOSTER.id, categoryId: null, failureModeId: SEAL_LEAK.id, rating: RATING }]));
  await waitFor(() => expect(server.asked(LIST).length).toBeGreaterThan(read));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Add an analysis' })).toBeNull());
});

test('a person for the whole organization can rate a category', async () => {
  const server = analyses({ [CREATE]: () => BLOCK_OF_PUMPS });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add an analysis' }));
  const dialog = await dialogOf('Add an analysis');
  const target = dialog.getByRole('combobox', { name: /^Applies to/ });
  await user.click(target);
  await user.click(await listOf(target).findByRole('option', { name: 'All assets of a category', hidden: true }));
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Category/ }), PUMP.name);
  await fill(user, dialog);
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(server.sent(CREATE)).toEqual([{ assetId: null, categoryId: PUMP.id, failureModeId: SEAL_LEAK.id, rating: RATING }]));
});

test('a change needs a reason, and a conflict keeps what was written', async () => {
  const server = analyses({ [CHANGE]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(PAGE, server);
  await act(user, LEAK, 'Edit');
  const dialog = await dialogOf(`Change the analysis: ${LEAK_OF_PUMP.failureMode}`);
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(server.sent(CHANGE)).toEqual([]);

  const reason = dialog.getByRole('textbox', { name: /^Reason for the change/ });
  await user.type(reason, 'The look finds little');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  expect(server.sent(CHANGE)).toEqual([{ version: LEAK_OF_PUMP.version, rating: LEAK_OF_PUMP.rating, isActive: true, reason: 'The look finds little' }]);
  expect(reason).toHaveValue('The look finds little');
});

test('the history shows the values before a change with its reason', async () => {
  const { user } = await openApp(PAGE, analyses());
  await act(user, LEAK, 'History');
  const dialog = await dialogOf(`History: ${LEAK_OF_PUMP.failureMode}`);

  expect(await dialog.findByText('Changed by a former member: A monthly look was agreed')).toBeVisible();
  expect(dialog.getByRole('heading', { name: /^Until / })).toBeVisible();
  expect(dialog.getByText('No control')).toBeVisible();
});

test('a person for one site changes the assets of that site, but no category', async () => {
  const { user } = await openApp(PAGE, analyses({}, [BOOSTER.facilityId]));
  expect(await (await menuOf(user, LEAK)).findByRole('menuitem', { name: 'Edit', hidden: true })).toBeInTheDocument();
  expect((await menuOf(user, BLOCK)).queryByRole('menuitem', { name: 'Edit', hidden: true })).toBeNull();
});

test('a person for one site is offered only the assets of that site', async () => {
  const server = analyses({}, [BOOSTER.facilityId]);
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add an analysis' }));
  const dialog = await dialogOf('Add an analysis');
  expect(dialog.queryByRole('combobox', { name: /^Applies to/ })).toBeNull();
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);

  const asked = server.asked(`GET /orgs/${NORTH.id}/assets`);
  expect(asked.length).toBeGreaterThan(0);
  expect(asked.every((query) => new URLSearchParams(query).get('facilityId') === BOOSTER.facilityId)).toBe(true);
});

test('a person who only reads finds the history, but no change', async () => {
  const { user } = await openApp(PAGE, analyses({
    'GET /me': account({ permissions: [{ permission: 'ViewAssets', facilityIds: null }, { permission: 'ViewLocations', facilityIds: null }] }),
  }));

  expect((await menuOf(user, LEAK)).queryByRole('menuitem', { name: 'Edit', hidden: true })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add an analysis' })).toBeNull();
});
