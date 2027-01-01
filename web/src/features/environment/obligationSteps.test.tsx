// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CONTRACT, CURRENT_LIMIT, DRAFT_LIMIT, ENDED_PERMIT, NOISE, OBLIGATIONS, onEnvironment, WASTE_WATER } from '../../../test/environment';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { FORM, PRESSURE, PUMP_ROUND } from '../../../test/procedures';
import { chooseEntry, listOf } from '../../../test/queries';
import { NIGHT } from '../../../test/teams';
import { CAN, ECE } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const WATER = `${OBLIGATIONS}/${WASTE_WATER.item.id}`;
const PAGE = `/environment/obligations/${WASTE_WATER.item.id}`;
const SAVED = 'Your changes are saved.';
const RELOAD = 'Load the current version';
const items = (all: object[]) => ({ items: all, total: all.length });
const server = (more: Record<string, Handler | Reply> = {}) => onEnvironment(new FakeApi({
  'GET /me': account({
    permissions: (['ViewWorkOrders', 'ManageWorkOrders', 'ApproveEnvironmentLimits'] as const).map((permission) => ({ permission, facilityIds: null })),
  }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-orders/assignees`]: () => items([CAN, ECE]),
  [`GET ${ORG}/teams`]: () => items([NIGHT]),
  [`GET ${ORG}/procedures`]: () => items([PUMP_ROUND]),
  [`GET ${ORG}/procedures/${PUMP_ROUND.id}/versions/2`]: () => ({
    number: 2, title: PUMP_ROUND.title, description: '', publishedAt: '2026-12-26T09:00:00Z', definition: FORM,
  }),
}), more);
const dialogOf = async () => within(await screen.findByRole('dialog'));
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

/** Without a waiting limit the next one can be written. */
const DECIDED = { ...WASTE_WATER, thresholds: [CURRENT_LIMIT] };

test('a limit is written with its reason, and a text that is no number is not saved', async () => {
  const add = `POST ${WATER}/thresholds`;
  const api = server({ [`GET ${WATER}`]: () => DECIDED, [add]: () => WASTE_WATER });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'New limit' }));
  const dialog = await dialogOf();
  const most = dialog.getByRole('spinbutton', { name: /^Highest value/ });
  await user.type(most, '5x5');
  await user.type(dialog.getByRole('textbox', { name: /^Reason for the limit/ }), ' New contract ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(most).toBeInvalid();
  expect(api.sent(add)).toEqual([]);

  await user.clear(most);
  await user.type(most, '5.5');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(await screen.findByText(SAVED)).toBeInTheDocument();
  expect(api.sent(add)).toEqual([{ least: null, most: 5.5, basis: 'New contract' }]);
});

test('another person approves the limit, and the page says so', async () => {
  const approve = `POST ${WATER}/thresholds/${DRAFT_LIMIT.id}/approve`;
  let now: object = WASTE_WATER;
  const api = server({
    [`GET ${WATER}`]: () => now,
    [approve]: () => {
      now = { ...WASTE_WATER, thresholds: [{ ...DRAFT_LIMIT, state: 'Approved', isCurrent: true, canDecide: false }, { ...CURRENT_LIMIT, isCurrent: false }] };
      return now;
    },
  });
  const { user } = await openApp(PAGE, api);
  // One limit waits, so nobody can write the next one yet.
  const button = await screen.findByRole('button', { name: 'Approve the limit' });
  expect(screen.queryByRole('button', { name: 'New limit' })).not.toBeInTheDocument();
  await user.click(button);
  const question = within(await screen.findByRole('alertdialog', { name: 'Approve the limit' }));
  expect(question.getByText(/New results are judged by this limit from now on/)).toHaveTextContent('Highest value: 5 bar');
  expect(api.sent(approve)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Approve the limit' }));
  expect(await screen.findByText(SAVED)).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Approve the limit' })).not.toBeInTheDocument());
  expect(api.sent(approve)).toHaveLength(1);
  // The limit is decided, so the next step stands where the buttons were.
  await waitFor(() => expect(screen.getByRole('button', { name: 'New limit' })).toHaveFocus());
});

test('a limit that somebody decided meanwhile offers the current version', async () => {
  const approve = `POST ${WATER}/thresholds/${DRAFT_LIMIT.id}/approve`;
  const api = server({ [approve]: () => problem(409, 'environment.already_decided') });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Approve the limit' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Approve the limit' })).getByRole('button', { name: 'Approve the limit' }));
  await expectAlert('Somebody has already decided about these limits.');
  expect(screen.queryByText(SAVED)).not.toBeInTheDocument();
  api.on({ [`GET ${WATER}`]: () => DECIDED });
  await user.click(screen.getByRole('button', { name: RELOAD }));
  await waitFor(() => expect(screen.queryByRole('button', { name: RELOAD })).not.toBeInTheDocument());
  expect(await screen.findByRole('button', { name: 'New limit' })).toBeInTheDocument();
});

test('refusing a limit asks for a reason', async () => {
  const refuse = `POST ${WATER}/thresholds/${DRAFT_LIMIT.id}/refuse`;
  const api = server({ [refuse]: () => DECIDED });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Refuse the limit' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Refuse the limit' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too high.');
  await user.click(dialog.getByRole('button', { name: 'Refuse the limit' }));
  await expectClosed();
  expect(api.sent(refuse)).toEqual([{ reason: 'Too high.' }]);
});

test('whoever wrote the limit reads that another person approves it', async () => {
  const own = { ...WASTE_WATER, thresholds: [{ ...DRAFT_LIMIT, canDecide: false }, CURRENT_LIMIT] };
  await openApp(PAGE, server({ [`GET ${WATER}`]: () => own }));
  expect(await screen.findByText('Another person has to approve this limit.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Approve the limit' })).not.toBeInTheDocument();
});

test('a document is renewed by a later one, and takes one file', async () => {
  const add = `POST ${WATER}/documents`;
  const upload = `POST ${WATER}/documents/${ENDED_PERMIT.id}/files`;
  let now: object = WASTE_WATER;
  const api = server({
    [`GET ${WATER}`]: () => now,
    [add]: () => WASTE_WATER,
    [upload]: () => {
      now = { ...WASTE_WATER, documents: [{ ...ENDED_PERMIT, file: CONTRACT.file }, CONTRACT] };
      return now;
    },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: `Renew ${ENDED_PERMIT.name}` }));
  const dialog = await dialogOf();
  expect(dialog.getByRole('textbox', { name: /^Name of the document/ })).toHaveValue(ENDED_PERMIT.name);
  await user.type(dialog.getByRole('textbox', { name: /^Document number/ }), 'DP-8');
  const until = dialog.getByRole('combobox', { name: /^Valid until/ });
  await user.type(until, 'soon');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(until).toBeInvalid());
  expect(api.sent(add)).toEqual([]);
  await user.clear(until);
  await user.type(until, '2027-12-31{Enter}');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(add)).toEqual([{ name: ENDED_PERMIT.name, documentNumber: 'DP-8', validUntil: '2027-12-31', renewsId: ENDED_PERMIT.id }]);

  // The contract has its file, so only the permit offers a place for one.
  expect(screen.queryByLabelText(/^File for Discharge contract/, { selector: 'input[type=file]' })).not.toBeInTheDocument();
  await user.upload(screen.getByLabelText(/^File for Discharge permit/, { selector: 'input[type=file]' }), chosenFile('permit.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  await waitFor(() => expect(api.asked(upload)).toEqual(['name=permit.pdf']));
  await waitFor(() => expect(screen.queryByLabelText(/^File for/, { selector: 'input[type=file]' })).not.toBeInTheDocument());
});

const record = (day: string) => `POST ${WATER}/periods/${day}/record`;
const enter = async (user: UserEvent) => {
  const [button] = await screen.findAllByRole('button', { name: /^Enter the record of/ });
  if (!button) {
    throw new Error('No period takes a record');
  }

  await user.click(button);
};

test('the button of a period shows a short text and has the period in its name', async () => {
  await openApp(PAGE, server());
  const [button] = await screen.findAllByRole('button', { name: /^Enter the record of .*2027/ });
  expect(button).toHaveTextContent(/^Enter the record$/);
});

test('the record of a period opens its form', async () => {
  const api = server({ [record('2027-01-01')]: () => ({ id: 'new-record' }) });
  const { user, address } = await openApp(PAGE, api);
  await enter(user);
  await waitFor(() => expect(address()).toBe('/inspections/new-record'));
  expect(api.sent(record('2027-01-01'))).toHaveLength(1);
});

test('a form that has changed is explained, and the page offers the current version', async () => {
  const api = server({ [record('2027-01-01')]: () => problem(409, 'environment.form_changed') });
  const { user, address } = await openApp(PAGE, api);
  await enter(user);
  await expectAlert('The newest version of the form does not measure this value in the same unit any more.');
  const before = api.asked(`GET ${WATER}`).length;
  await user.click(screen.getByRole('button', { name: RELOAD }));
  await waitFor(() => expect(api.asked(`GET ${WATER}`).length).toBeGreaterThan(before));
  await waitFor(() => expect(screen.queryByRole('button', { name: RELOAD })).not.toBeInTheDocument());
  expect(address()).toBe(PAGE);
});

test('whoever may only read gets no step', async () => {
  await openApp(`/environment/obligations/${NOISE.item.id}`, server());
  await screen.findByRole('heading', { level: 1, name: NOISE.item.name });
  for (const name of ['New limit', 'Add a document']) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }

  expect(screen.queryByRole('link', { name: 'Change the obligation' })).not.toBeInTheDocument();
});

const choose = async (user: UserEvent, label: RegExp, option: string) => {
  const field = screen.getByRole('combobox', { name: label });
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name: option, hidden: true }));
};

test('a new obligation names its site, its form and who is responsible', async () => {
  const create = `POST ${OBLIGATIONS}`;
  const api = server({ [create]: () => WASTE_WATER });
  const { user, address } = await openApp('/environment/obligations', api);
  await user.click(await screen.findByRole('link', { name: 'New obligation' }));
  await user.type(await screen.findByRole('textbox', { name: /^Name of the obligation/ }), 'Waste water');
  await user.type(screen.getByRole('textbox', { name: /^Where the obligation comes from/ }), 'Discharge contract');
  // A list with a search field opens from a button.
  await user.click(screen.getByRole('button', { name: /^Site/ }));
  await user.click(await screen.findByRole('option', { name: SITE.name, hidden: true }));
  await choose(user, /^Area/, 'Water');
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Person/ }), CAN.name);
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Form/ }), `${PUMP_ROUND.code} ${PUMP_ROUND.title}`);
  // Only a number with a unit can be compared with a limit.
  await screen.findByRole('combobox', { name: /^Measured value/ });
  await choose(user, /^Measured value/, 'Pressure (bar)');
  const first = screen.getByRole('combobox', { name: /^First day of the first period/ });
  await user.type(first, 'soon');
  await user.click(screen.getByRole('button', { name: 'Save the obligation' }));
  await waitFor(() => expect(first).toBeInvalid());
  expect(api.sent(create)).toEqual([]);

  await user.clear(first);
  await user.type(first, '2027-01-01{Enter}');
  await user.click(screen.getByRole('button', { name: 'Save the obligation' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(create)).toEqual([{
    facilityId: SITE.id, medium: 'Water', name: 'Waste water', source: 'Discharge contract', responsibleId: CAN.id, teamId: null, procedureId: PUMP_ROUND.id,
    fieldId: PRESSURE, periodUnit: 'Month', periodEvery: 1, startsOn: '2027-01-01', graceDays: 7, endsOn: null,
  }]);
});

test('another site asks first, because the responsible person belongs to the site', async () => {
  const { user } = await openApp('/environment/obligations/new', server());
  const site = await screen.findByRole('button', { name: /^Site/ });
  const chooseSite = async (name: string) => {
    await user.click(site);
    await user.click(await listOf(site).findByRole('option', { name, hidden: true }));
  };
  await chooseSite(SITE.name);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Person/ }), CAN.name);

  await chooseSite(OTHER_SITE.name);
  const question = { name: 'Change the site' };
  await user.click(within(await screen.findByRole('alertdialog', question)).getByRole('button', { name: 'Cancel' }));
  expect(site).toHaveTextContent(SITE.name);

  await chooseSite(OTHER_SITE.name);
  await user.click(within(await screen.findByRole('alertdialog', question)).getByRole('button', question));
  await waitFor(() => expect(site).toHaveTextContent(OTHER_SITE.name));

  // Nothing is left that could be lost, so the way back asks nothing.
  await chooseSite(SITE.name);
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(site).toHaveTextContent(SITE.name);
});

test('a change keeps the site and the form, and a change by somebody else offers the current version', async () => {
  const change = `PUT ${WATER}`;
  let version = WASTE_WATER.item.version;
  const api = server({
    [`GET ${WATER}`]: () => ({ ...WASTE_WATER, item: { ...WASTE_WATER.item, version } }),
    [change]: (body) => ((body as { version: number }).version === version ? WASTE_WATER : problem(409, 'version.conflict')),
  });
  const { user, address } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('link', { name: 'Change the obligation' }));
  const name = await screen.findByRole('textbox', { name: /^Name of the obligation/ });
  expect(screen.queryByRole('combobox', { name: /^Form/ })).not.toBeInTheDocument();
  version += 1;
  await user.clear(name);
  await user.type(name, 'Waste water');
  await user.click(screen.getByRole('button', { name: 'Save the obligation' }));
  await user.click(await screen.findByRole('button', { name: RELOAD }));
  await user.click(within(await screen.findByRole('alertdialog', { name: RELOAD })).getByRole('button', { name: RELOAD }));

  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Name of the obligation/ })).toHaveValue(WASTE_WATER.item.name));
  await user.click(screen.getByRole('button', { name: 'Save the obligation' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  const { source, responsible, endsOn } = WASTE_WATER.item;
  expect(api.sent(change).at(-1)).toEqual({ version, name: WASTE_WATER.item.name, source, responsibleId: responsible?.id, teamId: null, endsOn });
});
