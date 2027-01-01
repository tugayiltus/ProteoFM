// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CORRECTED, DOCUMENTS, FINDING_HISTORY, FINDING_LIST, FINDINGS, LEAKING, PROGRAM, QUEUES, RECORDS, UNSIGNED, workOf } from '../../../test/findings';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, administrator, NORTH } from '../../../test/people';
import { chooseEntry, groupOf, listOf, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CAN, JOB, PUMP_CHECK } from '../../../test/workOrders';
import type { FindingDetails } from './findings';

const ORG = `/orgs/${NORTH.id}`;
const RULE = `${ORG}/finding-rule`;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};
const READER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': READER,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/inspection-programs`]: () => items([PROGRAM]),
  [`GET ${FINDINGS}`]: () => items(FINDING_LIST.map(({ item }) => item)),
  [`GET ${QUEUES}/WaitingSignature`]: () => items([UNSIGNED]),
  [`GET ${QUEUES}/MissingEvidence`]: () => items([]),
  [`GET ${DOCUMENTS}`]: () => items([]),
  ...more,
});
const serverOf = (finding: FindingDetails, more: Record<string, Handler | Reply> = {}) => server({
  [`GET ${FINDINGS}/${finding.id}`]: () => finding,
  [`GET ${FINDINGS}/${finding.id}/history`]: () => items(FINDING_HISTORY),
  ...more,
});
const change = (finding: FindingDetails, step: string) => `POST ${FINDINGS}/${finding.id}/${step}`;
const keysOf = (api: FakeApi, route: string) => (
  api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

/** The name of a selector contains its value. */
async function choose(user: UserEvent, label: RegExp, option: string) {
  const selector = await screen.findByRole('combobox', { name: label });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

async function openDialog(user: UserEvent, name: string) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name }));
}

const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('the page begins with the open findings and shows who is responsible and what is late', async () => {
  const api = server();
  await openApp('/findings', api);
  const late = await rowOf('The seal leaks');
  expect(late.getByRole('link', { name: 'The seal leaks' })).toHaveAttribute('href', `/findings/${LEAKING.id}`);
  expect(late.getByText('Overdue')).toBeInTheDocument();
  expect((await rowOf('The guard is loose')).getByText('Can Demir')).toBeInTheDocument();
  expect(api.asked(`GET ${FINDINGS}`)[0]).toContain('state=Open');
});

test('a finding from a measurement shows the value, the limits and the last value, with a link to the work', async () => {
  const measured: FindingDetails = {
    ...LEAKING, canSeeInspection: false, item: { ...LEAKING.item, inspectionId: null, title: 'Inlet' },
    measurement: {
      quantity: 'Pressure', unit: 'Bar', least: 1, most: 6, value: 6.1, measuredAt: '2026-12-24T09:00:00Z',
      latest: { value: 5, measuredAt: '2026-12-24T10:00:00Z', isOutside: false },
    },
  };
  await openApp(`/findings/${measured.id}`, serverOf(measured, {
    [`GET ${FINDINGS}/${measured.id}/history`]: () => items([{ ...FINDING_HISTORY[0], action: 'finding.measured_inside', toName: null }]),
  }));
  expect(await screen.findByText('Measurement outside of the limit')).toBeInTheDocument();
  expect(screen.getByText(/^6\.1 bar, /)).toBeInTheDocument();
  expect(screen.getByText('Pressure in bar · from 1 · up to 6')).toBeInTheDocument();
  expect(screen.getByText(/^Measured again: 5 bar, /)).toBeInTheDocument();
  expect(screen.getByText('Within the limits')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: `${PUMP_CHECK.number} ${PUMP_CHECK.title}` })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(await screen.findByText('Measured again within the limits')).toBeInTheDocument();
});

test('a value that is still outside is named in words', async () => {
  const measurement: FindingDetails['measurement'] = {
    quantity: 'Acidity', unit: 'Ph', least: null, most: 8, value: 9, measuredAt: '2026-12-24T09:00:00Z',
    latest: { value: 8.5, measuredAt: '2026-12-24T10:00:00Z', isOutside: true },
  };
  await openApp(`/findings/${LEAKING.id}`, serverOf({ ...LEAKING, measurement }));
  expect(await screen.findByText('Still outside of the limits')).toBeInTheDocument();
  expect(screen.getByText('Acidity in pH · up to 8')).toBeInTheDocument();
});

test('a finding from an inspection shows no measurement', async () => {
  await openApp(`/findings/${LEAKING.id}`, serverOf(LEAKING));
  expect(await screen.findByText('Found during')).toBeInTheDocument();
  expect(screen.queryByText('Measurement outside of the limit')).not.toBeInTheDocument();
});

test('what can be done with a finding stands together at the top', async () => {
  const { unmount } = await openApp(`/findings/${CORRECTED.id}`, serverOf(CORRECTED));
  await screen.findByRole('heading', { level: 1, name: CORRECTED.item.title });
  expect((await groupOf('Next step')).getAllByRole('button').map(({ textContent }) => textContent)).toEqual(['Verify the correction']);
  unmount();

  // Whoever corrected it waits for a second person, and has nothing to press.
  await openApp(`/findings/${CORRECTED.id}`, serverOf({ ...CORRECTED, canVerify: false }));
  const waiting = await groupOf('Next step');
  expect(waiting.getByText('Another person has to verify this correction.')).toBeInTheDocument();
  expect(waiting.queryByRole('button')).toBeNull();
});

test('each queue is asked for by itself, for a site and a program', async () => {
  const api = server();
  const { user, address } = await openApp(`/findings?site=${SITE.id}&program=${PROGRAM.id}`, api);
  await screen.findByRole('link', { name: 'The seal leaks' });
  expect(screen.getByRole('combobox', { name: /^Severity/ })).toBeInTheDocument();
  for (const [option, state] of [
    ['Correction overdue', 'Overdue'], ['Waiting for verification', 'AwaitingVerification'], ['Closed in time', 'ClosedInTime'], ['Closed', 'Closed'],
  ] as const) {
    await choose(user, /^Queue/, option);
    await waitFor(() => {
      const query = new URLSearchParams(api.asked(`GET ${FINDINGS}`).at(-1));
      expect(Object.fromEntries(query)).toMatchObject({ state, facilityId: SITE.id, programId: PROGRAM.id });
    });
  }

  await choose(user, /^Queue/, 'Signature missing');
  const form = await rowOf('Pump round');
  expect(form.getByRole('link', { name: 'Pump round' })).toHaveAttribute('href', `/inspections/${UNSIGNED.id}`);
  expect(form.getByRole('link', { name: `${PUMP_CHECK.number} ${PUMP_CHECK.title}` })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(address()).toContain('queue=WaitingSignature');
  expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${QUEUES}/WaitingSignature`).at(-1)))).toMatchObject({
    facilityId: SITE.id, programId: PROGRAM.id,
  });
  // A form has no severity.
  expect(screen.queryByRole('combobox', { name: /^Severity/ })).not.toBeInTheDocument();

  await choose(user, /^Queue/, 'Evidence missing');
  expect(await screen.findByText('No form waits here.')).toBeInTheDocument();
});

test('a program belongs to one site, so taking the site away takes the program away too', async () => {
  const { user, address } = await openApp(`/findings?queue=Overdue&site=${SITE.id}&program=${PROGRAM.id}`, server());
  await user.click(await screen.findByRole('button', { name: 'Clear Site' }));
  await waitFor(() => expect(address()).toBe('/findings?queue=Overdue'));
});

test('a finding gets a responsible person, and a due time that nobody touched keeps its seconds', async () => {
  const assign = change(LEAKING, 'assign');
  const api = serverOf(LEAKING, { [`GET ${ORG}/work-orders/assignees`]: () => items([CAN]), [assign]: () => LEAKING });
  const { user } = await openApp(`/findings/${LEAKING.id}`, api);
  const dialog = await openDialog(user, 'Assign the correction');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(api.sent(assign)).toEqual([]);
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Responsible/ }), 'Can Demir');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(assign)).toEqual([{ version: 3, severity: 'High', responsibleId: CAN.id, dueAt: '2027-01-04T21:30:15Z' }]);
});

test('a late finding keeps its due time while only the severity changes', async () => {
  const dueAt = '2026-12-20T08:15:30Z';
  const late = { ...LEAKING, item: { ...LEAKING.item, state: 'InCorrection' as const, dueAt, responsibleId: CAN.id, responsibleName: CAN.name } };
  const assign = change(late, 'assign');
  const api = serverOf(late, { [assign]: () => late });
  const { user } = await openApp(`/findings/${late.id}`, api);
  const dialog = await openDialog(user, 'Assign the correction');
  await choose(user, /^Severity/, 'Low');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(assign)).toEqual([{ version: 3, severity: 'Low', responsibleId: CAN.id, dueAt }]);
});

test('a correction is not assigned while its due time cannot be read', async () => {
  const assign = change(LEAKING, 'assign');
  const api = serverOf(LEAKING, { [`GET ${ORG}/work-orders/assignees`]: () => items([CAN]) });
  const { user } = await openApp(`/findings/${LEAKING.id}`, api);
  const dialog = await openDialog(user, 'Assign the correction');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Responsible/ }), 'Can Demir');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Due/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectUnreadRefused();
  expect(api.sent(assign)).toEqual([]);
});

test('a finding whose place has open work already says that it is closed by hand', async () => {
  const followed = { ...LEAKING, canCreateOrder: false, canCorrect: true, isFollowedElsewhere: true };
  await openApp(`/findings/${LEAKING.id}`, serverOf(followed));
  expect(await screen.findByText(/^An earlier report of this place already has open work/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Create corrective work' })).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Record the correction' })).toBeInTheDocument();
});

test('corrective work is ordered once, and after a lost answer the same request goes again', async () => {
  const order = change(LEAKING, 'create-order');
  const api = serverOf(LEAKING, { [order]: lost });
  const { user } = await openApp(`/findings/${LEAKING.id}`, api);
  const button = await screen.findByRole('button', { name: 'Create corrective work' });
  await user.click(button);
  await screen.findByText(/^It is not certain that this was saved/);
  const { id, number, title } = JOB;
  const ordered = { ...LEAKING, item: { ...LEAKING.item, correctiveWork: workOf(JOB) }, canCreateOrder: false };
  api.on({ [order]: () => ordered, [`GET ${FINDINGS}/${LEAKING.id}`]: () => ordered });
  await user.click(button);
  expect(await screen.findByRole('link', { name: `${number} ${title}` })).toHaveAttribute('href', `/work-orders/${id}`);
  expect(screen.queryByRole('button', { name: 'Create corrective work' })).not.toBeInTheDocument();
  const [first, second] = keysOf(api, order);
  expect(first).toBeTruthy();
  expect(second).toBe(first);
});

test('a correction needs its cause and what was done', async () => {
  const mine = { ...LEAKING, canCorrect: true };
  const correct = change(mine, 'correct');
  const api = serverOf(mine, { [correct]: () => mine });
  const { user } = await openApp(`/findings/${mine.id}`, api);
  const dialog = await openDialog(user, 'Record the correction');
  await user.type(dialog.getByRole('textbox', { name: /^Cause/ }), 'The seal is old.');
  await user.click(dialog.getByRole('button', { name: 'Hand over for verification' }));
  expect(api.sent(correct)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^What was done/ }), ' A new seal is in. ');
  await user.click(dialog.getByRole('button', { name: 'Hand over for verification' }));
  await expectClosed();
  expect(api.sent(correct)).toEqual([{ version: 3, rootCause: 'The seal is old.', correction: 'A new seal is in.', prevention: null }]);
});

test('a second person judges with a reason, and the decision of before stays on the page', async () => {
  const verify = change(CORRECTED, 'verify');
  const api = serverOf(CORRECTED, { [verify]: () => CORRECTED });
  const { user } = await openApp(`/findings/${CORRECTED.id}`, api);
  const [latest, earlier] = within(await screen.findByRole('list', { name: 'Corrections' })).getAllByRole('listitem');
  expect(latest).toHaveTextContent('New bolts are in.');
  expect(earlier).toHaveTextContent('Former member');
  expect(earlier).toHaveTextContent('Not enough');
  expect(earlier).toHaveTextContent('It came loose again.');

  const dialog = await openDialog(user, 'Verify the correction');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It still moves.');
  // Nothing is chosen at first, and without a choice nothing leaves the browser.
  await user.click(dialog.getByRole('button', { name: 'Save the decision' }));
  expect(api.sent(verify)).toEqual([]);
  await user.click(dialog.getByRole('radio', { name: 'Not enough' }));
  await user.click(dialog.getByRole('button', { name: 'Save the decision' }));
  await expectClosed();
  expect(api.sent(verify)).toEqual([{ version: 8, passed: false, reason: 'It still moves.' }]);
});

test('whoever corrected sees that another person has to verify', async () => {
  await openApp(`/findings/${CORRECTED.id}`, serverOf({ ...CORRECTED, canVerify: false }));
  expect(await screen.findByText('Another person has to verify this correction.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Verify the correction' })).not.toBeInTheDocument();
});

test('the server can still refuse a verification, and the page says why', async () => {
  const api = serverOf(CORRECTED, { [change(CORRECTED, 'verify')]: () => problem(403, 'finding.not_independent') });
  const { user } = await openApp(`/findings/${CORRECTED.id}`, api);
  const dialog = await openDialog(user, 'Verify the correction');
  await user.click(dialog.getByRole('radio', { name: 'Enough' }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It holds.');
  await user.click(dialog.getByRole('button', { name: 'Save the decision' }));
  await expectAlert('Another person has to verify this, because you had a part in the correction.');
});

test('a closed finding is opened again with a reason', async () => {
  const closed = { ...CORRECTED, item: { ...CORRECTED.item, state: 'Closed' as const }, canVerify: false, canReopen: true };
  const reopen = change(closed, 'reopen');
  const api = serverOf(closed, { [reopen]: () => closed });
  const { user } = await openApp(`/findings/${closed.id}`, api);
  const dialog = await openDialog(user, 'Open again');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It is loose once more.');
  await user.click(dialog.getByRole('button', { name: 'Open again' }));
  await expectClosed();
  expect(api.sent(reopen)).toEqual([{ version: 8, reason: 'It is loose once more.' }]);
});

test('the records of an inspection are read only by whoever may see the inspection', async () => {
  const api = serverOf(LEAKING, { [`GET ${DOCUMENTS}`]: () => items(RECORDS) });
  await openApp(`/findings/${LEAKING.id}`, api);
  expect(await screen.findByRole('list', { name: 'Maintenance records' })).toBeInTheDocument();
  expect(api.asked(`GET ${DOCUMENTS}`)[0]).toContain(`inspectionId=${LEAKING.item.inspectionId}`);
  expect(screen.getByRole('link', { name: 'Inspection' })).toHaveAttribute('href', `/inspections/${LEAKING.item.inspectionId}`);
});

test('whoever may not see the inspection gets the finding without an error', async () => {
  const api = serverOf({ ...LEAKING, canSeeInspection: false }, { [`GET ${DOCUMENTS}`]: () => problem(404, 'not_found') });
  await openApp(`/findings/${LEAKING.id}`, api);
  await screen.findByRole('table', { name: 'History' });
  expect(api.asked(`GET ${DOCUMENTS}`)).toEqual([]);
  expect(screen.queryByRole('link', { name: 'Inspection' })).not.toBeInTheDocument();
  expect(alertText()).toBe('');
});

test('work that the person may not open shows only its number, its state and its team', async () => {
  const closed = { number: '2026-00031', status: 'InProgress', teamName: 'Night shift', details: null } as const;
  await openApp(`/findings/${LEAKING.id}`, serverOf({ ...LEAKING, item: { ...LEAKING.item, work: closed } }));
  expect(await screen.findByText(closed.number)).toBeInTheDocument();
  expect(screen.getByText('In progress')).toBeInTheDocument();
  expect(screen.getByText('Team: Night shift')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: new RegExp(closed.number) })).not.toBeInTheDocument();
});

test('the history names every step and the new responsible person', async () => {
  await openApp(`/findings/${LEAKING.id}`, serverOf(LEAKING));
  const table = within(await screen.findByRole('table', { name: 'History' }));
  expect(table.getByText('Correction assigned')).toBeInTheDocument();
  expect(table.getByText(/Can Demir/)).toBeInTheDocument();
  expect(table.getByText('Finding recorded')).toBeInTheDocument();
});

test('the rule for automatic work is changed', async () => {
  let rule = { automaticWork: 'Never', version: 2 };
  const api = server({
    'GET /me': administrator(), [`GET ${RULE}`]: () => rule,
    [`PUT ${RULE}`]: () => (rule = { automaticWork: 'CriticalOnly', version: 3 }),
  });
  const { user } = await openApp('/admin/finding-rule', api);
  await user.click(await screen.findByRole('radio', { name: 'Only for critical findings' }));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${RULE}`)).toEqual([{ version: 2, automaticWork: 'CriticalOnly' }]));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  await user.click(screen.getByRole('radio', { name: 'Never' }));
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
});

test('the work of a finding shows the own name of its state', async () => {
  const finding = { ...LEAKING, item: { ...LEAKING.item, correctiveWork: workOf(JOB) }, canCreateOrder: false };
  await openApp(`/findings/${LEAKING.id}`, serverOf(finding, {
    'GET /me': account({ ...READER, statusNames: [{ status: JOB.status, names: { en: 'On the way' } }] }),
  }));
  expect(await screen.findByText('On the way')).toBeInTheDocument();
});

test('a finding names the piece and says that another company is needed, only when both are known', async () => {
  const { unmount } = await openApp(`/findings/${LEAKING.id}`, serverOf({ ...LEAKING, serialNumber: 'SN-7', needsService: true }));
  expect(await screen.findByText('SN-7')).toBeInTheDocument();
  expect(screen.getByText('Another company is needed for it. Nothing has been ordered.')).toBeInTheDocument();
  unmount();
  await openApp(`/findings/${LEAKING.id}`, serverOf(LEAKING));
  expect(await screen.findByText('Severity')).toBeInTheDocument();
  expect(screen.queryByText('Serial number')).not.toBeInTheDocument();
  expect(screen.queryByText('Another company is needed for it. Nothing has been ordered.')).not.toBeInTheDocument();
});
