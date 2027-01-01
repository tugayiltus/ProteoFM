// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { ADA, BORA, CEM } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { IN_STEPS, NEXT_STEP, OWN_STEP, POWER_RULE } from '../../../test/requestRouting';
import { OPERATIONS } from '../../../test/teams';
import { PUMP_CHECK } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/approvals`;
const STEP = `${ORG}/work-orders/${IN_STEPS.id}/approval-steps/${OWN_STEP.id}`;
const DONE = { id: IN_STEPS.id, version: 2 };

const queue = (more: Record<string, Handler | Reply> = {}, item: object = IN_STEPS) => new FakeApi({
  'GET /me': administrator({ permissions: WHOLE_ORGANIZATION }),
  [LIST]: () => ({ items: [item], total: 1 }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/request-categories`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/departments`]: () => ({ items: [OPERATIONS], total: 1 }),
  [`GET ${ORG}/work-orders/${IN_STEPS.id}/approvers`]: () => ({ items: [ADA, CEM].map(({ id, displayName }) => ({ id, name: displayName, isActive: true })), total: 2 }),
  ...more,
});

async function open(server: FakeApi, button = /^Decide on/) {
  const app = await openApp('/operations/approvals', server);
  await app.user.click((await rowOf(IN_STEPS.title)).getByRole('button', { name: button }));
  return { app, dialog: within(await screen.findByRole('dialog', { name: IN_STEPS.title })) };
}

test('the list says for whom a request waits and how late it is', async () => {
  await openApp('/operations/approvals', queue());
  const row = await rowOf(IN_STEPS.title);
  expect(row.getByText(`Step 1 of 2: ${ADA.displayName}`)).toBeInTheDocument();
  expect(row.getByText(/^Overdue since/)).toBeInTheDocument();
});

test('the own requests and those of a department are asked from the server', async () => {
  const server = queue();
  await openApp(`/operations/approvals?show=mine&department=${OPERATIONS.id}`, server);
  await rowOf(IN_STEPS.title);
  const asked = new URLSearchParams(server.asked(LIST)[0]);
  expect([asked.get('waitingForMe'), asked.get('departmentId')]).toEqual(['true', OPERATIONS.id]);
});

test('a refused step of a guest request says that no guest reads the reason', async () => {
  const { app, dialog } = await open(queue({}, { ...IN_STEPS, isGuest: true, requesterName: '' }));
  await app.user.click(dialog.getByRole('radio', { name: 'Reject' }));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveAccessibleDescription(/Guests do not see this text/);
  expect(dialog.queryByText('The person who asked reads this.')).toBeNull();
});

test('the own step is approved without the last decision', async () => {
  const server = queue({ [`POST ${STEP}/approve`]: () => DONE });
  const { app, dialog } = await open(server);
  expect(dialog.getByText(`${POWER_RULE.name} (version 2)`)).toBeInTheDocument();
  expect(dialog.queryByRole('combobox', { name: /^Team/ })).toBeNull();
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(server.sent(`POST ${STEP}/approve`)).toEqual([{ version: 1, reason: null }]));
});

test('a refusal needs a reason', async () => {
  const server = queue({ [`POST ${STEP}/reject`]: () => DONE });
  const { app, dialog } = await open(server);
  await app.user.click(dialog.getByRole('radio', { name: 'Reject' }));
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  expect(server.sent(`POST ${STEP}/reject`)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too dear');
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  await waitFor(() => expect(server.sent(`POST ${STEP}/reject`)).toEqual([{ version: 1, reason: 'Too dear', internalNote: null }]));
});

test('the step of somebody who has left can only be passed on, and never back to the same person', async () => {
  const server = queue({ [`POST ${STEP}/pass-on`]: () => DONE }, { ...IN_STEPS, steps: [{ ...OWN_STEP, isMine: false, mayDecide: false }, NEXT_STEP] });
  const { app, dialog } = await open(server);
  expect(dialog.getByText(`${ADA.displayName} may no longer decide. Pass the step on.`)).toBeInTheDocument();
  expect(dialog.queryByRole('radio')).toBeNull();
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Has left');
  const field = dialog.getByRole('combobox', { name: /^New approver/ });
  await app.user.click(field);
  const other = await screen.findByRole('option', { name: CEM.displayName, hidden: true });
  expect(screen.queryByRole('option', { name: ADA.displayName, hidden: true })).toBeNull();
  await app.user.click(other);
  await waitFor(() => expect(screen.getByRole('button', { name: new RegExp(CEM.displayName) })).toHaveFocus());
  await app.user.click(dialog.getByRole('button', { name: 'Pass on' }));
  await waitFor(() => expect(server.sent(`POST ${STEP}/pass-on`)).toEqual([{ version: 1, approverId: CEM.id, reason: 'Has left' }]));
});

test('a step that is not the own one any more is told in plain words', async () => {
  const { app, dialog } = await open(queue({ [`POST ${STEP}/approve`]: () => problem(403, 'approval.not_yours') }));
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await expectAlert('This step waits for another person. If that person cannot decide any more, pass the step on.');
});

const LATER = new Date(Date.now() + 86_400_000).toISOString();
const ofOther = (more: object) => ({ ...IN_STEPS, steps: [{ ...OWN_STEP, isMine: false, ...more }, NEXT_STEP] });

test('nobody is offered to pass on the step of somebody who can still decide in time', async () => {
  const { dialog } = await open(queue({}, ofOther({ dueAt: LATER })), /^Show/);
  expect(dialog.getByText(new RegExp(`^This step waits for ${ADA.displayName}\\. Others can pass it on only`))).toBeInTheDocument();
  expect(dialog.queryByRole('textbox')).toBeNull();
  expect(dialog.queryByRole('button', { name: 'Pass on' })).toBeNull();
});

test('a late step can be passed on, and a missing approver gets the focus', async () => {
  const server = queue({}, ofOther({}));
  const { app, dialog } = await open(server);
  expect(dialog.getByText(/its time has passed\. You can pass it on\.$/)).toBeInTheDocument();
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'On holiday');
  await app.user.click(dialog.getByRole('button', { name: 'Pass on' }));
  await waitFor(() => expect(dialog.getByRole('combobox', { name: /^New approver/ })).toHaveFocus());
  expect(server.sent(`POST ${STEP}/pass-on`)).toEqual([]);
});

test('a decision is confirmed on the page', async () => {
  const server = queue({ [`POST ${STEP}/approve`]: () => DONE });
  const { app, dialog } = await open(server);
  server.on({ [LIST]: () => ({ items: [], total: 0 }) });
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  expect(await screen.findByText(`The decision on “${IN_STEPS.title}” is saved.`)).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a typed reason stays when the request has changed in the meantime', async () => {
  const server = queue({ [`POST ${STEP}/reject`]: () => problem(409, 'version.conflict') });
  const { app, dialog } = await open(server);
  await app.user.click(dialog.getByRole('radio', { name: 'Reject' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too dear');
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  const reload = await dialog.findByRole('button', { name: 'Load the current version' });
  server.on({ [LIST]: () => ({ items: [{ ...IN_STEPS, version: 5 }], total: 1 }), [`POST ${STEP}/reject`]: () => DONE });
  await app.user.click(reload);
  await waitFor(() => expect(dialog.queryByRole('alert')).toBeNull());
  await waitFor(() => expect(server.asked(LIST).length).toBeGreaterThan(1));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Too dear');
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  await waitFor(() => expect(server.sent(`POST ${STEP}/reject`).at(-1)).toMatchObject({ version: 5, reason: 'Too dear' }));
});

test('after a conflict the list shows the present state and sends nothing again', async () => {
  const server = queue({ [`POST ${STEP}/approve`]: () => problem(409, 'version.conflict') });
  const { app, dialog } = await open(server);
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  server.on({ [LIST]: () => ({ items: [{ ...IN_STEPS, steps: [{ ...OWN_STEP, decidedAt: '2026-12-26T08:00:00Z', decision: 'Approved' }, { ...NEXT_STEP, openedAt: '2026-12-26T08:00:00Z' }] }], total: 1 }) });
  await app.user.click(await dialog.findByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByText(`Step 2 of 2: ${BORA.displayName}`)).toBeInTheDocument();
  expect(server.sent(`POST ${STEP}/approve`)).toHaveLength(1);
});

test('a last decision that comes before an approval is told', async () => {
  const server = queue({
    [`GET ${ORG}/work-types`]: () => ({ items: [], total: 0 }),
    [`POST ${ORG}/work-orders/${IN_STEPS.id}/approve`]: () => problem(409, 'approval.step_open'),
  }, { ...IN_STEPS, steps: [] });
  const { app, dialog } = await open(server);
  expect(dialog.getByText('If you choose nobody here, the work goes to the target of the rule.')).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await expectAlert('still waits for an earlier approval');
});

test('the work order tells its steps with their reasons, and nobody is offered a start', async () => {
  const transfer = { fromName: CEM.displayName, toName: ADA.displayName, actorName: BORA.displayName, passedOnAt: '2026-12-24T11:00:00Z', reason: 'On leave' };
  const approved = { ...OWN_STEP, decidedAt: '2026-12-24T12:00:00Z', decision: 'Approved', reason: 'Within the budget', transfers: [transfer] };
  await openApp(`/work-orders/${PUMP_CHECK.id}`, queue({
    [`GET ${ORG}/work-orders/${PUMP_CHECK.id}`]: () => ({ ...PUMP_CHECK, isRequest: true, status: 'PendingApproval', canWork: false, steps: [approved, NEXT_STEP] }),
    [`GET ${ORG}/work-orders/${PUMP_CHECK.id}/history`]: () => ({
      items: ['request.step_approved', 'request.step_passed_on', 'request.step_escalated'].map((action, index) => ({
        id: `event-${index}`, action, actorName: BORA.displayName, occurredAt: '2026-12-24T12:00:00Z', fromName: null, toName: null,
      })),
      total: 3,
    }),
  }));
  const steps = within(await screen.findByRole('list', { name: 'Approval steps' }));
  expect(steps.getByText('Reason: Within the budget')).toBeInTheDocument();
  expect(steps.getByText(/passed the step on from .* Reason: On leave$/)).toBeInTheDocument();
  expect(steps.getByText('Comes after the earlier steps')).toBeInTheDocument();
  expect(await screen.findByText('Approval step approved')).toBeInTheDocument();
  expect(screen.getByText('Approval step passed on')).toBeInTheDocument();
  expect(screen.getByText('Approval step took too long')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Do this work' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Do this work' })).toBeNull();
});
