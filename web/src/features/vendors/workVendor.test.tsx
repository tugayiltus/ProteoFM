// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { MANUAL, PHOTO } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { onParts } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { COMPLETED, JOBS_OF_WORK, LEO, onVendors, PUMP_CARE, SUBMITTED, VENDOR_JOBS, YEARLY } from '../../../test/vendors';
import { PUMP_CHECK, sideRoutes, WORK_HISTORY } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const JOB = `${VENDOR_JOBS}/${SUBMITTED.id}`;
const DISPATCHER = ['ViewWorkOrders', 'ManageWorkOrders', 'ViewVendors'] as const;
const FILES = [PHOTO, MANUAL].map(({ id, name, size, scanState }) => ({ id, name, size, scanState }));

const work = (more: Record<string, Handler | Reply> = {}, permissions: readonly (typeof DISPATCHER)[number][] = DISPATCHER) => (
  onVendors(onParts(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
  }))).on({
    ...sideRoutes(ONE),
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, files: FILES }),
    [`GET ${ONE}/history`]: () => ({ items: WORK_HISTORY, total: WORK_HISTORY.length }),
    [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
    [`GET ${ONE}/files`]: () => ({ items: [PHOTO, MANUAL], total: 2 }),
    [`GET ${JOBS_OF_WORK}`]: () => [SUBMITTED],
    ...more,
  })
);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('work goes to a vendor under an open contract, for chosen people only', async () => {
  const dispatch = `POST ${JOBS_OF_WORK}`;
  const server = work({ [`GET ${JOBS_OF_WORK}`]: () => [], [dispatch]: () => SUBMITTED });
  const app = await openApp(PAGE, server);
  await press(app, 'Give to a vendor');
  const dialog = await dialogOf('Give to a vendor');
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Vendor/ }), PUMP_CARE.name);

  const contract = dialog.getByRole('combobox', { name: /^Contract/ });
  await waitFor(() => expect(contract).not.toHaveAttribute('aria-disabled', 'true'));
  await app.user.click(contract);
  // The contract that ended early is no choice.
  const contracts = listOf(contract);
  expect(contracts.queryByRole('option', { name: /Trial service/, hidden: true })).toBeNull();
  await app.user.click(await contracts.findByRole('option', { name: /Pump service/, hidden: true }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Instructions/ }), 'Change the seal.');
  await app.user.type(dialog.getByRole('textbox', { name: /^Internal note/ }), 'Check the bill.');
  const people = dialog.getByRole('button', { name: /^People of the vendor/ });
  await app.user.click(people);
  await app.user.click(await listOf(people).findByRole('option', { name: /Leo Brandt/, hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Give to a vendor', hidden: true }));

  await waitFor(() => expect(server.sent(dispatch)).toEqual([{
    vendorId: PUMP_CARE.id, contractId: YEARLY.id, instructions: 'Change the seal.', internalNote: 'Check the bill.', accessIds: [LEO.id],
  }]));
});

test('work that is with a vendor goes to no second one', async () => {
  await openApp(PAGE, work());

  expect(await screen.findByText('Waiting for review')).toBeVisible();
  expect(screen.getByText('Check the bill twice.')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Give to a vendor' })).toBeNull();
  // A rating belongs to a finished job.
  expect(screen.queryByRole('button', { name: 'Rate the service' })).toBeNull();
});

test('the time of an update is the time at the place of the work', async () => {
  await openApp(PAGE, work({ [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, files: FILES, timeZone: 'Europe/Berlin' }) }));
  expect(await screen.findByText(/^Leo Brandt · .*2:00\sPM/)).toBeVisible();
});

test('whoever only sees the work sees the job without any button', async () => {
  await openApp(PAGE, work({ [`GET ${JOBS_OF_WORK}`]: () => [{ ...SUBMITTED, internalNote: null }] }, ['ViewWorkOrders']));

  expect(await screen.findByText('Waiting for review')).toBeVisible();
  for (const name of ['Approve the service', 'Send back', 'Share a file', 'Cancel the job of the vendor']) {
    expect(screen.queryByRole('button', { name })).toBeNull();
  }
});

test('the service is approved after a question, and rated once after that', async () => {
  const complete = `POST ${JOB}/complete`;
  const rate = `POST ${JOB}/rating`;
  let job = SUBMITTED;
  const server = work({
    [`GET ${JOBS_OF_WORK}`]: () => [job],
    [complete]: () => {
      job = COMPLETED;
      return undefined;
    },
    [rate]: () => {
      job = { ...COMPLETED, rating: { score: 4, comment: 'Clean work', ratedByName: 'Ada Yılmaz', ratedAt: '2027-01-04T15:00:00Z' } };
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  await press(app, 'Approve the service');
  const question = within(await screen.findByRole('alertdialog', { name: 'Approve the service' }));
  expect(server.sent(complete)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Approve the service' }));
  await waitFor(() => expect(server.sent(complete)).toEqual([{ version: SUBMITTED.version }]));

  await press(app, 'Rate the service');
  const dialog = await dialogOf('Rate the service');
  const score = dialog.getByRole('combobox', { name: /^Rating/ });
  await app.user.click(score);
  await app.user.click(await listOf(score).findByRole('option', { name: '4', hidden: true }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Comment/ }), 'Clean work');
  await app.user.click(dialog.getByRole('button', { name: 'Rate the service', hidden: true }));
  await waitFor(() => expect(server.sent(rate)).toEqual([{ score: 4, comment: 'Clean work' }]));
  expect(await screen.findByText('4 / 5 · Clean work · Ada Yılmaz')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Rate the service' })).toBeNull();
});

test.each([
  ['Send back', 'return'], ['Cancel the job of the vendor', 'cancel'],
])('%s needs a reason', async (name, address) => {
  const route = `POST ${JOB}/${address}`;
  const server = work({ [route]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, name);
  const dialog = await dialogOf(name);
  await app.user.click(dialog.getByRole('button', { name }));
  expect(server.sent(route)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The seal still leaks');
  await app.user.click(dialog.getByRole('button', { name }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ reason: 'The seal still leaks', version: SUBMITTED.version }]));
  await closed();
});

test('one file goes out on purpose, and can be taken back', async () => {
  const share = `POST ${JOB}/files`;
  const hide = `DELETE ${JOB}/files/${MANUAL.id}`;
  let job = SUBMITTED;
  const server = work({
    [`GET ${JOBS_OF_WORK}`]: () => [job],
    [share]: () => {
      job = { ...SUBMITTED, files: [{ fileId: MANUAL.id, name: MANUAL.name, source: 'Organization', addedAt: '2027-01-04T13:30:00Z' }] };
      return undefined;
    },
    [hide]: () => {
      job = SUBMITTED;
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  await press(app, 'Share a file');
  const dialog = await dialogOf('Share a file');
  const file = dialog.getByRole('combobox', { name: /^File/ });
  await app.user.click(file);
  await app.user.click(await listOf(file).findByRole('option', { name: MANUAL.name, hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Share a file', hidden: true }));
  await waitFor(() => expect(server.sent(share)).toEqual([{ fileId: MANUAL.id }]));
  expect(await screen.findByText('Shared with the vendor')).toBeVisible();

  await press(app, `Stop sharing ${MANUAL.name}`);
  const question = within(await screen.findByRole('alertdialog', { name: `Stop sharing ${MANUAL.name}` }));
  await app.user.click(question.getByRole('button', { name: `Stop sharing ${MANUAL.name}` }));
  await waitFor(() => expect(server.sent(hide)).toHaveLength(1));
  await waitFor(() => expect(screen.queryByText('Shared with the vendor')).toBeNull());
});

test('the organization records a service itself, and the internal note is a field of its own', async () => {
  const add = `POST ${JOB}/service-notes`;
  const note = `PUT ${JOB}/internal-note`;
  const server = work({ [add]: () => undefined, [note]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Add a service note');
  const service = await dialogOf('Add a service note');
  expect(service.getByText(/The vendor sees this note/)).toBeVisible();
  await app.user.type(service.getByRole('textbox', { name: /^Message/ }), 'Came at ten.');
  await app.user.click(service.getByRole('button', { name: 'Add a service note' }));
  await waitFor(() => expect(server.sent(add)).toEqual([{ text: 'Came at ten.' }]));
  await closed();

  await press(app, 'Change internal note');
  const inside = await dialogOf('Change internal note');
  expect(inside.getByText(/The vendor never sees it/)).toBeVisible();
  await app.user.clear(inside.getByRole('textbox', { name: /^Internal note/ }));
  await app.user.click(inside.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(note)).toEqual([{ note: null, version: SUBMITTED.version }]));
});

test('a job that moved on meanwhile is said in the dialog', async () => {
  const app = await openApp(PAGE, work({ [`POST ${JOB}/return`]: () => problem(409, 'vendor_job.wrong_status') }));
  await press(app, 'Send back');
  const dialog = await dialogOf('Send back');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It leaks');
  await app.user.click(dialog.getByRole('button', { name: 'Send back' }));

  await expectAlert('This step does not fit the state of the job.');
  expect(dialog.getByRole('button', { name: 'Load the current version' })).toBeVisible();
});
