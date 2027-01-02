// @vitest-environment jsdom
import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { DRIP, JOB, PUMP_CHECK, workItem } from '../../../test/workOrders';
import type { WorkOrderDetails } from './workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/work-orders`;
const ONE = `${ORG}/work-orders/${JOB.id}`;
const ASSIGNED: WorkOrderDetails = { ...JOB, status: 'Assigned' };

/** A server that answers each column with the work of its stage. */
function board(stages: Record<string, object[]>, more: Record<string, Handler | Reply> = {}) {
  return new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    [LIST]: (_body, _path, query) => {
      const items = stages[query?.get('stage') ?? ''] ?? [];
      return { items, total: items.length };
    },
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ONE}`]: () => ASSIGNED,
    [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
    ...more,
  });
}

/** What a browser gives with each step of a drag. */
const DRAG = { dataTransfer: { setData: () => undefined, effectAllowed: 'move' } };

const column = async (name: string) => within(await screen.findByRole('region', { name }));

test('the board asks for each stage with the filters of the address, and shows the work in its column', async () => {
  const server = board({ New: [workItem(PUMP_CHECK)], Started: [workItem(JOB)] });
  await openApp(`/work-orders?view=board&show=MyTeams&priority=High&site=${SITE.id}`, server);
  expect(await (await column('New')).findByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(await (await column('Started')).findByRole('link', { name: JOB.title })).toBeInTheDocument();
  expect(await (await column('Read')).findByText('No work here.')).toBeInTheDocument();
  const asked = server.asked(LIST).map((query) => Object.fromEntries(new URLSearchParams(query)));
  expect(asked.map(({ stage }) => stage).sort()).toEqual(['Completed', 'New', 'Read', 'Started']);
  for (const query of asked) {
    expect(query).toMatchObject({ group: 'MyTeams', priority: 'High', facilityId: SITE.id, page: '1' });
  }
});

test('a card says priority, person who asked, estimate and time left in words', async () => {
  await openApp('/work-orders?view=board', board({ New: [workItem(PUMP_CHECK)] }));
  const card = within(await (await column('New')).findByRole('listitem'));
  expect(card.getByText('Priority: High')).toBeInTheDocument();
  expect(card.getByText('Entered by: Ada Yılmaz')).toBeInTheDocument();
  expect(card.getByText('Estimated time: 45 minutes')).toBeInTheDocument();
  expect(card.getByText('25 hours left')).toBeInTheDocument();
  expect(card.getByText('Main site › Laboratory')).toBeInTheDocument();
});

test.each([
  [-1, '1 minute late'],
  [-90, '1 hour late'],
  [-4 * 24 * 60, '4 days late'],
  [0, '0 minutes left'],
  [2 * 24 * 60, '2 days left'],
])('%i minutes to the target read as "%s"', async (remainingMinutes, words) => {
  await openApp('/work-orders?view=board', board({ New: [{ ...workItem(PUMP_CHECK), remainingMinutes }] }));
  expect(await (await column('New')).findByText(words)).toBeInTheDocument();
});

test('work without a target says nothing about time left', async () => {
  await openApp('/work-orders?view=board', board({ New: [workItem(DRIP)] }));
  const card = within(await (await column('New')).findByRole('listitem'));
  expect(card.queryByText(/ left$| late$/)).not.toBeInTheDocument();
});

test('a move uses the step of the work, and the card stands in the next column with the focus', async () => {
  let job = ASSIGNED;
  const start = `POST ${ONE}/start`;
  const server = board({}, {
    [LIST]: (_body, _path, query) => {
      const stage = job.status === 'Assigned' ? 'New' : 'Started';
      const items = query?.get('stage') === stage ? [workItem(job)] : [];
      return { items, total: items.length };
    },
    [`GET ${ONE}`]: () => job,
    [start]: () => {
      job = { ...JOB, version: 8 };
      return job;
    },
  });
  const { user } = await openApp('/work-orders?view=board', server);
  (await (await column('New')).findByRole('button', { name: `Move ${JOB.title}` })).focus();
  await user.keyboard('{Enter}');
  const dialog = within(await screen.findByRole('dialog', { name: 'Move the work' }));
  (await dialog.findByRole('button', { name: 'Start the work' })).focus();
  await user.keyboard('{Enter}');
  expect(await dialog.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(server.sent(start)).toEqual([{ version: ASSIGNED.version }]);

  const started = await column('Started');
  expect(await started.findByText(JOB.title)).toBeInTheDocument();
  await user.click(dialog.getAllByRole('button', { name: 'Close' }).at(-1) ?? document.body);
  await waitFor(() => expect(started.getByRole('button', { name: `Move ${JOB.title}` })).toHaveFocus());
});

test('a card that is dragged to another column opens the steps of the work, and nothing changes by itself', async () => {
  const server = board({ New: [workItem(ASSIGNED)] });
  await openApp('/work-orders?view=board', server);
  const card = await (await column('New')).findByRole('listitem');

  fireEvent.dragStart(card, DRAG);
  fireEvent.drop(screen.getByRole('region', { name: 'New' }), DRAG);
  expect(screen.queryByRole('dialog')).toBeNull();

  fireEvent.dragStart(card, DRAG);
  fireEvent.drop(screen.getByRole('region', { name: 'Started' }), DRAG);
  const dialog = within(await screen.findByRole('dialog', { name: 'Move the work' }));
  expect(await dialog.findByRole('button', { name: 'Start the work' })).toBeVisible();
  expect(server.calls.filter(({ route }) => route.startsWith('POST '))).toEqual([]);
});

test('the dialog offers only the steps that the server allows', async () => {
  const locked = { ...ASSIGNED, canWork: false, canReview: false, canClaim: false };
  const { user } = await openApp('/work-orders?view=board', board({ New: [workItem(ASSIGNED)] }, { [`GET ${ONE}`]: () => locked }));
  await user.click(await (await column('New')).findByRole('button', { name: `Move ${JOB.title}` }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move the work' }));
  expect(await dialog.findByText('There is no step that you can take with this work now.')).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Start the work' })).not.toBeInTheDocument();
  expect(dialog.getByRole('link', { name: 'Open the page of the work' })).toHaveAttribute('href', `/work-orders/${JOB.id}`);
});

test('a column with more work than fits leads to the whole list of its stage', async () => {
  const server = board({}, {
    [LIST]: (_body, _path, query) => (query?.get('stage') === 'Read' ? { items: [workItem(PUMP_CHECK)], total: 40 } : { items: [], total: 0 }),
  });
  await openApp('/work-orders?view=board&priority=High', server);
  expect(await (await column('Read')).findByRole('link', { name: 'Show all: 40' })).toHaveAttribute('href', '/work-orders?priority=High&stage=Read');
});

test('a filter for one stage leaves one column', async () => {
  const server = board({ Read: [workItem(PUMP_CHECK)] });
  await openApp('/work-orders?view=board&stage=Read', server);
  await (await column('Read')).findByRole('listitem');
  expect(screen.queryByRole('region', { name: 'New' })).not.toBeInTheDocument();
  expect(server.asked(LIST)).toHaveLength(1);
});

test('the address keeps the board, and the list comes back with the same filters', async () => {
  const server = board({ '': [workItem(PUMP_CHECK)] });
  const { user, address } = await openApp('/work-orders?priority=High', server);
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('radio', { name: 'Board' }));
  await waitFor(() => expect(address()).toBe('/work-orders?priority=High&view=board'));
  await column('New');
  await user.click(screen.getByRole('radio', { name: 'List' }));
  await waitFor(() => expect(address()).toBe('/work-orders?priority=High'));
  await rowOf(PUMP_CHECK.title);
});
