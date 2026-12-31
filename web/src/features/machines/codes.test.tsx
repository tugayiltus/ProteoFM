// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { CODES, onMachines, OVERLOAD, UNNAMED, WARM } from '../../../test/machines';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { CLEANING, WATER, WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const PAGE = '/machine-codes';

/** A planner of the whole organization, or of the given sites only. */
function serverFor(more: Record<string, Handler | Reply> = {}, facilityIds: string[] | null = null) {
  return onMachines(new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds }, { permission: 'ViewWorkOrders', facilityIds }] }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
    [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  })).on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

async function openNew(app: App) {
  await app.user.click(await screen.findByRole('button', { name: 'New code' }));
  return within(await screen.findByRole('dialog', { name: 'New code' }));
}
async function openEdit(app: App, code: string) {
  await app.user.click((await rowOf(code)).getByRole('button', { name: `Edit: ${code}` }));
  return within(await screen.findByRole('dialog', { name: 'Change the code' }));
}

test('the list says in words what a code means and what it opens', async () => {
  await openApp(PAGE, serverFor());
  const overload = await rowOf('F-12');
  expect(overload.getByText('plant-control')).toBeInTheDocument();
  expect(overload.getByText('Motor overload')).toBeInTheDocument();
  expect(overload.getByText('Downtime and work order')).toBeInTheDocument();
  expect(overload.getByText('Cleaning')).toBeInTheDocument();
  expect(overload.getByText('Water')).toBeInTheDocument();
  expect(overload.getByText('Very high')).toBeInTheDocument();
  expect((await rowOf('W-3')).getByText('Only an alarm')).toBeInTheDocument();
  expect((await rowOf('X-9')).getByText('Without a meaning')).toBeInTheDocument();
});

test('the filter for codes without a meaning stands in the address', async () => {
  const server = serverFor();
  const app = await openApp(PAGE, server);
  await rowOf('F-12');
  const field = screen.getByRole('combobox', { name: /^Meaning/ });
  await app.user.click(field);
  await app.user.click(await listOf(field).findByRole('option', { name: 'Without a meaning', hidden: true }));
  await waitFor(() => expect(app.address()).toBe(`${PAGE}?named=no`));
  await waitFor(() => expect(screen.queryByText('F-12')).not.toBeInTheDocument());
  expect(server.asked(`GET ${CODES}`).at(-1)).toContain('isNamed=false');
});

test('a list without codes says so', async () => {
  await openApp(`${PAGE}?named=no`, serverFor({ [`GET ${CODES}`]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No codes found' })).toBeInTheDocument();
});

test('a code without a meaning gets one, and the form says what only the mark does', async () => {
  const path = `PUT ${CODES}/${UNNAMED.id}`;
  let items = [UNNAMED];
  const server = serverFor({
    [`GET ${CODES}`]: () => ({ items, total: items.length }),
    [path]: () => {
      items = [];
      return undefined;
    },
  });
  const app = await openApp(`${PAGE}?named=no`, server);
  const dialog = await openEdit(app, 'X-9');
  expect(dialog.getByText('X-9, plant-control')).toBeInTheDocument();
  expect(dialog.queryByRole('textbox', { name: /^System/ })).not.toBeInTheDocument();
  expect(dialog.getByText(/Only this mark opens a downtime and one work order\. The work is not assigned to anybody\./)).toBeInTheDocument();
  expect(dialog.queryByRole('combobox', { name: /^Work type/ })).not.toBeInTheDocument();
  await app.user.type(dialog.getByRole('textbox', { name: /^Meaning/ }), 'Oil level is low');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(path)).toEqual([{
    version: 1, terms: { meaning: 'Oil level is low', isDowntime: false, workTypeId: null, categoryId: null, priority: null },
  }]));
  expect(await screen.findByRole('heading', { name: 'No codes found' })).toBeInTheDocument();
  // The row is gone and its button with it.
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Codes of machines' })).toHaveFocus());
});

test('a new code that opens a downtime needs a kind of work', async () => {
  const path = `POST ${CODES}`;
  const server = serverFor({ [path]: () => OVERLOAD });
  const app = await openApp(PAGE, server);
  const dialog = await openNew(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^System/ }), 'plant-control');
  await app.user.type(dialog.getByRole('textbox', { name: /^Code/ }), 'F-12');
  await app.user.type(dialog.getByRole('textbox', { name: /^Meaning/ }), 'Motor overload');
  await app.user.click(dialog.getByRole('checkbox', { name: /^Downtime: the machine stands still/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('combobox', { name: /^Work type/ })).toBeInvalid());
  expect(server.sent(path)).toEqual([]);

  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Work type/ }), 'Cleaning');
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Category/ }), 'Water');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(path)).toEqual([{
    sourceSystem: 'plant-control', code: 'F-12',
    terms: { meaning: 'Motor overload', isDowntime: true, workTypeId: CLEANING.id, categoryId: WATER.id, priority: 'Medium' },
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'New code' })).not.toBeInTheDocument());
});

test('a code that is there already is refused at its field, and the entries stay', async () => {
  const server = serverFor({ [`POST ${CODES}`]: () => problem(409, 'machine_code.exists') });
  const app = await openApp(PAGE, server);
  const dialog = await openNew(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^System/ }), 'plant-control');
  await app.user.type(dialog.getByRole('textbox', { name: /^Code/ }), 'W-3');
  await app.user.type(dialog.getByRole('textbox', { name: /^Meaning/ }), 'Bearing is hot');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Code/ })).toBeInvalid());
  expect(dialog.getAllByText('This code is in the table already.')[0]).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Meaning/ })).toHaveValue('Bearing is hot');
});

test('without the mark a code loses its kind of work', async () => {
  const path = `PUT ${CODES}/${OVERLOAD.id}`;
  const server = serverFor({ [path]: undefined });
  const app = await openApp(PAGE, server);
  const dialog = await openEdit(app, 'F-12');
  expect(dialog.getByRole('button', { name: /Cleaning/ })).toBeInTheDocument();
  await app.user.click(dialog.getByRole('checkbox', { name: /^Downtime: the machine stands still/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(path)).toEqual([{
    version: 4, terms: { meaning: 'Motor overload', isDowntime: false, workTypeId: null, categoryId: null, priority: null },
  }]));
});

test('a change of somebody else is not overwritten', async () => {
  const server = serverFor({ [`PUT ${CODES}/${WARM.id}`]: () => problem(409, 'version.conflict') });
  const app = await openApp(PAGE, server);
  const dialog = await openEdit(app, 'W-3');
  await app.user.type(dialog.getByRole('textbox', { name: /^Meaning/ }), ' again');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  expect(dialog.getByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
});

test('a planner of one site reads the codes and learns why they cannot be changed', async () => {
  await openApp(PAGE, serverFor({}, [SITE.id]));
  expect((await rowOf('F-12')).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.getByText(/Only a person who plans work in the whole organization can change them\./)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'New code' })).not.toBeInTheDocument();
});

test('a person who plans no work does not get the page', async () => {
  const server = serverFor({ 'GET /me': account({ permissions: [{ permission: 'ViewAssets', facilityIds: null }] }) });
  await openApp(PAGE, server);
  await expectAlert('You are not allowed to do this.');
  expect(server.asked(`GET ${CODES}`)).toEqual([]);
});
