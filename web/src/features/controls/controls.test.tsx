// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import {
  BEYOND, CALIBRATIONS, CERTIFICATES, CONTROLS, LAST_CONTROLS, onControls, OUTSIDE, PASSED_RECORD, RESTING, VESSEL, WAITING, YEARLY,
} from '../../../test/controls';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { SITE, TREE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CAN, ECE } from '../../../test/workOrders';
import type { Permission } from '../../api/session';

const ORG = `/orgs/${NORTH.id}`;
const NO_GUARANTEE = 'This record is no guarantee that a law or a standard is met.';
const NOT_CERTAIN = /^It is not certain that this was saved/;
const PUMP = `${BOOSTER.name} (${BOOSTER.code})`;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const MANAGER = may('ViewLocations', 'ViewMembers', 'ViewAssets', 'ManageAssets', 'ViewWorkOrders', 'ManageWorkOrders');
const PLANNER = may('ViewLocations', 'ViewAssets', 'ManageAssets', 'ViewWorkOrders', 'ManageWorkOrders');
const READER = may('ViewLocations', 'ViewAssets');

const server = (more: Record<string, Handler | Reply> = {}) => onControls(new FakeApi({
  'GET /me': MANAGER,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/assets`]: () => items(ASSETS.map(itemOf)),
  [`GET ${ORG}/members`]: () => items(MEMBERS),
  [`GET ${ORG}/work-orders/assignees`]: () => items([CAN, ECE]),
})).on(more);
const queryOf = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const keysOf = (api: FakeApi, route: string) => (
  api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

type Part = Pick<typeof screen, 'findByRole'>;

/** The name of a selector contains its value. */
async function choose(user: UserEvent, part: Part, label: RegExp, option: string) {
  const selector = await part.findByRole('combobox', { name: label });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

async function openDialog(user: UserEvent, name: string, title = name) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name: title }));
}
type Dialog = Awaited<ReturnType<typeof openDialog>>;

const save = (user: UserEvent, dialog: Dialog, name = 'Save') => user.click(dialog.getByRole('button', { name }));
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
const typeDay = (user: UserEvent, dialog: Dialog, label: RegExp, day: string) => user.type(dialog.getByLabelText(label), `${day}{Enter}`);

async function choosePump(user: UserEvent, dialog: Dialog) {
  await choose(user, dialog, /^Site/, SITE.name);
  await user.click(await dialog.findByRole('combobox', { name: /^Asset/ }));
  await user.click(await screen.findByRole('option', { name: PUMP, hidden: true }));
  // A moment later the focus moves to the choice, and keys typed before that would be lost.
  await waitFor(() => expect(dialog.getByRole('button', { name: new RegExp(BOOSTER.name) })).toHaveFocus());
}

async function describeControl(user: UserEvent, dialog: Dialog) {
  await choosePump(user, dialog);
  await user.type(dialog.getByRole('textbox', { name: /^Name of the control/ }), ' Yearly test ');
  await choose(user, dialog, /^Kind of control/, 'Safety test');
  await user.type(dialog.getByRole('spinbutton', { name: /^Length of the interval/ }), '12');
  await typeDay(user, dialog, /^Next due/, '2027-03-01');
}
const TERMS = {
  title: 'Yearly test', type: 'SafetyTest', inspectorId: BORA.id, outsideBody: null, standard: null, unit: 'Month', every: 12, nextDueOn: '2027-03-01', reminderDays: 14,
};

test('the controls show their state in words, who inspects and when, and that they are no guarantee', async () => {
  await openApp('/checks', server());
  expect(await screen.findByRole('heading', { level: 1, name: 'Checks' })).toBeInTheDocument();
  const late = await rowOf(YEARLY.title);
  expect(late.getByRole('link', { name: YEARLY.title })).toHaveAttribute('href', `/checks/controls/${YEARLY.id}`);
  expect(late.getByRole('link', { name: PUMP })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(late.getByText('Overdue')).toBeInTheDocument();
  expect(late.getByText('Jan 2, 2027')).toBeInTheDocument();
  expect(late.getByText(BORA.displayName)).toBeInTheDocument();
  expect((await rowOf(OUTSIDE.title)).getByText('Nordic Inspection')).toBeInTheDocument();
  expect((await rowOf(RESTING.title)).getByText('Not in use')).toBeInTheDocument();
  expect(screen.getByText(NO_GUARANTEE)).toBeInTheDocument();
});

test('the filters go to the server and stay in the address, and another list keeps only the site', async () => {
  const api = server();
  const { user, address } = await openApp(`/checks?site=${SITE.id}`, api);
  await rowOf(YEARLY.title);
  await choose(user, screen, /^Kind of control/, 'Safety test');
  await choose(user, screen, /^State/, 'Due soon');
  await user.click(screen.getByRole('switch', { name: 'Only my controls' }));
  await waitFor(() => expect(queryOf(api, `GET ${CONTROLS}`)).toEqual({
    facilityId: SITE.id, type: 'SafetyTest', state: 'DueSoon', mine: 'true', page: '1', pageSize: '25',
  }));

  await choose(user, screen, /^List/, 'Certificates');
  const row = await rowOf(VESSEL.name);
  expect(row.getByRole('link', { name: VESSEL.name })).toHaveAttribute('href', `/checks/certificates/${VESSEL.id}`);
  expect(row.getByText('Valid')).toBeInTheDocument();
  expect(address()).toContain('view=certificates');
  expect(address()).not.toContain('mine');
  await user.click(screen.getByRole('switch', { name: 'Only those that end soon or have ended' }));
  await waitFor(() => expect(queryOf(api, `GET ${CERTIFICATES}/expiring`)).toEqual({ facilityId: SITE.id, days: '60', page: '1', pageSize: '25' }));

  await choose(user, screen, /^List/, 'Measurements');
  await user.click(await screen.findByRole('switch', { name: 'Only outside the tolerance' }));
  await waitFor(() => expect(queryOf(api, `GET ${CALIBRATIONS}`)).toMatchObject({ facilityId: SITE.id, isWithinTolerance: 'false' }));
});

test('a reader sees the lists and can change nothing', async () => {
  const { user } = await openApp('/checks', server({ 'GET /me': READER }));
  await rowOf(YEARLY.title);
  expect(screen.queryByRole('button', { name: 'New control' })).not.toBeInTheDocument();
  const list = screen.getByRole('combobox', { name: /^List/ });
  await user.click(list);
  await listOf(list).findByRole('option', { name: 'Measurements', hidden: true });
  expect(listOf(list).queryByRole('option', { name: 'Last controls of finished work', hidden: true })).not.toBeInTheDocument();
});

test('a control names one member, and is sent once although the answer is lost', async () => {
  const create = `POST ${CONTROLS}`;
  const api = server({ [create]: lost });
  const { user } = await openApp('/checks', api);
  const dialog = await openDialog(user, 'New control');
  await save(user, dialog);
  expect(api.sent(create)).toEqual([]);
  await describeControl(user, dialog);
  await user.click(await dialog.findByRole('button', { name: `Choose ${BORA.displayName}` }));
  await save(user, dialog);
  expect(await dialog.findByText(NOT_CERTAIN)).toBeInTheDocument();

  api.on({ [create]: () => YEARLY });
  await save(user, dialog);
  await expectClosed();
  const body = { assetId: BOOSTER.id, terms: TERMS };
  expect(api.sent(create)).toEqual([body, body]);
  const [first, second] = keysOf(api, create);
  expect(first).toBeTruthy();
  expect(second).toBe(first);
  // Only people who may work in the site are offered.
  expect(queryOf(api, `GET ${ORG}/members`)).toMatchObject({ worksIn: SITE.id });
});

test('an outside body takes the place of the member', async () => {
  const create = `POST ${CONTROLS}`;
  const api = server({ [create]: () => OUTSIDE });
  const { user } = await openApp('/checks', api);
  const dialog = await openDialog(user, 'New control');
  await describeControl(user, dialog);
  await user.click(await dialog.findByRole('button', { name: `Choose ${BORA.displayName}` }));
  await choose(user, dialog, /^Who inspects/, 'Outside body');
  expect(dialog.queryByRole('list', { name: 'Inspector' })).not.toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Name of the outside body/ }), 'Nordic Inspection');
  await save(user, dialog);
  await expectClosed();
  expect(api.sent(create)).toEqual([{ assetId: BOOSTER.id, terms: { ...TERMS, inspectorId: null, outsideBody: 'Nordic Inspection' } }]);
});

test('whoever may not see the members chooses the inspector among the technicians of the site', async () => {
  const create = `POST ${CONTROLS}`;
  const api = server({ 'GET /me': PLANNER, [create]: () => YEARLY });
  const { user } = await openApp('/checks', api);
  const dialog = await openDialog(user, 'New control');
  await describeControl(user, dialog);
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Inspector/ }), CAN.name);
  await save(user, dialog);
  await expectClosed();
  expect(api.sent(create)).toEqual([{ assetId: BOOSTER.id, terms: { ...TERMS, inspectorId: CAN.id } }]);
  expect(queryOf(api, `GET ${ORG}/work-orders/assignees`)).toMatchObject({ facilityId: SITE.id });
  expect(api.asked(`GET ${ORG}/members`)).toEqual([]);
});

test('the page of a control shows every record, and nothing there can be changed', async () => {
  await openApp(`/checks/controls/${YEARLY.id}`, server());
  expect(await screen.findByRole('heading', { level: 1, name: YEARLY.title })).toBeInTheDocument();
  expect(screen.getByText('Pressure equipment rules')).toBeInTheDocument();
  expect(screen.getByText(NO_GUARANTEE)).toBeInTheDocument();
  const table = within(await screen.findByRole('table', { name: 'Records' }));
  expect(table.getByText('Failed')).toBeInTheDocument();
  expect(table.getByText('Passed')).toBeInTheDocument();
  expect(table.getByText('The valve opens too late.')).toBeInTheDocument();
  expect(table.getByText('Was due on Jan 2, 2026')).toBeInTheDocument();
  // Whoever recorded the older one is no member any more.
  expect(table.getByText('Former member')).toBeInTheDocument();
  expect(table.queryByRole('button')).not.toBeInTheDocument();
});

test('a control is recorded with the version that was read', async () => {
  const record = `POST ${CONTROLS}/${YEARLY.id}/records`;
  const api = server({ [record]: () => problem(422, 'control.in_the_future', { errors: { performedOn: ['control.in_the_future'] } }) });
  const { user } = await openApp(`/checks/controls/${YEARLY.id}`, api);
  const dialog = await openDialog(user, 'Record a control');
  await save(user, dialog);
  expect(api.sent(record)).toEqual([]);
  await typeDay(user, dialog, /^Day of the control/, '2027-01-03');
  await choose(user, dialog, /^Result/, 'Failed');
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), ' Too late ');
  await save(user, dialog);
  await waitFor(() => expect(dialog.getByLabelText(/^Day of the control/)).toBeInvalid());

  api.on({ [record]: () => PASSED_RECORD });
  await save(user, dialog);
  await expectClosed();
  expect(api.sent(record).at(-1)).toEqual({ version: 3, performedOn: '2027-01-03', outcome: 'Failed', note: 'Too late' });
});

test('the inspector records without the right to change the plan, and nobody else does', async () => {
  const mine = server({ 'GET /me': READER, [`GET ${CONTROLS}`]: () => items([YEARLY]) });
  await openApp(`/checks/controls/${YEARLY.id}`, mine);
  expect(await screen.findByRole('button', { name: 'Record a control' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Change the control' })).not.toBeInTheDocument();
  expect(queryOf(mine, `GET ${CONTROLS}`)).toMatchObject({ mine: 'true', assetId: BOOSTER.id });
});

test('a member who does not inspect gets no button to record', async () => {
  const api = server({ 'GET /me': READER, [`GET ${CONTROLS}`]: () => items([]) });
  await openApp(`/checks/controls/${YEARLY.id}`, api);
  await screen.findByRole('table', { name: 'Records' });
  await waitFor(() => expect(api.asked(`GET ${CONTROLS}`)).toHaveLength(1));
  expect(screen.queryByRole('button', { name: 'Record a control' })).not.toBeInTheDocument();
});

test('a control that is out of use takes no record, and can be put into use again', async () => {
  const change = `PUT ${CONTROLS}/${RESTING.id}`;
  const api = server({ [change]: () => RESTING });
  const { user } = await openApp(`/checks/controls/${RESTING.id}`, api);
  const dialog = await openDialog(user, 'Change the control');
  expect(screen.queryByRole('button', { name: 'Record a control' })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('switch', { name: 'The control is in use' }));
  await save(user, dialog);
  await expectClosed();
  expect(api.sent(change)).toEqual([{
    version: 3, isActive: true, terms: {
      title: RESTING.title, type: 'LegalInspection', inspectorId: BORA.id, outsideBody: null, standard: 'Pressure equipment rules', unit: 'Month', every: 12,
      nextDueOn: '2027-01-02', reminderDays: 14,
    },
  }]);
});

test('a certificate is added for an asset', async () => {
  const create = `POST ${CERTIFICATES}`;
  const api = server({ [create]: () => VESSEL });
  const { user } = await openApp('/checks?view=certificates', api);
  const dialog = await openDialog(user, 'New certificate');
  await choosePump(user, dialog);
  await user.type(dialog.getByRole('textbox', { name: /^Name of the certificate/ }), 'Vessel');
  await user.type(dialog.getByRole('textbox', { name: /^Document number/ }), ' PV-1 ');
  await user.type(dialog.getByRole('textbox', { name: /^Issued by/ }), 'Nordic Inspection');
  await typeDay(user, dialog, /^Valid from/, '2027-01-01');
  await typeDay(user, dialog, /^Valid until/, '2028-01-01');
  await save(user, dialog);
  await expectClosed();
  expect(api.sent(create)).toEqual([{
    assetId: BOOSTER.id, name: 'Vessel', terms: { documentNumber: 'PV-1', issuer: 'Nordic Inspection', validFrom: '2027-01-01', validUntil: '2028-01-01' },
  }]);
});

test('a dialog says when its sites cannot be read', async () => {
  const api = server({ [`GET ${ORG}/locations/tree`]: () => problem(403, 'auth.forbidden') });
  const { user } = await openApp('/checks?view=certificates', api);
  const dialog = await openDialog(user, 'New certificate');
  expect(await dialog.findByText('You are not allowed to do this.')).toBeInTheDocument();
});

test('a certificate keeps its earlier version with its document, and a renewal adds one', async () => {
  const renew = `POST ${CERTIFICATES}/${VESSEL.id}/renew`;
  const api = server({ [renew]: () => problem(422, 'certificate.ends_no_later', { errors: { validUntil: ['certificate.ends_no_later'] } }) });
  const { user } = await openApp(`/checks/certificates/${VESSEL.id}`, api);
  expect(await screen.findByRole('heading', { name: 'Version 2' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'Version 1' })).toBeInTheDocument();
  expect(screen.getByText('Ended')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: /vessel-2025\.pdf/ })).toBeInTheDocument();
  expect(screen.getByText(NO_GUARANTEE)).toBeInTheDocument();

  const dialog = await openDialog(user, 'Renew the certificate');
  // The issuer is most often the same.
  expect(dialog.getByRole('textbox', { name: /^Issued by/ })).toHaveValue('Nordic Inspection');
  await user.type(dialog.getByRole('textbox', { name: /^Document number/ }), 'PV-2027-1');
  await typeDay(user, dialog, /^Valid from/, '2027-01-15');
  await typeDay(user, dialog, /^Valid until/, '2027-01-31');
  await save(user, dialog);
  await waitFor(() => expect(dialog.getByLabelText(/^Valid until/)).toBeInvalid());
  expect(api.sent(renew)).toEqual([{
    version: 2, terms: { documentNumber: 'PV-2027-1', issuer: 'Nordic Inspection', validFrom: '2027-01-15', validUntil: '2027-01-31' },
  }]);
});

test('a version takes one document, and the page then shows it', async () => {
  const [version] = VESSEL.versions;
  const upload = `POST ${CERTIFICATES}/${VESSEL.id}/versions/${version?.id}/files`;
  let current = VESSEL;
  const file = { id: '0199b3a0-0000-7000-8000-00000000d222', name: 'vessel.pdf', contentType: 'application/pdf', scanState: 'Clean' as const };
  const api = server({
    [`GET ${CERTIFICATES}/${VESSEL.id}`]: () => current,
    [upload]: () => {
      current = { ...VESSEL, versions: VESSEL.versions.map((one) => (one === version ? { ...one, file } : one)) };
      return current;
    },
  });
  const { user } = await openApp(`/checks/certificates/${VESSEL.id}`, api);
  const input = await screen.findByLabelText(/^Document of version 2/, { selector: 'input[type=file]' });
  expect(screen.queryByLabelText(/^Document of version 1/, { selector: 'input[type=file]' })).not.toBeInTheDocument();
  await user.upload(input, chosenFile('vessel.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByRole('link', { name: /vessel\.pdf/ })).toBeInTheDocument();
  expect(api.asked(upload)).toEqual(['name=vessel.pdf']);
  await waitFor(() => expect(screen.queryByLabelText(/^Document of version/, { selector: 'input[type=file]' })).not.toBeInTheDocument());
});

test('a measurement shows every digit and the word of the server, and leads to its finding', async () => {
  await openApp('/checks?view=measurements', server());
  const beyond = await rowOf(BEYOND.name);
  expect(beyond.getByText('6.2501 bar')).toBeInTheDocument();
  expect(beyond.getByText('Expected 6 bar, tolerance 0.25 bar')).toBeInTheDocument();
  expect(beyond.getByText('Outside the tolerance')).toBeInTheDocument();
  expect(beyond.getByRole('link', { name: 'Finding' })).toHaveAttribute('href', `/findings/${BEYOND.findingId}`);
  const inside = await rowOf('Outlet pressure');
  expect(inside.getByText('Inside the tolerance')).toBeInTheDocument();
  expect(inside.queryByRole('link', { name: 'Finding' })).not.toBeInTheDocument();
});

test('a measurement is sent as it was read, without a judgement of the browser', async () => {
  const create = `POST ${CALIBRATIONS}`;
  const api = server({ [create]: () => BEYOND });
  const { user } = await openApp('/checks?view=measurements', api);
  const dialog = await openDialog(user, 'Record a measurement');
  await choosePump(user, dialog);
  await user.type(dialog.getByRole('textbox', { name: /^What was measured/ }), 'Inlet pressure');
  await user.type(dialog.getByRole('textbox', { name: /^Unit of measurement/ }), 'bar');
  await user.type(dialog.getByRole('spinbutton', { name: /^Reference value/ }), '6');
  await user.type(dialog.getByRole('spinbutton', { name: /^Tolerance/ }), '0.25');
  await user.type(dialog.getByRole('spinbutton', { name: /^Measured value/ }), '6.2501');
  await user.type(dialog.getByRole('combobox', { name: /^Measured at/ }), '2027-01-04{Enter}');
  // The day brings the time of now with it.
  await user.clear(dialog.getByRole('textbox', { name: /^Measured at/ }));
  await user.type(dialog.getByRole('textbox', { name: /^Measured at/ }), '11:00 AM');
  await user.tab();
  await save(user, dialog);
  await expectClosed();
  // The clock of the person is three hours ahead of UTC.
  expect(api.sent(create)).toEqual([{
    assetId: BOOSTER.id, name: 'Inlet pressure', referenceValue: 6, tolerance: 0.25, measuredValue: 6.2501, unit: 'bar', measuredAt: '2027-01-04T08:00:00.000Z', note: null,
  }]);
});

test('a measurement is not sent while its time cannot be read', async () => {
  const api = server();
  const { user } = await openApp('/checks?view=measurements', api);
  const dialog = await openDialog(user, 'Record a measurement');
  await choosePump(user, dialog);
  await user.type(dialog.getByRole('textbox', { name: /^What was measured/ }), 'Inlet pressure');
  await user.type(dialog.getByRole('textbox', { name: /^Unit of measurement/ }), 'bar');
  await user.type(dialog.getByRole('spinbutton', { name: /^Reference value/ }), '6');
  await user.type(dialog.getByRole('spinbutton', { name: /^Tolerance/ }), '0.25');
  await user.type(dialog.getByRole('spinbutton', { name: /^Measured value/ }), '6.1');
  await user.type(dialog.getByRole('combobox', { name: /^Measured at/ }), '2027-01-04{Enter}');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Measured at/ }));
  await save(user, dialog);
  await expectUnreadRefused();
  expect(api.sent(`POST ${CALIBRATIONS}`)).toEqual([]);
});

test('a planner gives a last control to somebody else, and a refused person stays in the dialog', async () => {
  const assign = `POST ${LAST_CONTROLS}/${WAITING.id}/assign`;
  const api = server({ [assign]: () => problem(422, 'control.not_independent') });
  const { user } = await openApp('/checks?view=lastControls', api);
  const work = `${WAITING.work.number} ${WAITING.work.title}`;
  const waiting = await rowOf(work);
  expect(waiting.getByText('Waits for the control')).toBeInTheDocument();
  expect(waiting.queryByText('Repeated control')).not.toBeInTheDocument();
  expect(screen.getByText('Repeated control')).toBeInTheDocument();
  const dialog = await openDialog(user, `Assign the control of ${work}`, 'Assign the control');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Inspector/ }), CAN.name);
  await save(user, dialog, 'Assign the control');
  await expectAlert('This person took part in the work. Choose somebody else for the last control.');
  expect(dialog.getByRole('button', { name: new RegExp(CAN.name) })).toBeInTheDocument();
  expect(api.sent(assign)).toEqual([{ version: 1, assigneeId: CAN.id }]);
});
