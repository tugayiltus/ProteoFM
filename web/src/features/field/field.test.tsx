// @vitest-environment jsdom
import { onlineManager } from '@tanstack/react-query';
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, PHOTO } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { screenOf } from '../../../test/screens';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CLOSURE_CODES } from '../../../test/workCatalog';
import { BY_HAND, JOB, MEASURED, RUNNING, sideRoutes, WORK_HISTORY, workItem } from '../../../test/workOrders';
import type { WorkOrderDetails } from '../workOrders/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/work-orders`;
const ONE = `${ORG}/work-orders/${JOB.id}`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const UNCONFIRMED = /^It is not certain that this was saved/;
const TIME_UNCONFIRMED = /^It is not certain that this time was saved/;
const OVERTAKEN = /^It is not certain that your last change was saved/;
const NO_CONNECTION = 'There is no connection to the server.';
const UUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/;
const ADD_TIME = `POST ${ONE}/time-entries`;
/** Long enough for the second try of a question. */
const PATIENT = { timeout: 5000 };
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
  ...sideRoutes(ONE),
  [`GET ${ORG}/closure-codes`]: () => items(CLOSURE_CODES),
  ...more,
});

const keysOf = (server: FakeApi, route: string) => (
  server.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);

type User = Awaited<ReturnType<typeof openApp>>['user'];

afterEach(() => {
  onlineManager.setOnline(true);
  vi.useRealTimers();
});

const expectHeadingFocused = () => waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());

async function openDialog(user: User, name: string, opener = name) {
  await user.click(await screen.findByRole('button', { name: opener }));
  return within(await screen.findByRole('dialog', { name }));
}

async function enterTimes(user: User, dialog: Awaited<ReturnType<typeof openDialog>>, start: string, end: string) {
  for (const [name, time] of [[/^Start time/, start], [/^End time/, end]] as const) {
    const input = dialog.getByRole('textbox', { name });
    await user.clear(input);
    await user.type(input, time);
    await user.tab();
  }
}

/** The steps that the page offers once it knows whether a timer runs. */
async function offered() {
  await screen.findByRole('table', { name: 'Recorded time' });
  return STEPS.filter((name) => screen.queryByRole('button', { name }) !== null);
}

/** A selector with a search field is a button that opens the search. A short one without it is a combobox. */
async function choose(user: User, role: 'button' | 'combobox', label: RegExp, option: string) {
  const selector = await screen.findByRole(role, { name: label });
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
    const query = new URLSearchParams(server.asked(LIST).at(-1));
    return items(query.has('measure') ? [] : [undated, later, urgent, sooner].filter((item) => item.status === query.get('status')));
  } });
  await openApp('/field/my-jobs', server);

  const list = within(await screen.findByRole('group', { name: 'My jobs' }));
  expect(list.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(
    ['urgent', 'sooner', 'later', 'undated'].map((id) => `/field/my-jobs/${id}`),
  );
  const asked = server.asked(LIST).map((query) => new URLSearchParams(query));
  expect(asked.every((query) => query.get('group') === 'AssignedToMe')).toBe(true);
  expect(asked.filter((query) => query.has('measure')).map((query) => query.get('measure'))).toEqual(['Overdue']);
  expect(asked.flatMap((query) => query.get('status') ?? []).sort()).toEqual(['Assigned', 'InProgress', 'OnHold', 'PendingReview', 'Postponed', 'Viewed']);
});

test('the server decides which work is late, also for work that waits for a review', async () => {
  const past = { ...workItem(JOB), id: 'paused', title: 'Standing still', dueAt: '2020-02-01T09:00:00Z', status: 'OnHold' as const };
  const submitted = { ...past, id: 'submitted', title: 'Handed in', status: 'PendingReview' as const };
  const server = field(JOB);
  server.on({ [LIST]: () => {
    const query = new URLSearchParams(server.asked(LIST).at(-1));
    return items(query.get('measure') === 'Overdue' ? [submitted] : [past, submitted].filter((item) => item.status === query.get('status')));
  } });
  await openApp('/field/my-jobs', server);

  const list = within(await screen.findByRole('group', { name: 'My jobs' }));
  const rowOf = (title: string) => list.getAllByRole('listitem').find((row) => within(row).queryByText(title))?.textContent;
  expect(rowOf('Handed in')).toContain('Overdue since');
  // The clock of this work stopped before its target. Only the server knows that.
  expect(rowOf('Standing still')).not.toContain('Overdue since');
  expect(list.getAllByText(/^Overdue since/)).toHaveLength(1);
});

test('the list puts what runs, what is late and what is due today above the rest', async () => {
  const job = { ...workItem(JOB), dueAt: null, status: 'Assigned' as const };
  const mine = [{ ...job, id: 'rest' }, { ...job, id: 'today', dueAt: new Date().toISOString() }, { ...job, id: 'late' }, { ...job, id: 'running', status: 'InProgress' as const }];
  const server = field(JOB);
  server.on({ [LIST]: () => {
    const query = new URLSearchParams(server.asked(LIST).at(-1));
    return items(query.has('measure') ? mine.slice(2, 3) : mine.filter((item) => item.status === query.get('status')));
  } });
  await openApp('/field/my-jobs', server);

  const group = within(await screen.findByRole('group', { name: 'My jobs' }));
  expect(group.getAllByRole('heading', { level: 2 }).map(({ textContent }) => textContent)).toEqual(['In progress', 'Overdue', 'Due today', 'Other work']);
  expect(group.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(['running', 'late', 'today', 'rest'].map((id) => `/field/my-jobs/${id}`));
});

test('work starts from its row, once, and its page opens', async () => {
  const start = `POST ${ONE}/start`;
  const job = { ...workItem(JOB), status: 'Assigned' as const };
  const running = { ...job, id: 'running', title: 'Runs already', status: 'InProgress' as const };
  const server = field(JOB, { [start]: problem(409, 'version.conflict') });
  server.on({ [LIST]: () => {
    const query = new URLSearchParams(server.asked(LIST).at(-1));
    return items(query.has('measure') ? [] : [job, running].filter((item) => item.status === query.get('status')));
  } });
  const app = await openApp('/field/my-jobs', server);

  const list = within(await screen.findByRole('group', { name: 'My jobs' }));
  // Work that runs has nothing to start.
  expect(list.getAllByRole('button')).toHaveLength(1);
  await app.user.click(list.getByRole('button', { name: 'Start the work' }));
  await expectAlert('Someone else has changed this in the meantime.');
  expect(app.address()).toBe('/field/my-jobs');

  server.on({ [start]: () => JOB });
  await app.user.click(list.getByRole('button', { name: 'Start the work' }));
  await waitFor(() => expect(app.address()).toBe(PAGE));
  expect(server.sent(start)).toEqual([{ version: job.version }, { version: job.version }]);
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

test('a photo of the work has no link before its check', async () => {
  await openApp(PAGE, field(JOB, { [`GET ${ONE}/files`]: () => items([{ ...PHOTO, scanState: 'Waiting' }]) }));
  expect(await screen.findByText(/^Being checked/)).toBeInTheDocument();
  expect(screen.getByText(PHOTO.name)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: PHOTO.name })).toBeNull();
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
  expect(first).toMatch(UUID);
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
  await waitFor(() => expect(dialog.getByRole('combobox', { name: /^Reason/ })).toHaveAccessibleDescription(/Fill in this field\./));

  await choose(user, 'combobox', /^Reason/, 'Other reason');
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
  expect(await dialog.findByText(/^This work needs a photo that you add yourself after the start of the work/)).toBeInTheDocument();
  const send = dialog.getByRole('button', { name: 'Submit for review' });
  await user.click(send);
  const summary = dialog.getByRole('textbox', { name: /^What was done\?/ });
  await waitFor(() => expect(summary).toHaveAccessibleDescription(/Fill in this field\./));
  expect(dialog.getByRole('button', { name: /^Closure code/ })).toHaveAccessibleDescription(/Fill in this field\./);
  expect(server.sent(submit)).toEqual([]);

  await user.type(summary, 'New filter');
  await choose(user, 'button', /^Closure code/, code?.name ?? '');
  await user.click(send);
  // The refusal keeps what was written.
  await expectAlert('Add a photo of the finished work first.');
  expect(summary).toHaveValue('New filter');
  expect(server.sent(submit)).toEqual([{ version: 7, solution: 'New filter', closureCodeId: code?.id }]);
});

test('what was written for a delivery is there again after the photo was added', async () => {
  const server = field(JOB, { [`POST ${ONE}/submit`]: () => problem(422, 'work_order.photo_required') });
  const { user } = await openApp(PAGE, server);
  const [code] = CLOSURE_CODES;
  const dialog = await openDialog(user, 'Submit for review');
  await user.type(dialog.getByRole('textbox', { name: /^What was done\?/ }), 'Cleaned the housing');
  await choose(user, 'button', /^Closure code/, code?.name ?? '');
  await user.click(dialog.getByRole('button', { name: 'Submit for review' }));
  await expectAlert('Add a photo of the finished work first.');
  await user.click(dialog.getByRole('button', { name: 'Cancel' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Close without saving?' })).getByRole('button', { name: 'Close without saving' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  const again = await openDialog(user, 'Submit for review');
  expect(again.getByRole('textbox', { name: /^What was done\?/ })).toHaveValue('Cleaned the housing');
  expect(again.getByRole('button', { name: /^Closure code/ })).toHaveTextContent(code?.name ?? '');
});

test('time by hand is sent with the same key until the server confirms it', async () => {
  const server = field(JOB, { [ADD_TIME]: lost });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await enterTimes(user, dialog, '8:15 AM', '8:45 AM');
  const listsBefore = server.asked(`GET ${ONE}/time-entries`).length;
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText(TIME_UNCONFIRMED)).toBeInTheDocument();
  // The entry can have arrived, so the list is read again.
  await waitFor(() => expect(server.asked(`GET ${ONE}/time-entries`).length).toBeGreaterThan(listsBefore));

  // Changed content would be a second record.
  for (const name of [/^Start time/, /^End time/, /^Note/]) {
    // A locked field can still be reached and read, so it is not disabled for the browser.
    const locked = dialog.getByRole('textbox', { name });
    expect(locked).toHaveAttribute('aria-disabled', 'true');
    expect(locked).toHaveAttribute('readonly');
  }

  server.on({ [ADD_TIME]: () => problem(409, 'idempotency.replayed') });
  await user.click(dialog.getByRole('button', { name: 'Send it again' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  const [first, second] = server.sent(ADD_TIME) as { startedAt: string; endedAt: string; note: null }[];
  expect(second).toEqual(first);
  expect(first).toMatchObject({ activity: 'Work', note: null });
  expect(Date.parse(first?.endedAt ?? '') - Date.parse(first?.startedAt ?? '')).toBe(30 * 60_000);
  const keys = keysOf(server, ADD_TIME);
  expect(keys[0]).toMatch(UUID);
  expect(keys[1]).toBe(keys[0]);
  expect(await screen.findByRole('button', { name: 'Add time' })).toBeInTheDocument();
});

test('time without an answer is still there after its dialog was closed', async () => {
  const server = field(JOB, { [ADD_TIME]: lost });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await enterTimes(user, dialog, '9:15 AM', '9:45 AM');
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'Second filter');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await dialog.findByText(TIME_UNCONFIRMED);
  await user.click(dialog.getByRole('button', { name: 'Cancel' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Close without saving?' })).getByRole('button', { name: 'Close without saving' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  expect(screen.getByText(TIME_UNCONFIRMED)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add time' })).not.toBeInTheDocument();
  const again = await openDialog(user, 'Add time', 'Send it again');
  expect(again.getByRole('textbox', { name: /^Note/ })).toHaveValue('Second filter');

  // Without the right to go on the server does not say whether the first try has arrived.
  server.on({ [ADD_TIME]: () => problem(403, 'auth.forbidden') });
  await user.click(again.getByRole('button', { name: 'Send it again' }));
  await expectAlert('You are not allowed to do this.');
  expect(again.getByText(TIME_UNCONFIRMED)).toBeInTheDocument();

  server.on({ [ADD_TIME]: () => BY_HAND });
  await user.click(again.getByRole('button', { name: 'Send it again' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(screen.queryByText(TIME_UNCONFIRMED)).not.toBeInTheDocument();
  const [first, ...others] = server.sent(ADD_TIME);
  expect(others).toEqual([first, first]);
  expect(new Set(keysOf(server, ADD_TIME)).size).toBe(1);
});

test('other time after a lost answer is a decision of the person and a new request', async () => {
  const server = field(JOB, { [ADD_TIME]: lost });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await enterTimes(user, dialog, '10:15 AM', '10:45 AM');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await dialog.findByText(TIME_UNCONFIRMED);
  expect(dialog.getByText(/look into the list of recorded time first/)).toBeInTheDocument();

  await user.click(dialog.getByRole('button', { name: 'Enter other time' }));
  // The button is gone, so the focus moves on to the entry.
  await waitFor(() => expect(document.activeElement?.closest('form')).not.toBeNull());
  server.on({ [ADD_TIME]: () => BY_HAND });
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'Other work');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(ADD_TIME)[1]).toMatchObject({ note: 'Other work' });
  const [first, second] = keysOf(server, ADD_TIME);
  expect(second).toMatch(UUID);
  expect(second).not.toBe(first);
});

test('an end before the start is refused at the field, and the entry can be corrected', async () => {
  const server = field(JOB, {
    [ADD_TIME]: () => problem(400, 'validation.failed', { errors: { endedAt: ['work_order.time_range'] } }),
  });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await enterTimes(user, dialog, '8:45 AM', '8:15 AM');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Enter at least 1 minute and at most 24 hours.')).toBeInTheDocument();
  expect(dialog.queryByText(TIME_UNCONFIRMED)).not.toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^End time/ })).toBeEnabled();
});

test('a time that the clock shows twice is neither offered nor sent', async () => {
  // The clocks of Berlin go back on 2027-10-31 at 01:00 UTC. It is 02:10 there for the first time.
  vi.useFakeTimers({ toFake: ['Date'], now: Date.parse('2027-10-31T00:10:00Z') });
  const server = field({ ...JOB, timeZone: 'Europe/Berlin' });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  expect(dialog.getByRole('textbox', { name: /^End time/ })).toHaveDisplayValue(/1:59/);
  await enterTimes(user, dialog, '1:15 AM', '2:05 AM');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText(/^The clocks change at this time/)).toBeInTheDocument();
  expect(server.sent(ADD_TIME)).toEqual([]);
});

test('time by hand is not sent while its end cannot be read', async () => {
  const server = field(JOB);
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await enterTimes(user, dialog, '8:15 AM', '8:45 AM');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^End time/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectUnreadRefused();
  expect(server.sent(ADD_TIME)).toEqual([]);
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

test.each([
  [400, 'file.type', 'This file cannot be used.'],
  [413, 'file.too_large', 'This file is too large.'],
  [409, 'work_order.too_many_files', 'This work already has 100 files.'],
  [503, 'storage.unavailable', 'Files are not available at the moment.'],
])('a file refused with %i %s says why and stays chosen', async (status, code, text) => {
  const server = field(JOB, { [`POST ${ONE}/files`]: () => problem(status, code) });
  const { user } = await openApp(PAGE, server);
  await user.upload(await screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('filter.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  await expectAlert(text);
  expect(screen.getByText('filter.jpg')).toBeInTheDocument();
  expect(screen.queryByText('The file is saved.')).not.toBeInTheDocument();
});

test('the reason of a refused file stays when no more files are possible', async () => {
  let job: WorkOrderDetails = JOB;
  const server = field(JOB, {
    [`GET ${ONE}`]: () => job,
    [`POST ${ONE}/files`]: () => {
      job = { ...JOB, canWork: false, version: 8 };
      return problem(403, 'auth.forbidden');
    },
  });
  const { user } = await openApp(PAGE, server);
  await user.upload(await screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('filter.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByText('This work is not assigned to you.')).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Upload' })).not.toBeInTheDocument());
  await expectAlert('You are not allowed to do this.');
});

test.each([
  [409, 'version.conflict', 'Someone else has changed this in the meantime.'],
  [403, 'auth.forbidden', 'You are not allowed to do this.'],
  [404, 'not_found', 'This item does not exist any more.'],
])('a step refused with %i %s says why, also when the work has gone to somebody else', async (status, code, text) => {
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned' };
  const server = field(JOB, {
    [`GET ${ONE}`]: () => job,
    [`POST ${ONE}/start`]: () => {
      job = { ...job, canWork: false, version: 8 };
      return problem(status, code);
    },
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));
  expect(await screen.findByText('This work is not assigned to you.')).toBeInTheDocument();
  await expectAlert(text);
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
});

test.each([
  [409, 'version.conflict', 'Someone else has changed this in the meantime.'],
  [403, 'auth.forbidden', 'You are not allowed to do this.'],
  [404, 'not_found', 'This item does not exist any more.'],
])('a dialog refused with %i %s says why and keeps the text', async (status, code, text) => {
  const { user } = await openApp(PAGE, field(JOB, { [`POST ${ONE}/hold`]: () => problem(status, code) }));
  const dialog = await openDialog(user, 'Pause the work');
  await choose(user, 'combobox', /^Reason/, 'Waiting for parts');
  await user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'Ordered');
  await user.click(dialog.getByRole('button', { name: 'Pause the work' }));
  await expectAlert(text);
  expect(dialog.getByRole('textbox', { name: /^Note/ })).toHaveValue('Ordered');
});

test('a step without an answer is not called saved when somebody else has changed the work', async () => {
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned' };
  const server = field(JOB, {
    [`GET ${ONE}`]: () => job,
    [`POST ${ONE}/start`]: () => {
      job = { ...job, title: 'Another title', version: 8 };
      return lost();
    },
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));
  expect(await screen.findByText(OVERTAKEN)).toBeInTheDocument();
  expect(screen.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
});

test('"saved" goes when something later fails', async () => {
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned' };
  const server = field(JOB, {
    [`GET ${ONE}`]: () => job,
    [`POST ${ONE}/start`]: () => {
      job = { ...JOB, version: 8 };
      return job;
    },
    [`POST ${ONE}/files`]: () => problem(400, 'file.type'),
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));
  await screen.findByText('Your changes are saved.');
  await user.upload(await screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' }), chosenFile('filter.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  await expectAlert('This file cannot be used.');
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
});

test('after a step and after a dialog the focus goes to the title', async () => {
  let job: WorkOrderDetails = { ...JOB, status: 'Assigned' };
  const become = (next: Partial<WorkOrderDetails>) => () => {
    job = { ...job, ...next, version: job.version + 1 };
    return job;
  };
  // An answer over a network takes a moment, and the button waits for it.
  let arrive = () => {};
  const arrival = new Promise<void>((resolve) => {
    arrive = resolve;
  });
  const start = become({ status: 'InProgress' });
  const server = field(JOB, {
    [`GET ${ONE}`]: () => job,
    [`POST ${ONE}/start`]: () => arrival.then(start),
    [`POST ${ONE}/hold`]: become({ status: 'OnHold' }),
  });
  const { user } = await openApp(PAGE, server);
  const starter = await screen.findByRole('button', { name: 'Start the work' });
  await user.click(starter);
  await waitFor(() => expect(starter).toHaveAttribute('aria-busy', 'true'));
  arrive();
  await screen.findByText('Your changes are saved.');
  await expectHeadingFocused();

  const dialog = await openDialog(user, 'Pause the work');
  await choose(user, 'combobox', /^Reason/, 'Waiting for parts');
  await user.click(dialog.getByRole('button', { name: 'Pause the work' }));
  await screen.findByRole('button', { name: 'Continue the work' });
  await expectHeadingFocused();
});

test('a pause and a delivery without an answer are sent again with the same key', async () => {
  const hold = `POST ${ONE}/hold`;
  const submit = `POST ${ONE}/submit`;
  const server = field(JOB, { [hold]: lost, [submit]: lost });
  const { user } = await openApp(PAGE, server);
  const pause = await openDialog(user, 'Pause the work');
  await choose(user, 'combobox', /^Reason/, 'Waiting for parts');
  await user.click(pause.getByRole('button', { name: 'Pause the work' }));
  await pause.findByText(UNCONFIRMED);
  server.on({ [hold]: () => JOB });
  await user.click(pause.getByRole('button', { name: 'Pause the work' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  const delivery = await openDialog(user, 'Submit for review');
  await user.type(delivery.getByRole('textbox', { name: /^What was done\?/ }), 'New seal');
  await choose(user, 'button', /^Closure code/, CLOSURE_CODES[0]?.name ?? '');
  await user.click(delivery.getByRole('button', { name: 'Submit for review' }));
  await delivery.findByText(UNCONFIRMED);
  server.on({ [submit]: () => JOB });
  await user.click(delivery.getByRole('button', { name: 'Submit for review' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  for (const route of [hold, submit]) {
    const [first, second] = keysOf(server, route);
    expect(first).toMatch(UUID);
    expect(second).toBe(first);
  }
});

test.each([['/field/my-jobs', LIST], [PAGE, `GET ${ONE}`]])('without a connection %s says so and can try again', async (address, route) => {
  // The browser knows that it is offline. A question must not wait in silence for that to end.
  onlineManager.setOnline(false);
  const server = field(JOB, { [route]: lost });
  const { user } = await openApp(address, server);
  await waitFor(() => expect(alertText()).toContain(NO_CONNECTION), PATIENT);
  expect(screen.queryByText('No unfinished work is assigned to you.')).not.toBeInTheDocument();

  server.on({ [LIST]: () => items([workItem(JOB)]), [`GET ${ONE}`]: () => JOB });
  await user.click(screen.getByRole('button', { name: 'Try again' }));
  expect((await screen.findAllByText(JOB.title))[0]).toBeInTheDocument();
  await waitFor(() => expect(alertText()).toBe(''));
});

test('the list reads every page of the server', async () => {
  const all = Array.from({ length: 101 }, (_, index) => ({
    ...workItem(JOB), id: `job-${index}`, title: `Job ${index}`, number: `2026-${String(index).padStart(5, '0')}`,
  }));
  const server = field(JOB);
  server.on({ [LIST]: () => {
    const query = new URLSearchParams(server.asked(LIST).at(-1));
    const size = Number(query.get('pageSize'));
    const start = (Number(query.get('page')) - 1) * size;
    return query.get('status') === JOB.status ? { items: all.slice(start, start + size), total: all.length } : items([]);
  } });
  await openApp('/field/my-jobs', server);
  expect(await screen.findByText('Job 100')).toBeInTheDocument();
  expect(screen.getByText('Job 0')).toBeInTheDocument();
});

test('without the list of times the work can still go on', async () => {
  await openApp(PAGE, field(JOB, { [`GET ${ONE}/time-entries`]: () => problem(403, 'auth.forbidden') }));
  expect(await screen.findByRole('button', { name: 'Continue the work' })).toBeInTheDocument();
});

test.each([
  ['PendingReview', 'The work waits for a review.'],
  ['Postponed', 'The work is postponed.'],
  ['Closed', 'The work has ended.'],
] as const)('work that is %s says why there is nothing to do', async (status, text) => {
  await openApp(PAGE, field({ ...JOB, status }));
  expect(await screen.findByText((content) => content.startsWith(text))).toBeInTheDocument();
});

test.each([
  ['a technician', ['ViewWorkOrders'], ['Messages']],
  ['a technician who may scan and ask', ['ViewWorkOrders', 'CreateRequests'], ['Scan', 'Report a problem in words or a photo', 'Messages']],
  ['a planner', ['ViewWorkOrders', 'ManageWorkOrders'], ['Messages', 'Work schedule']],
] as const)('the quick menu shows %s only what the menu has', async (_who, permissions, entries) => {
  await openApp('/field/my-jobs', field(JOB, {
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }), [LIST]: () => items([]),
  }));
  await screen.findByRole('heading', { level: 1 });
  const menu = screen.queryByRole('group', { name: 'Quick menu' });
  expect(menu ? within(menu).getAllByRole('link').map(({ textContent }) => textContent) : []).toEqual(entries);
});

test('time by hand says what it was for, and time that is there already is refused with a reason', async () => {
  const server = field(JOB, { [ADD_TIME]: () => problem(409, 'work_order.time_overlap') });
  const { user } = await openApp(PAGE, server);
  const dialog = await openDialog(user, 'Add time');
  await choose(user, 'combobox', /^Activity/, 'Travel');
  await enterTimes(user, dialog, '8:15 AM', '8:45 AM');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  const reason = 'The timer already measured part of this time. Enter only time that was not measured.';
  expect((await dialog.findAllByText(reason))[0]).toBeInTheDocument();
  expect(server.sent(ADD_TIME)).toMatchObject([{ activity: 'Travel' }]);
});

test.each([[1, '1 minute'], [25, '25 minutes']])('a recorded time of %i reads as "%s"', async (minutes, words) => {
  screenOf(1600);
  await openApp(PAGE, field(JOB, { [`GET ${ONE}/time-entries`]: () => items([{ ...MEASURED, minutes }]) }));
  const table = within(await screen.findByRole('table', { name: 'Recorded time' }));
  expect(table.getByText(words)).toBeInTheDocument();
});

test('recorded time shows its activity, and its cost only to somebody who gets one', async () => {
  screenOf(1600);
  const cost = { hourlyRate: 300, currency: 'TRY', rateId: MEASURED.id, rateStartsOn: '2026-12-01', total: 450 };
  const server = field(JOB, { [`GET ${ONE}/time-entries`]: () => items([{ ...MEASURED, activity: 'Preparation', minutes: 90, cost }, RUNNING]) });
  const { unmount } = await openApp(PAGE, server);
  const table = within(await screen.findByRole('table', { name: 'Recorded time' }));
  expect(table.getByText('Preparation')).toBeInTheDocument();
  expect(table.getByRole('columnheader', { name: 'Cost' })).toBeInTheDocument();
  expect(table.getByText(/^TRY\s450\.00$/)).toBeInTheDocument();
  expect(table.getByText(/^TRY\s300\.00 an hour, rate from /)).toBeInTheDocument();
  unmount();

  await openApp(PAGE, field());
  const plain = within(await screen.findByRole('table', { name: 'Recorded time' }));
  expect(plain.queryByRole('columnheader', { name: 'Cost' })).not.toBeInTheDocument();
});
