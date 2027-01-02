// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { NO_FIGURES } from '../../../test/overview';
import { account, NORTH } from '../../../test/people';
import { JOB, workItem } from '../../../test/workOrders';

type Permissions = ReturnType<typeof account>['permissions'];

async function tasksWith(...names: Permissions[number]['permission'][]) {
  const permissions = names.map((permission) => ({ permission, facilityIds: null }));
  await openApp('/', new FakeApi({ 'GET /me': account({ permissions }) }));
  const list = within(await screen.findByRole('list', { name: 'What you can do' }));
  return list.getAllByRole('link').map((link) => link.getAttribute('href'));
}

test('the first page leads to the daily work that the person may do', async () => {
  expect(await tasksWith('CreateRequests', 'ViewWorkOrders', 'ManageWorkOrders')).toEqual([
    '/portal/requests/new', '/portal/requests', '/field/my-jobs', '/operations/approvals', '/notifications',
  ]);
});

test('somebody without a right at work orders sees only the notifications', async () => {
  expect(await tasksWith()).toEqual(['/notifications']);
});

const WORK = `GET /orgs/${NORTH.id}/work-orders`;

/** A planner whose own list holds this work. The state and the measure stand in the question. */
function planner(mine: ReturnType<typeof workItem>[], late: string[] = []) {
  const permissions = (['ViewWorkOrders', 'ManageWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null }));
  const api = new FakeApi({
    'GET /me': account({ permissions }),
    [`${WORK}/summary`]: () => ({ ...NO_FIGURES, open: 12, overdue: 3 }),
  });
  return api.on({ [WORK]: () => {
    const query = new URLSearchParams(api.asked(WORK).at(-1));
    const items = mine.filter(({ id, status }) => (query.has('measure') ? late.includes(id) : status === query.get('status')));
    return { items, total: items.length };
  } });
}

test('the first page shows the figures of the work and what of the own work cannot wait, each job once', async () => {
  const job = { ...workItem(JOB), dueAt: null, status: 'Assigned' as const };
  await openApp('/', planner([
    { ...job, id: 'running', status: 'InProgress' }, { ...job, id: 'late' }, { ...job, id: 'today', dueAt: new Date().toISOString() }, { ...job, id: 'later' },
  ], ['running', 'late']));
  const own = within(await screen.findByRole('group', { name: 'My jobs' }));
  const jobsOf = (name: string) => within(own.getByRole('list', { name })).getAllByRole('link').map((link) => link.getAttribute('href'));
  expect(jobsOf('In progress')).toEqual(['/field/my-jobs/running']);
  expect(jobsOf('Overdue')).toEqual(['/field/my-jobs/late']);
  expect(jobsOf('Due today')).toEqual(['/field/my-jobs/today']);
  expect(own.getAllByRole('link')).toHaveLength(3);
  const figures = within(await screen.findByRole('group', { name: 'The work in figures' }));
  expect(figures.getByRole('link', { name: /Overdue.*3/ })).toHaveAttribute('href', '/work-orders?measure=Overdue');
});

test('the first page says when nothing of the own work is urgent', async () => {
  await openApp('/', planner([{ ...workItem(JOB), dueAt: null, status: 'Assigned' }]));
  expect(await screen.findByText('Nothing is running, late or due today.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'All my jobs' })).toHaveAttribute('href', '/field/my-jobs');
});

const STOPPED = { ...itemOf(BOOSTER), operatingStatus: 'Down' as const, criticality: 'Critical' as const };
const LOOKS_AT_ASSETS = account({ permissions: [{ permission: 'ViewAssets', facilityIds: null }] });
const CRITICAL = `GET /orgs/${NORTH.id}/assets/critical`;

test('the first page names the critical assets that are down or faulty', async () => {
  const api = new FakeApi({ 'GET /me': LOOKS_AT_ASSETS });
  api.on({ [CRITICAL]: () => {
    const items = new URLSearchParams(api.asked(CRITICAL).at(-1)).get('status') === 'Down' ? [STOPPED] : [];
    return { items, total: items.length };
  } });
  await openApp('/', api);
  const list = within(await screen.findByRole('list', { name: 'Critical assets' }));
  expect(list.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual([`/assets/${BOOSTER.id}`]);
  expect(list.getByText('Down')).toBeVisible();
  expect(screen.getByRole('link', { name: 'All critical assets' })).toHaveAttribute('href', '/assets/critical');
  expect(api.asked(CRITICAL).map((query) => new URLSearchParams(query).get('status')).sort()).toEqual(['Down', 'Faulty']);
});

test('the first page says when every critical asset works, and is silent for somebody who may not see assets', async () => {
  const app = await openApp('/', new FakeApi({ 'GET /me': LOOKS_AT_ASSETS }));
  expect(await screen.findByText('No critical asset is down or faulty.')).toBeVisible();
  app.unmount();

  const api = new FakeApi({ 'GET /me': account({ permissions: [] }) });
  await openApp('/', api);
  await screen.findByRole('list', { name: 'What you can do' });
  expect(api.asked(CRITICAL)).toEqual([]);
});
