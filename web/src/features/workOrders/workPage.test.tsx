// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { JOB, LATE, sideRoutes } from '../../../test/workOrders';
import type { WorkOrderDetails } from './workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const PAGE = `/work-orders/${JOB.id}`;
const ESCALATE = `POST ${ONE}/escalate`;
const UNCONFIRMED = /^It is not certain that this was saved/;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};

const READER = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });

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
