// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, MANUAL } from '../../../test/files';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onParts } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CERTIFICATE, INSURANCE, JOB_LINE, LEO, onVendors, OTHER_OFFER, page, PUMP_CARE, SUBMITTED, VENDORS, YEARLY } from '../../../test/vendors';

const ONE = `${VENDORS}/${PUMP_CARE.id}`;
const CONTRACTS = `/vendors/${PUMP_CARE.id}?tab=contracts`;
const DOCUMENTS = `/vendors/${PUMP_CARE.id}?tab=documents`;
const ACCESSES = `/vendors/${PUMP_CARE.id}?tab=access`;
const WRONG_VALUE = 'Check this value.';

const vendors = (more: Record<string, Handler | Reply> = {}) => (
  onVendors(onParts(new FakeApi({
    'GET /me': account({ permissions: (['ViewVendors', 'ManageVendors'] as const).map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  }))).on(more)
);

type App = Awaited<ReturnType<typeof openApp>>;
type Dialog = Awaited<ReturnType<typeof dialogOf>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const save = async ({ user }: App, dialog: Dialog) => user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

async function write({ user }: App, field: HTMLElement, text: string) {
  await user.clear(field);
  await user.type(field, text);
}

async function changeYearly(app: App) {
  await rowOf(YEARLY.name);
  await chooseAction(app.user, YEARLY.name, 'Change contract');
  return dialogOf('Change contract');
}

test('a contract is added with its days, targets and warning', async () => {
  const add = `POST ${ONE}/contracts`;
  const server = vendors({ [add]: () => YEARLY });
  const app = await openApp(CONTRACTS, server);
  await press(app, 'Add a contract');
  const dialog = await dialogOf('Add a contract');
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' Lift service ');
  await save(app, dialog);
  // A contract without its days is none.
  expect(server.sent(add)).toEqual([]);

  await app.user.type(dialog.getByRole('textbox', { name: /^Contract number/ }), 'C-9');
  await app.user.type(dialog.getByLabelText(/^First day/), '2027-02-01{Enter}');
  await app.user.type(dialog.getByLabelText(/^Last day/), '2028-01-31{Enter}');
  await app.user.type(dialog.getByRole('textbox', { name: /^First answer within/ }), '4:30');
  await save(app, dialog);
  await waitFor(() => expect(server.sent(add)).toEqual([{
    name: 'Lift service', number: 'C-9', startsOn: '2027-02-01', endsOn: '2028-01-31', responseMinutes: 270, serviceMinutes: null, noticeDays: 30,
  }]));
  await closed();
});

test('a change of a contract keeps what was not touched and carries the version', async () => {
  const change = `PUT ${ONE}/contracts/${YEARLY.id}`;
  let contract = YEARLY;
  const server = vendors({
    [`GET ${ONE}/contracts`]: () => page([contract]),
    [change]: () => {
      contract = { ...YEARLY, serviceMinutes: 2880, version: YEARLY.version + 1 };
      return undefined;
    },
  });
  const app = await openApp(CONTRACTS, server);
  const dialog = await changeYearly(app);
  await write(app, dialog.getByRole('textbox', { name: /^Service within/ }), '48:00');
  await save(app, dialog);

  await waitFor(() => expect(server.sent(change)).toEqual([{
    values: {
      name: YEARLY.name, number: YEARLY.number, startsOn: YEARLY.startsOn, endsOn: YEARLY.endsOn, responseMinutes: YEARLY.responseMinutes,
      serviceMinutes: 2880, noticeDays: YEARLY.noticeDays,
    },
    version: YEARLY.version,
  }]));
  await closed();
  expect(await (await rowOf(YEARLY.name)).findByText('48:00')).toBeVisible();
});

test('a text that is no duration stops the contract beside its field', async () => {
  const server = vendors();
  const app = await openApp(CONTRACTS, server);
  const dialog = await changeYearly(app);
  await write(app, dialog.getByRole('textbox', { name: /^First answer within/ }), 'soon');
  await save(app, dialog);

  expect(await dialog.findByText('Write hours and minutes, such as 4:30.')).toBeInTheDocument();
  expect(server.sent(`PUT ${ONE}/contracts/${YEARLY.id}`)).toEqual([]);
});

test('a text that is no day never saves the day before it', async () => {
  const server = vendors();
  const app = await openApp(CONTRACTS, server);
  const dialog = await changeYearly(app);
  // The text takes the place of the old day at once, so the field is never empty.
  const day = dialog.getByLabelText<HTMLInputElement>(/^Last day/);
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await save(app, dialog);

  expect(await dialog.findByText(WRONG_VALUE)).toBeInTheDocument();
  expect(server.sent(`PUT ${ONE}/contracts/${YEARLY.id}`)).toEqual([]);
});

test('a document is added, with or without an end', async () => {
  const add = `POST ${ONE}/documents`;
  const server = vendors({ [add]: () => CERTIFICATE });
  const app = await openApp(DOCUMENTS, server);
  await press(app, 'Add a document');
  const first = await dialogOf('Add a document');
  const kind = first.getByRole('combobox', { name: /^Kind of document/ });
  await app.user.click(kind);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Licence', hidden: true }));
  await app.user.type(first.getByRole('textbox', { name: /^Name/, hidden: true }), 'Lift licence');
  await save(app, first);
  await waitFor(() => expect(server.sent(add)).toEqual([{ kind: 'Licence', name: 'Lift licence', validUntil: null, noticeDays: 30 }]));
  await closed();

  await press(app, 'Add a document');
  const second = await dialogOf('Add a document');
  await app.user.type(second.getByRole('textbox', { name: /^Name/ }), 'Fire insurance');
  await app.user.type(second.getByLabelText(/^Valid until/), '2027-12-31{Enter}');
  await save(app, second);
  await waitFor(() => expect(server.sent(add).at(-1)).toEqual({ kind: 'Insurance', name: 'Fire insurance', validUntil: '2027-12-31', noticeDays: 30 }));
});

test('a text that is no day never saves a paper without an end', async () => {
  const server = vendors();
  const app = await openApp(DOCUMENTS, server);
  await press(app, 'Add a document');
  const dialog = await dialogOf('Add a document');
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Fire insurance');
  await app.user.type(dialog.getByLabelText(/^Valid until/), 'sometime');
  await app.user.tab();
  await save(app, dialog);

  expect(await dialog.findByText(WRONG_VALUE)).toBeInTheDocument();
  expect(server.sent(`POST ${ONE}/documents`)).toEqual([]);
});

test('a renewed paper gets a new end and is no longer expired', async () => {
  const renew = `PUT ${ONE}/documents/${INSURANCE.id}`;
  let insurance = INSURANCE;
  const server = vendors({
    [`GET ${ONE}/documents`]: () => page([insurance]),
    [renew]: () => {
      insurance = { ...INSURANCE, validUntil: '2099-01-31', isExpired: false, version: INSURANCE.version + 1 };
      return undefined;
    },
  });
  const app = await openApp(DOCUMENTS, server);
  expect(await screen.findByText('Expired')).toBeVisible();
  await press(app, `Renew ${INSURANCE.name}`);
  const dialog = await dialogOf('Renew document');
  await write(app, dialog.getByLabelText(/^Valid until/), '2099-01-31{Enter}');
  await save(app, dialog);

  await waitFor(() => expect(server.sent(renew)).toEqual([{ validUntil: '2099-01-31', noticeDays: INSURANCE.noticeDays, version: INSURANCE.version }]));
  await closed();
  await waitFor(() => expect(screen.queryByText('Expired')).toBeNull());
});

test('a paper is withdrawn only after a question', async () => {
  const withdraw = `POST ${ONE}/documents/${INSURANCE.id}/withdraw`;
  let documents = [INSURANCE, CERTIFICATE];
  const server = vendors({
    [`GET ${ONE}/documents`]: () => page(documents),
    [withdraw]: () => {
      documents = [CERTIFICATE];
      return undefined;
    },
  });
  const app = await openApp(DOCUMENTS, server);
  const name = `Withdraw ${INSURANCE.name}`;
  await press(app, name);
  const question = within(await screen.findByRole('alertdialog', { name }));
  expect(server.sent(withdraw)).toEqual([]);
  await app.user.click(question.getByRole('button', { name }));

  await waitFor(() => expect(screen.queryByText(INSURANCE.name)).toBeNull());
  expect(server.sent(withdraw)).toEqual([{ version: INSURANCE.version }]);
  expect(screen.getByText(CERTIFICATE.name)).toBeInTheDocument();
});

const UPLOAD = `POST ${ONE}/documents/${CERTIFICATE.id}/files`;

/** Opens the dialog of the certificate, which has no file yet, and sends one. */
async function sendScan(server: FakeApi) {
  const app = await openApp(DOCUMENTS, server);
  await press(app, `Add the file of ${CERTIFICATE.name}`);
  const dialog = await dialogOf('Add the file');
  await app.user.upload(dialog.getByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('welding.pdf', 'application/pdf'));
  await app.user.click(dialog.getByRole('button', { name: 'Upload' }));
  return { app, dialog };
}

test('the file of a paper is sent and then stands in the list', async () => {
  let certificate = CERTIFICATE;
  const server = vendors({
    [`GET ${ONE}/documents`]: () => page([certificate]),
    [UPLOAD]: () => {
      certificate = { ...CERTIFICATE, file: { ...MANUAL, name: 'welding.pdf' } };
      return undefined;
    },
  });
  const { dialog } = await sendScan(server);

  expect(await dialog.findByText('The file is saved.')).toBeInTheDocument();
  expect(server.asked(UPLOAD)).toEqual(['name=welding.pdf']);
  expect(await screen.findByRole('link', { name: 'welding.pdf', hidden: true })).toBeInTheDocument();
  expect(screen.queryByText('No file yet')).toBeNull();
});

test('a refused file is explained, and the paper stays without one', async () => {
  const { dialog } = await sendScan(vendors({ [UPLOAD]: () => problem(400, 'file.type') }));

  await expectAlert('This file cannot be used.');
  expect(dialog.queryByText('The file is saved.')).toBeNull();
  expect(screen.getByText('No file yet')).toBeInTheDocument();
});

test('after a lost connection the file stays chosen and can be sent again', async () => {
  let isLost = true;
  const server = vendors({
    [UPLOAD]: () => {
      if (isLost) {
        throw new TypeError('Failed to fetch');
      }

      return undefined;
    },
  });
  const { app, dialog } = await sendScan(server);
  await expectAlert('There is no connection to the server.');
  expect(dialog.queryByText('The file is saved.')).toBeNull();

  isLost = false;
  await app.user.click(dialog.getByRole('button', { name: 'Upload' }));
  expect(await dialog.findByText('The file is saved.')).toBeInTheDocument();
  expect(server.asked(UPLOAD)).toEqual(['name=welding.pdf', 'name=welding.pdf']);
});

test('an access that has ended is given again under its own title', async () => {
  const app = await openApp(ACCESSES, vendors({ [`GET ${ONE}/accesses`]: () => ({ items: [{ ...LEO, state: 'Ended' }], total: 1 }) }));
  await press(app, 'Give Leo Brandt access again');
  expect(await screen.findByRole('dialog', { name: 'Give Leo Brandt access again' })).toBeInTheDocument();
});

test('an access gets another end', async () => {
  const change = `PUT ${ONE}/accesses/${LEO.id}`;
  const server = vendors({ [change]: () => undefined });
  const app = await openApp(ACCESSES, server);
  await press(app, 'Change the access of Leo Brandt');
  const dialog = await dialogOf('Change access');
  await write(app, dialog.getByRole('combobox', { name: /^Access until/ }), '2027-04-01{Enter}');
  await write(app, dialog.getByRole('textbox', { name: /^Access until/ }), '6:00 PM');
  await app.user.tab();
  await save(app, dialog);

  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  const [sent] = server.sent(change) as [{ validUntil: string }];
  expect(sent).toMatchObject({ jobIds: [SUBMITTED.id], version: LEO.version });
  expect(Date.parse(sent.validUntil)).toBe(Date.parse('2027-04-01T15:00:00Z'));
  await closed();
});

test('a text that is no day never saves the end before it', async () => {
  const server = vendors();
  const app = await openApp(ACCESSES, server);
  await press(app, 'Change the access of Leo Brandt');
  const dialog = await dialogOf('Change access');
  const day = dialog.getByRole<HTMLInputElement>('combobox', { name: /^Access until/ });
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await save(app, dialog);

  expect(await dialog.findByText(WRONG_VALUE)).toBeInTheDocument();
  expect(server.sent(`PUT ${ONE}/accesses/${LEO.id}`)).toEqual([]);
});

test('a text that is no time never saves the end before it', async () => {
  const server = vendors();
  const app = await openApp(ACCESSES, server);
  await press(app, 'Change the access of Leo Brandt');
  const dialog = await dialogOf('Change access');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Access until/ }));
  await save(app, dialog);

  await expectUnreadRefused();
  expect(server.sent(`PUT ${ONE}/accesses/${LEO.id}`)).toEqual([]);
});

test('another job for a person leaves the end of the access as it was, to the second', async () => {
  const change = `PUT ${ONE}/accesses/${LEO.id}`;
  const jobs = [JOB_LINE, { ...JOB_LINE, id: OTHER_OFFER.id, number: OTHER_OFFER.number, title: OTHER_OFFER.title }];
  const server = vendors({ [change]: () => undefined, [`GET ${ONE}/jobs`]: () => ({ items: jobs, total: jobs.length }) });
  const app = await openApp(ACCESSES, server);
  await press(app, 'Change the access of Leo Brandt');
  const dialog = await dialogOf('Change access');
  const field = await dialog.findByRole('button', { name: /^Jobs that the person sees/ });
  await app.user.click(field);
  await app.user.click(await listOf(field).findByRole('option', { name: /Clean the drains/, hidden: true }));
  await save(app, dialog);

  await waitFor(() => expect(server.sent(change)).toEqual([{
    validUntil: LEO.validUntil, jobIds: [SUBMITTED.id, OTHER_OFFER.id], opensOrders: false, version: LEO.version,
  }]));
});
