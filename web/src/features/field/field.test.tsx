// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, PHOTO } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { CLOSURE_CODES } from '../../../test/workCatalog';
import { BY_HAND, JOB, MEASURED, RUNNING, WORK_HISTORY, workItem } from '../../../test/workOrders';
import type { WorkOrderDetails } from '../workOrders/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/work-orders`;
const ONE = `${ORG}/work-orders/${JOB.id}`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const UNCONFIRMED = /^It is not certain that this was saved/;
const STEPS = ['Mark as seen', 'Start the work', 'Continue the work', 'Pause the work', 'Submit for review'] as const;

const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};

const field = (job: WorkOrderDetails = JOB, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ONE}`]: () => job,
  [`GET ${ONE}/history`]: () => items(WORK_HISTORY),
  [`GET ${ONE}/time-entries`]: () => items([RUNNING, MEASURED]),
  [`GET ${ONE}/files`]: () => items([PHOTO]),
  [`GET ${ORG}/closure-codes`]: () => items(CLOSURE_CODES),
  ...more,
});

const keysOf = (server: FakeApi, route: string) => (
  server.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

/** The steps that the page offers once it knows whether a timer runs. */
async function offered() {
  await screen.findByRole('table', { name: 'Recorded time' });
  return STEPS.filter((name) => screen.queryByRole('button', { name }) !== null);
}

async function choose(user: Awaited<ReturnType<typeof openApp>>['user'], label: RegExp, option: string) {
  const selector = await screen.findByRole('button', { name: label });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

test('the list asks only for the own unfinished work and puts the most urgent first', async () => {
  const later = { ...workItem(JOB), id: 'later', title: 'Later', dueAt: '2099-02-01T09:00:00Z', status: 'Assigned' as const };
  const sooner = { ...later, id: 'sooner', title: 'Sooner', dueAt: '2020-02-01T09:00:00Z' };
  const undated = { ...later, id: 'undated', title: 'Undated', dueAt: null };
  const urgent = { ...undated, id: 'urgent', title: 'Urgent', priority: 'VeryHigh' as const };
  const server = field(JOB);
  // The state stands in the question, so the fake server reads it there.
  server.on({ [LIST]: () => {
    const status = new URLSearchParams(server.asked(LIST).at(-1)).get('status');
    return items([undated, later, urgent, sooner].filter((item) => item.status === status));
  } });
  await openApp('/field/my-jobs', server);

  const list = within(await screen.findByRole('list', { name: 'My jobs' }));
  expect(list.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(
    ['urgent', 'sooner', 'later', 'undated'].map((id) => `/field/my-jobs/${id}`),
  );
  expect(list.getAllByText(/^Overdue since/)).toHaveLength(1);
  const asked = server.asked(LIST).map((query) => new URLSearchParams(query));
  expect(asked.every((query) => query.get('group') === 'AssignedToMe')).toBe(true);
  expect(asked.map((query) => query.get('status')).sort()).toEqual(['Assigned', 'InProgress', 'OnHold', 'PendingReview', 'Postponed', 'Viewed']);
});

test('without work the list says so', async () => {
  await openApp('/field/my-jobs', field(JOB, { [LIST]: () => items([]) }));
  expect(await screen.findByText('No unfinished work is assigned to you.')).toBeInTheDocument();
});

test.each([
  ['Assigned', [MEASURED], ['Mark as seen', 'Start the work']],
  ['Viewed', [MEASURED], ['Start the work']],
  ['InProgress', [RUNNING, MEASURED], ['Pause the work', 'Submit for review']],
  ['InProgress', [MEASURED], ['Continue the work', 'Pause the work', 'Submit for review']],
  ['OnHold', [MEASURED], ['Continue the work']],
  ['Postponed', [MEASURED], []],
  ['PendingReview', [MEASURED], []],
] as const)('work that is %s offers only what is possible', async (status, times, expected) => {
  await openApp(PAGE, field({ ...JOB, status }, { [`GET ${ONE}/time-entries`]: () => items([...times]) }));
  expect(await offered()).toEqual(expected);
});

test('the page shows target, recorded time, files, and history', async () => {
  await openApp(PAGE, field(JOB, { [`GET ${ONE}/time-entries`]: () => items([RUNNING, MEASURED, BY_HAND]) }));
  expect(await screen.findByText('45 minutes in total')).toBeInTheDocument();
  expect(screen.getByText('Running now')).toBeInTheDocument();
  expect(screen.getByText('Fetched the filter')).toBeInTheDocument();
  expect(screen.getByText(/1:00\sPM · late$/)).toBeInTheDocument();
  expect(await screen.findByRole('link', { name: PHOTO.name })).toHaveAttribute('href', `/api/v1${ORG}/files/${PHOTO.id}/content`);
  expect(await screen.findByRole('table', { name: 'History' })).toBeInTheDocument();
});

test('work of somebody else offers no action', async () => {
  await openApp(PAGE, field({ ...JOB, canWork: false }));
  expect(await screen.findByText('This work is not assigned to you.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the work order' })).toHaveAttribute('href', `/work-orders/${JOB.id}`);
  expect(STEPS.filter((name) => screen.queryByRole('button', { name }))).toEqual([]);
});

test('a lost connection is not shown as saved, and the next try is the same request', async () => {
  const start = `POST ${ONE}/start`;
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned' };
  const server = field(JOB, { [`GET ${ONE}`]: () => job, [start]: lost });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));

  expect(await screen.findByText(UNCONFIRMED)).toBeInTheDocument();
  await expectAlert('There is no connection to the server.');
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Mark as seen' })).toBeInTheDocument();

  server.on({ [start]: () => {
    job = { ...JOB, version: 8 };
    return job;
  } });
  await user.click(screen.getByRole('button', { name: 'Start the work' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(screen.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
  expect(server.sent(start)).toEqual([{ version: 7 }, { version: 7 }]);
  const [first, second] = keysOf(server, start);
  expect(first).toMatch(/^[0-9a-f-]{36}$/);
  expect(second).toBe(first);
});

test('a step that had arrived before the connection broke is not an error', async () => {
  const start = `POST ${ONE}/start`;
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned', version: 17 };
  const server = field(JOB, { [`GET ${ONE}`]: () => job, [start]: lost });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));
  await screen.findByText(UNCONFIRMED);

  server.on({ [start]: () => {
    job = { ...JOB, version: 18 };
    return problem(409, 'idempotency.replayed');
  } });
  await user.click(screen.getByRole('button', { name: 'Start the work' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Pause the work' })).toBeInTheDocument();
  expect(alertText()).toBe('');
});

test('a refused step says why', async () => {
  const server = field({ ...JOB, status: 'OnHold' }, { [`POST ${ONE}/resume`]: () => problem(409, 'work_order.timer_running') });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Continue the work' }));
  await expectAlert('Your timer is already running for other work.');
  expect(screen.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
});

test('a pause needs a reason, and another reason needs a note', async () => {
  const hold = `POST ${ONE}/hold`;
  const server = field(JOB, { [hold]: () => ({ ...JOB, status: 'OnHold', version: 8 }) });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Pause the work' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Pause the work' }));
  const send = dialog.getByRole('button', { name: 'Pause the work' });
  await user.click(send);
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Reason/ })).toHaveAccessibleDescription(/Fill in this field\./));

  await choose(user, /^Reason/, 'Other reason');
  await user.click(send);
  const note = dialog.getByRole('textbox', { name: /^Note/ });
  await waitFor(() => expect(note).toHaveAccessibleDescription(/Fill in this field\./));
  expect(server.sent(hold)).toEqual([]);

  await user.type(note, ' The door is locked. ');
  await user.click(send);
  await waitFor(() => expect(server.sent(hold)).toEqual([{ version: 7, reason: 'Other', note: 'The door is locked.' }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
});

test('a delivery needs a summary and the closure code of its category', async () => {
  const submit = `POST ${ONE}/submit`;
  const [code] = CLOSURE_CODES;
  const server = field(JOB, {
    [`GET ${ONE}/files`]: () => items([]),
    [submit]: () => problem(422, 'work_order.photo_required'),
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Submit for review' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Submit for review' }));
  expect(await dialog.findByText('Add a photo of the finished work first.')).toBeInTheDocument();
  const send = dialog.getByRole('button', { name: 'Submit for review' });
  await user.click(send);
  const summary = dialog.getByRole('textbox', { name: /^What was done\?/ });
  await waitFor(() => expect(summary).toHaveAccessibleDescription(/Fill in this field\./));
  expect(dialog.getByRole('button', { name: /^Closure code/ })).toHaveAccessibleDescription(/Fill in this field\./);
  expect(server.sent(submit)).toEqual([]);

  await user.type(summary, 'New filter');
  await choose(user, /^Closure code/, code?.name ?? '');
  await user.click(send);
  // The refusal keeps what was written.
  await expectAlert('Add a photo of the finished work first.');
  expect(summary).toHaveValue('New filter');
  expect(server.sent(submit)).toEqual([{ version: 7, solution: 'New filter', closureCodeId: code?.id }]);
});

test('time by hand is sent with the same key until the server confirms it', async () => {
  const add = `POST ${ONE}/time-entries`;
  const server = field(JOB, { [add]: lost });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add time' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add time' }));
  for (const [name, time] of [[/^Start time/, '8:15 AM'], [/^End time/, '8:45 AM']] as const) {
    const input = dialog.getByRole('textbox', { name });
    await user.clear(input);
    await user.type(input, time);
    await user.tab();
  }
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText(UNCONFIRMED)).toBeInTheDocument();

  server.on({ [add]: () => problem(409, 'idempotency.replayed') });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  const [first, second] = server.sent(add) as { startedAt: string; endedAt: string; note: null }[];
  expect(second).toEqual(first);
  expect(first?.note).toBeNull();
  expect(Date.parse(first?.endedAt ?? '') - Date.parse(first?.startedAt ?? '')).toBe(30 * 60_000);
  const keys = keysOf(server, add);
  expect(keys[1]).toBe(keys[0]);
});

test('a photo that was not confirmed stays chosen and is sent again with the same key', async () => {
  const upload = `POST ${ONE}/files`;
  const server = field(JOB, { [upload]: lost });
  const { user } = await openApp(PAGE, server);
  await user.upload(await screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('filter.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByText(UNCONFIRMED)).toBeInTheDocument();
  expect(screen.queryByText('The file is saved.')).not.toBeInTheDocument();
  expect(screen.getByText('filter.jpg')).toBeInTheDocument();

  server.on({ [upload]: () => PHOTO });
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByText('The file is saved.')).toBeInTheDocument();
  const [first, second] = keysOf(server, upload);
  expect(second).toBe(first);
  expect(server.sent(upload)).toEqual([{ type: 'image/jpeg', text: 'pixels' }, { type: 'image/jpeg', text: 'pixels' }]);

  // The same file chosen on purpose after the confirmation is a new request.
  await user.upload(screen.getByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('filter.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  await waitFor(() => expect(server.sent(upload)).toHaveLength(3));
  expect(keysOf(server, upload)[2]).not.toBe(first);
});
