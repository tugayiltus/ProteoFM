// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { DEVICES, LINE, onMachines, RETIRED } from '../../../test/machines';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const ORG = `/orgs/${NORTH.id}`;
const PAGE = '/machine-devices';
const PLANNER: Permission[] = ['ViewAssets', 'ManageWorkOrders'];

function serverFor(permissions: Permission[] = PLANNER, more: Record<string, Handler | Reply> = {}) {
  return onMachines(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  })).on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

const chooseSite = async ({ user }: App, field: HTMLElement, name: string) => {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name, hidden: true }));
};

async function fillIn(app: App) {
  await app.user.click(await screen.findByRole('button', { name: 'Connect a machine' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Connect a machine' }));
  await chooseSite(app, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await chooseEntry(app.user, await dialog.findByRole('combobox', { name: /^Asset/ }), 'Booster pump (P-1)');
  await app.user.type(dialog.getByRole('textbox', { name: /^System/ }), 'plant-control');
  await app.user.type(dialog.getByRole('textbox', { name: /^Key of the machine/ }), 'line-2');
  return dialog;
}

test('the list says which asset a machine is, and that nothing is ever sent to it', async () => {
  await openApp(PAGE, serverFor());
  const line = await rowOf('line-2');
  expect(line.getByText('plant-control')).toBeInTheDocument();
  expect(line.getByRole('link', { name: 'Booster pump' })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(line.getByText('In use')).toBeInTheDocument();
  expect((await rowOf('line-1')).getByText('Out of use')).toBeInTheDocument();
  expect(screen.getByText('ProteoFM only reads what the machines say. It never sends a command to a machine.')).toBeInTheDocument();
});

test('the site stands in the address and in the question', async () => {
  const server = serverFor();
  const app = await openApp(PAGE, server);
  await rowOf('line-2');
  await chooseSite(app, screen.getByRole('button', { name: /^Site/ }), OTHER_SITE.name);
  await waitFor(() => expect(app.address()).toBe(`${PAGE}?site=${OTHER_SITE.id}`));
  await waitFor(() => expect(server.asked(`GET ${DEVICES}`).at(-1)).toContain(`facilityId=${OTHER_SITE.id}`));
});

test('a list without machines says so', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET ${DEVICES}`]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No machines found' })).toBeInTheDocument();
});

test('a machine is connected to an asset', async () => {
  const path = `POST ${DEVICES}`;
  let items = [RETIRED];
  const server = serverFor(PLANNER, {
    [`GET ${DEVICES}`]: () => ({ items, total: items.length }),
    [path]: () => {
      items = [LINE, RETIRED];
      return LINE;
    },
  });
  const app = await openApp(PAGE, server);
  const dialog = await fillIn(app);
  await app.user.click(dialog.getByRole('button', { name: 'Connect a machine' }));
  await waitFor(() => expect(server.sent(path)).toEqual([{ assetId: BOOSTER.id, sourceSystem: 'plant-control', key: 'line-2' }]));
  expect(await rowOf('line-2')).toBeDefined();
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Connect a machine' })).not.toBeInTheDocument());
});

test('without a site there is no asset to choose, and an empty form is not sent', async () => {
  const server = serverFor();
  const app = await openApp(PAGE, server);
  await app.user.click(await screen.findByRole('button', { name: 'Connect a machine' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Connect a machine' }));
  expect(dialog.queryByRole('combobox', { name: /^Asset/ })).not.toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Connect a machine' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Key of the machine/ })).toBeInvalid());
  expect(server.sent(`POST ${DEVICES}`)).toEqual([]);
});

test('a key that is in use already is refused at the key, and the entries stay', async () => {
  const app = await openApp(PAGE, serverFor(PLANNER, { [`POST ${DEVICES}`]: () => problem(409, 'machine_device.exists') }));
  const dialog = await fillIn(app);
  await app.user.click(dialog.getByRole('button', { name: 'Connect a machine' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Key of the machine/ })).toBeInvalid());
  expect(dialog.getAllByText('This machine is connected already. A key names one machine.')[0]).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^System/ })).toHaveValue('plant-control');
});

test('a machine is taken out of use and back, and each asks first', async () => {
  const path = `PUT ${DEVICES}/${LINE.id}`;
  let line = LINE;
  const server = serverFor(PLANNER, {
    [`GET ${DEVICES}`]: () => ({ items: [line], total: 1 }),
    [path]: (body) => {
      line = { ...line, isActive: (body as { isActive: boolean }).isActive, version: line.version + 1 };
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  const agree = async (name: string, question: RegExp) => {
    await app.user.click(await screen.findByRole('button', { name }));
    const dialog = within(await screen.findByRole('alertdialog', { name }));
    expect(dialog.getByText(question)).toBeInTheDocument();
    await app.user.click(dialog.getByRole('button', { name }));
  };
  await agree('Take out of use: line-2', /No more messages of this machine are taken\./);
  await waitFor(() => expect(server.sent(path)).toEqual([{ version: 3, isActive: false }]));
  expect(await (await rowOf('line-2')).findByText('Out of use')).toBeInTheDocument();
  await agree('Take back into use: line-2', /Messages of this machine are taken again/);
  await waitFor(() => expect(server.sent(path)).toEqual([{ version: 3, isActive: false }, { version: 4, isActive: true }]));
});

test('a machine whose key is used by another one cannot come back, and the page says why', async () => {
  const server = serverFor(PLANNER, { [`PUT ${DEVICES}/${RETIRED.id}`]: () => problem(409, 'machine_device.exists') });
  const app = await openApp(PAGE, server);
  const name = 'Take back into use: line-1';
  await app.user.click(await screen.findByRole('button', { name }));
  await app.user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await expectAlert('This machine is connected already.');
  expect((await rowOf('line-1')).getByText('Out of use')).toBeInTheDocument();
});

test('a person who only sees assets reads the list and changes nothing', async () => {
  await openApp(PAGE, serverFor(['ViewAssets']));
  expect((await rowOf('line-2')).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Connect a machine' })).not.toBeInTheDocument();
});

test('a planner of another site has no action at this machine', async () => {
  const server = serverFor(PLANNER, {
    'GET /me': account({ permissions: [{ permission: 'ViewAssets', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: [OTHER_SITE.id] }] }),
  });
  await openApp(PAGE, server);
  expect((await rowOf('line-2')).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Connect a machine' })).toBeInTheDocument();
});

test('a person who may not see assets does not get the page', async () => {
  const server = serverFor(['ViewWorkOrders']);
  await openApp(PAGE, server);
  await expectAlert('You are not allowed to do this.');
  expect(server.asked(`GET ${DEVICES}`)).toEqual([]);
});
