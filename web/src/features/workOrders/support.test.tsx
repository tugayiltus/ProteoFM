// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';
import { READ } from '../../../test/translations';
import { HANDOVER_REQUEST, REFUSED_SUPPORT } from '../../../test/workBoard';
import { CAN, ECE, JOB, sideRoutes } from '../../../test/workOrders';
import type { Permission } from '../../api/session';
import type { SupportRequestItem } from './support';
import type { WorkOrderDetails } from './workOrders';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${JOB.id}`;
const REQUESTS = `${ONE}/support-requests`;
const none = () => ({ items: [], total: 0 });

const BY_PLANNER: Permission[] = ['ViewWorkOrders', 'ManageWorkOrders'];

const work = (job: WorkOrderDetails, permissions: Permission[], more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${ONE}`]: () => job,
  [`GET ${ONE}/history`]: none,
  [`GET ${ONE}/time-entries`]: none,
  [`GET ${ONE}/files`]: none,
  ...sideRoutes(ONE),
  [`GET ${ORG}/closure-codes`]: none,
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  [`GET ${ORG}/teams`]: none,
  [`GET ${ORG}/departments`]: none,
  ...more,
});
const THEIRS: WorkOrderDetails = { ...JOB, assignee: CAN, canWork: false };

test('a request says what was tried and what is needed, and changes nothing about the work', async () => {
  let asked: SupportRequestItem[] = [];
  const server = work(JOB, ['ViewWorkOrders'], {
    [`GET ${REQUESTS}`]: () => asked,
    [`POST ${REQUESTS}`]: () => {
      asked = [HANDOVER_REQUEST];
      return HANDOVER_REQUEST;
    },
  });
  const { user } = await openApp(`/field/my-jobs/${JOB.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Ask for support' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Ask for support' }));
  expect(dialog.getByText(/^The work stays yours until a planner has decided/)).toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^What was tried/ }), ' Changed the fuse. ');
  await user.type(dialog.getByRole('textbox', { name: /^Skill that is needed/ }), 'Medium voltage');
  await user.click(dialog.getByRole('button', { name: 'Send the request' }));
  const list = within(await screen.findByRole('list', { name: 'Support and handover' }));
  expect(list.getByText('Waiting for a planner')).toBeInTheDocument();
  expect(list.getByText('What was tried: Changed the fuse.')).toBeInTheDocument();
  expect(server.sent(`POST ${REQUESTS}`)).toEqual([{ kind: 'Support', attempted: 'Changed the fuse.', need: 'Medium voltage' }]);
  // Nothing else was sent: the work was neither paused nor given away. A second request waits for the answer to the first.
  // The page also asks for translations, which only reads.
  expect(server.calls.filter(({ route }) => !route.startsWith('GET ') && route !== READ).map(({ route }) => route)).toEqual([`POST ${REQUESTS}`]);
  expect(screen.queryByRole('button', { name: 'Ask for support' })).not.toBeInTheDocument();
});

test('everybody who may see the work reads what was asked and decided, but only a planner decides', async () => {
  await openApp(`/work-orders/${JOB.id}`, work(THEIRS, ['ViewWorkOrders'], { [`GET ${REQUESTS}`]: () => [HANDOVER_REQUEST, REFUSED_SUPPORT] }));
  const list = within(await screen.findByRole('list', { name: 'Support and handover' }));
  expect(list.getByText('What was tried: Called the supplier.')).toBeInTheDocument();
  expect(list.getByText('Note: Try the second pump first.')).toBeInTheDocument();
  expect(list.getByText(/^Decided by Bora Kaya, /)).toBeInTheDocument();
  for (const name of ['Approve', 'Refuse', 'Ask for support']) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }
});

test('a planner approves a handover only with a person who takes the work', async () => {
  const approve = `POST ${REQUESTS}/${HANDOVER_REQUEST.id}/approve`;
  const server = work(THEIRS, BY_PLANNER, { [`GET ${REQUESTS}`]: () => [HANDOVER_REQUEST], [approve]: () => ({ ...HANDOVER_REQUEST, state: 'Approved', toName: ECE.name }) });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Approve' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Approve' }));
  await user.click(dialog.getByRole('button', { name: 'Approve' }));
  expect(server.sent(approve)).toEqual([]);
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^New person/ }), ECE.name);
  await user.click(dialog.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(server.sent(approve)).toEqual([{ version: JOB.version, assigneeId: ECE.id, note: null }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
});

test('a planner refuses with a reason', async () => {
  const refuse = `POST ${REQUESTS}/${HANDOVER_REQUEST.id}/refuse`;
  const server = work(THEIRS, BY_PLANNER, { [`GET ${REQUESTS}`]: () => [HANDOVER_REQUEST], [refuse]: () => ({ ...HANDOVER_REQUEST, state: 'Refused' }) });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Refuse' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Refuse' }));
  expect(dialog.getByText('The work stays with the person who has it.')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Refuse' }));
  expect(server.sent(refuse)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'Nobody is free today.');
  await user.click(dialog.getByRole('button', { name: 'Refuse' }));
  await waitFor(() => expect(server.sent(refuse)).toEqual([{ note: 'Nobody is free today.' }]));
});

test('a request that another planner has decided says so and can be loaded again', async () => {
  const refuse = `POST ${REQUESTS}/${HANDOVER_REQUEST.id}/refuse`;
  const server = work(THEIRS, BY_PLANNER, { [`GET ${REQUESTS}`]: () => [HANDOVER_REQUEST], [refuse]: problem(409, 'support_request.decided') });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Refuse' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Refuse' }));
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'No.');
  await user.click(dialog.getByRole('button', { name: 'Refuse' }));
  await expectAlert('This request was already decided, or the work is with somebody else now.');
  expect(dialog.getByRole('textbox', { name: /^Note/ })).toHaveValue('No.');
});
