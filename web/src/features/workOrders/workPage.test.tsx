// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PUMP_PERMITS } from '../../../test/permits';
import { HANDOVER_REQUEST } from '../../../test/workBoard';
import { CAN, ECE, JOB, LATE, sideRoutes } from '../../../test/workOrders';
import en from '../../i18n/locales/en.json';
import { saveFile } from '../../shell/saveFile';
import type { WorkOrderDetails } from './workOrders';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const PAGE = `/work-orders/${JOB.id}`;
const ESCALATE = `POST ${ONE}/escalate`;
const PDF = `GET ${ONE}/pdf`;
const MAIL = `POST ${ONE}/pdf/email`;
const RECIPIENTS = `GET ${ONE}/pdf/recipients`;
const UNCONFIRMED = /^It is not certain that this was saved/;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};

const READER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const planner = (facilityIds: string[] | null = null) => account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds },
] });

const server = (job: WorkOrderDetails = JOB, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': READER,
  [`GET ${ONE}`]: () => job,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  ...sideRoutes(ONE),
  ...more,
});

const keysOf = (api: FakeApi, route: string) => (
  api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

async function openDialog(user: UserEvent, name: string, opener = name) {
  await user.click(await screen.findByRole('button', { name: opener }));
  return within(await screen.findByRole('dialog', { name }));
}

const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('the page shows what was promised, when the clock ended and why somebody escalated', async () => {
  const sla = JOB.sla && { ...JOB.sla, endedAt: '2026-12-24T12:05:00Z' };
  await openApp(PAGE, server({ ...JOB, ...LATE, sla }));
  expect(await screen.findByText('Clock ended')).toBeInTheDocument();
  expect(screen.getByText(/3:05\sPM/)).toBeInTheDocument();
  const [level, byHand] = within(screen.getByRole('list', { name: 'Escalations' })).getAllByRole('listitem');
  expect(level).toHaveTextContent('Level 1 reached');
  expect(byHand).toHaveTextContent('Escalated by Can Demir');
  expect(byHand).toHaveTextContent('The part is missing.');
});

test('escalating is offered only when the server allows it', async () => {
  await openApp(PAGE, server());
  await screen.findByRole('heading', { name: 'Comments' });
  expect(screen.queryByRole('button', { name: 'Escalate the work' })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Escalations' })).not.toBeInTheDocument();
});

test('escalating needs a reason, and after a lost connection the same request is sent', async () => {
  const api = server({ ...JOB, canEscalate: true }, { [ESCALATE]: lost });
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByText('Not escalated yet')).toBeInTheDocument();
  const dialog = await openDialog(user, 'Escalate the work');
  const send = dialog.getByRole('button', { name: 'Escalate the work' });
  await user.click(send);
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(api.sent(ESCALATE)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' The part is missing. ');
  await user.click(send);
  expect(await dialog.findByText(UNCONFIRMED)).toBeInTheDocument();
  api.on({ [ESCALATE]: () => ({ ...JOB, ...LATE, version: JOB.version + 1 }) });
  await user.click(send);
  await expectClosed();
  const body = { version: JOB.version, reason: 'The part is missing.' };
  expect(api.sent(ESCALATE)).toEqual([body, body]);
  expect(new Set(keysOf(api, ESCALATE)).size).toBe(1);
});

test('a refused escalation stays open with its reason', async () => {
  const api = server({ ...JOB, canEscalate: true }, { [ESCALATE]: () => problem(403, 'auth.forbidden') });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Escalate the work');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too late');
  await user.click(dialog.getByRole('button', { name: 'Escalate the work' }));
  await expectAlert('You are not allowed to do this.');
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Too late');
  expect(dialog.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
});

test('whoever sees the work can download the PDF, under the name that the server gives', async () => {
  const api = server(JOB, { [PDF]: () => problem(503, 'server.unavailable') });
  const { user } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Download the PDF' });
  expect(screen.queryByRole('button', { name: 'Send the PDF by mail' })).not.toBeInTheDocument();
  await user.click(button);
  await waitFor(() => expect(screen.getAllByRole('alert').some((alert) => alert.textContent !== '')).toBe(true));
  expect(saveFile).not.toHaveBeenCalled();

  api.on({ [PDF]: () => new Response('content', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': 'attachment; filename=2026-00022.pdf' },
  }) });
  await user.click(button);
  expect(await screen.findByText('The file 2026-00022.pdf was handed to the browser.')).toBeInTheDocument();
  expect(api.asked(PDF)).toEqual(['language=en', 'language=en']);
  expect(saveFile).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ size: 'content'.length }), '2026-00022.pdf');
});

test('a planner of another site cannot send the PDF', async () => {
  await openApp(PAGE, server(JOB, { 'GET /me': planner(['0199b3a0-0000-7000-8000-00000000ffff']) }));
  await screen.findByRole('button', { name: 'Download the PDF' });
  expect(screen.queryByRole('button', { name: 'Send the PDF by mail' })).not.toBeInTheDocument();
});

test('the PDF goes to the chosen people once, also after a lost connection', async () => {
  const api = server(JOB, { 'GET /me': planner(), [RECIPIENTS]: () => items([CAN, ECE]), [MAIL]: lost });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Send the PDF by mail');
  const send = dialog.getByRole('button', { name: 'Send' });
  await user.click(send);
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(api.sent(MAIL)).toEqual([]);

  await user.click(await dialog.findByRole('button', { name: `Add ${CAN.name}` }));
  await user.click(dialog.getByRole('button', { name: `Add ${ECE.name}` }));
  await user.click(send);
  expect(await dialog.findByText(UNCONFIRMED)).toBeInTheDocument();
  api.on({ [MAIL]: () => new Response(null, { status: 202 }) });
  await user.click(send);
  await expectClosed();
  expect(await screen.findByText('The PDF is on its way by mail to 2 people.')).toBeInTheDocument();
  const body = { recipientIds: [CAN.id, ECE.id] };
  expect(api.sent(MAIL)).toEqual([body, body]);
  expect(new Set(keysOf(api, MAIL)).size).toBe(1);
});

test('a planner sends the PDF to themselves', async () => {
  const { user: { id, displayName } } = planner();
  const self = { id, name: displayName, isActive: true };
  const api = server(JOB, {
    'GET /me': planner(), [RECIPIENTS]: () => items([CAN, self]), [MAIL]: () => new Response(null, { status: 202 }),
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Send the PDF by mail');
  await user.click(await dialog.findByRole('button', { name: `Add ${self.name}` }));
  await user.click(dialog.getByRole('button', { name: 'Send' }));
  await expectClosed();
  expect(api.sent(MAIL)).toEqual([{ recipientIds: [self.id] }]);
});

test('a recipient without an address is refused at the field', async () => {
  const api = server(JOB, {
    'GET /me': planner(), [RECIPIENTS]: () => items([CAN]),
    [MAIL]: () => problem(400, 'validation.failed', { errors: { recipientIds: ['work_order.pdf_recipient_access'] } }),
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Send the PDF by mail');
  await user.click(await dialog.findByRole('button', { name: `Add ${CAN.name}` }));
  await user.click(dialog.getByRole('button', { name: 'Send' }));
  expect(await dialog.findByText('One of these people cannot open this work or has no email address.')).toBeInTheDocument();
});

const marked = (name: string) => within(screen.getByRole('list', { name: 'Stage' })).getByText(name).closest('li');

test('the page shows how far the work is, and work outside the line has no steps', async () => {
  const { unmount } = await openApp(PAGE, server({ ...JOB, status: 'InProgress' }));
  await screen.findByRole('list', { name: 'Stage' });
  expect(marked('Started')).toHaveAttribute('aria-current', 'step');
  unmount();

  const closed = await openApp(PAGE, server({ ...JOB, status: 'Closed' }));
  await screen.findByRole('list', { name: 'Stage' });
  expect(document.querySelector('[aria-current="step"]')).toBeNull();
  closed.unmount();

  await openApp(PAGE, server({ ...JOB, status: 'Cancelled' }));
  await screen.findByRole('heading', { level: 1 });
  expect(screen.queryByRole('list', { name: 'Stage' })).toBeNull();
});

test('what stops the work stands above it and leads to its part of the page', async () => {
  const blocked = { [`GET ${ONE}/permits`]: () => PUMP_PERMITS, [`GET ${ONE}/support-requests`]: () => [HANDOVER_REQUEST] };
  const { user, unmount } = await openApp(PAGE, server(JOB, blocked));
  expect(await screen.findByText('A work permit is missing or does not cover this work.')).toBeVisible();
  expect(await screen.findByText('A request for support waits for a planner.')).toBeVisible();
  await user.click(screen.getByRole('button', { name: en.permits.title }));
  expect(screen.getByRole('heading', { name: en.permits.title })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: en.support.title }));
  expect(screen.getByRole('heading', { name: en.support.title })).toHaveFocus();
  unmount();

  // Nothing stops work that is over.
  await openApp(PAGE, server({ ...JOB, status: 'Closed' }, blocked));
  await screen.findByRole('heading', { name: en.permits.title });
  expect(screen.queryByText('A work permit is missing or does not cover this work.')).toBeNull();
});
