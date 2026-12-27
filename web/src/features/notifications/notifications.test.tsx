// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { WASTE_WATER } from '../../../test/environment';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  APPROVED, COMMENTED, DUE_CONTROL, ENDING_CERTIFICATE, HIDDEN, LATE_CLEANING, LATE_CORRECTION, MISSED_POINT, MISSING_RECORD, NEW_INCIDENT,
  NOTIFICATIONS, PREFERENCES, REFUSED_FILE, WAITING_PERMIT,
} from '../../../test/notifications';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PUMP_CHECK } from '../../../test/workOrders';

const LIST = `GET /orgs/${NORTH.id}/notifications`;
const READ = `POST /orgs/${NORTH.id}/notifications/${COMMENTED.id}/read`;
const READ_ALL = `POST /orgs/${NORTH.id}/notifications/read-all`;
const SAVED = `GET /orgs/${NORTH.id}/notification-preferences`;
const SAVE = `PUT /orgs/${NORTH.id}/notification-preferences`;

const signedIn = (routes: Record<string, Handler | Reply>) => new FakeApi({ 'GET /me': account(), ...routes });
const row = async (text: string) => {
  const found = (await screen.findByText(text)).closest('tr');
  if (!found) {
    throw new Error(`"${text}" stands in no row`);
  }

  return within(found);
};

test('a notification leads to the work, and a decision leads to the request in the portal', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: NOTIFICATIONS, total: 3 } }));

  const comment = await row('There is a new comment');
  expect(comment.getByRole('link', { name: 'Check the pump' })).toHaveAttribute('href', `/work-orders/${COMMENTED.workOrderId}`);
  expect(comment.getByText('Bora Kaya')).toBeInTheDocument();
  const decision = await row('Your request was approved');
  expect(decision.getByRole('link')).toHaveAttribute('href', `/portal/requests/${APPROVED.workOrderId}`);
  expect(decision.queryByRole('button', { name: /Mark as read/ })).not.toBeInTheDocument();
});

test('a late correction leads to its finding', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [LATE_CORRECTION], total: 1 } }));

  const late = await row('A correction is overdue');
  expect(late.getByRole('link', { name: 'The seal leaks' })).toHaveAttribute('href', `/findings/${LATE_CORRECTION.findingId}`);
});

test('a control that is due and a certificate that ends lead to their pages', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [DUE_CONTROL, ENDING_CERTIFICATE], total: 2 } }));

  const control = await row('A control is due soon');
  expect(control.getByRole('link', { name: 'Yearly pressure test' })).toHaveAttribute('href', `/checks/controls/${DUE_CONTROL.controlPlanId}`);
  const certificate = await row('A certificate ends soon');
  expect(certificate.getByRole('link', { name: 'Pressure vessel certificate' }))
    .toHaveAttribute('href', `/checks/certificates/${ENDING_CERTIFICATE.certificateId}`);
});

test('a late cleaning round leads to that round', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [LATE_CLEANING], total: 1 } }));

  const late = await row('A cleaning round is late');
  expect(late.getByRole('link', { name: 'Laboratory cleaning' })).toHaveAttribute('href', `/cleaning/rounds/${LATE_CLEANING.cleaningRoundId}`);
});

test('a patrol that missed a point leads to that patrol', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [MISSED_POINT], total: 1 } }));

  const missed = await row('A patrol missed a point');
  expect(missed.getByRole('link', { name: 'Night patrol' })).toHaveAttribute('href', `/security/patrols/${MISSED_POINT.patrolRoundId}`);
});

test('a notice about an incident leads there and names nothing of it', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [NEW_INCIDENT, { ...NEW_INCIDENT, id: HIDDEN.id, kind: 'IncidentUnanswered', incidentId: null }], total: 2 } }));

  const told = await row('A security incident was recorded');
  expect(told.getByRole('link', { name: 'Security incident' })).toHaveAttribute('href', `/security/incidents/${NEW_INCIDENT.incidentId}`);
  // Without the right the server sends no id, and there is nowhere to go.
  const closed = await row('A security incident still waits for an answer');
  expect(closed.queryByRole('link')).not.toBeInTheDocument();
});

test('a notice about a work permit leads to its work', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [WAITING_PERMIT], total: 1 } }));

  const waiting = await row('A work permit waits for your decision');
  expect(waiting.getByRole('link', { name: new RegExp(PUMP_CHECK.title) })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
});

test('a notice about an environmental obligation leads to it', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [MISSING_RECORD], total: 1 } }));

  const missing = await row('An environmental obligation was breached');
  expect(missing.getByRole('link', { name: new RegExp(WASTE_WATER.item.name) })).toHaveAttribute('href', `/environment/obligations/${WASTE_WATER.item.id}`);
});

test('work that the person may not see any more has no link', async () => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [HIDDEN], total: 1 } }));

  const hidden = await row('Work was assigned to you');
  expect(hidden.getByText('You cannot see this work any more.')).toBeInTheDocument();
  expect(hidden.queryByRole('link')).not.toBeInTheDocument();
});

test.each([
  ['FileRefused', 'A file you added was refused'],
  ['FileUncheckable', 'A file you added cannot be checked'],
] as const)('the person who added a file is told about %s with its name', async (kind, text) => {
  await openApp('/notifications', signedIn({ [LIST]: { items: [{ ...REFUSED_FILE, kind }], total: 1 } }));

  const told = await row(text);
  expect(told.getByText('invoice.pdf')).toBeInTheDocument();
  expect(told.queryByRole('link')).not.toBeInTheDocument();
});

test('one notification is marked as read', async () => {
  let readAt: string | null = null;
  const server = signedIn({
    [LIST]: () => ({ items: [{ ...COMMENTED, readAt }], total: 1 }),
    [READ]: () => { readAt = '2026-12-25T10:00:00Z'; return undefined; },
  });
  const { user } = await openApp('/notifications', server);
  await user.click(await screen.findByRole('button', { name: /Mark as read/ }));

  await waitFor(() => expect(screen.queryByRole('button', { name: /Mark as read/ })).not.toBeInTheDocument());
  expect(server.sent(READ)).toHaveLength(1);
});

test('opening the work marks its notification as read', async () => {
  const server = signedIn({ [LIST]: { items: [COMMENTED], total: 1 }, [READ]: undefined, [`GET /orgs/${NORTH.id}/work-orders/${COMMENTED.workOrderId}`]: problem(404, 'not_found') });
  const app = await openApp('/notifications', server);
  await app.user.click(await screen.findByRole('link', { name: 'Check the pump' }));

  await waitFor(() => expect(app.address()).toBe(`/work-orders/${COMMENTED.workOrderId}`));
  expect(server.sent(READ)).toHaveLength(1);
});

test('all are marked at once, and a refusal is shown', async () => {
  const server = signedIn({ [LIST]: { items: NOTIFICATIONS, total: 3 }, [READ_ALL]: problem(403, 'auth.forbidden') });
  const { user } = await openApp('/notifications', server);
  await user.click(await screen.findByRole('button', { name: 'Mark all as read' }));

  await expectAlert('You are not allowed to do this.');
  expect(server.sent(READ_ALL)).toHaveLength(1);
});

test('the filter for unread ones stands in the address', async () => {
  const server = signedIn({ [LIST]: { items: [], total: 0 } });
  const app = await openApp('/notifications', server);
  expect(await screen.findByText('You have no notifications.')).toBeInTheDocument();
  await app.user.click(screen.getByRole('switch', { name: 'Only unread' }));

  await waitFor(() => expect(app.address()).toBe('/notifications?unread=true'));
  await waitFor(() => expect(new URLSearchParams(server.asked(LIST).at(-1)).get('unreadOnly')).toBe('true'));
});

test('a preference is saved at once, together with the others', async () => {
  let saved: object = PREFERENCES;
  const server = signedIn({ [SAVED]: () => saved, [SAVE]: (body) => { saved = body as object; return saved; } });
  const { user } = await openApp('/profile/notifications', server);
  await user.click(await screen.findByRole('switch', { name: 'Comments' }));

  await waitFor(() => expect(screen.getByRole('switch', { name: 'Comments' })).not.toBeChecked());
  expect(server.sent(SAVE)).toEqual([{ ...PREFERENCES, comments: false }]);
  expect(screen.getByRole('switch', { name: 'Mentions' })).toBeChecked();
  expect(screen.getByRole('switch', { name: 'Also by email' })).not.toBeChecked();
});

test('a preference that was not saved goes back', async () => {
  const server = signedIn({ [SAVED]: PREFERENCES, [SAVE]: problem(403, 'auth.forbidden') });
  const { user } = await openApp('/profile/notifications', server);
  await user.click(await screen.findByRole('switch', { name: 'Comments' }));

  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('switch', { name: 'Comments' })).toBeChecked();
});
