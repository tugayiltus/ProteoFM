// @vitest-environment jsdom
import { focusManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { AVAILABLE, CONTINUED, ENDED_OPEN, forAdministrator, NOT_OFFERED, READ_ONLY, RUNNING, SAMPLES } from '../../../test/trial';
import { JOB, sideRoutes } from '../../../test/workOrders';

const ROOT = `/orgs/${NORTH.id}`;
const STATE = `GET ${ROOT}/entitlement`;
const START = `POST ${ROOT}/trials`;
const ADD = `POST ${ROOT}/samples`;
const REMOVE = `DELETE ${ROOT}/samples`;
const ENDED_TEXT = 'The trial is over. You can still read everything, but not change it.';
const RUNS_TEXT = /^The free trial runs until Jan 30, 2027, 2:37.PM \(Europe\/Istanbul\)\.$/;
const SECOND_SET = 'You can add a new set only when all of these samples are gone.';

const KEPT_BLOCKS = 'Until they are gone, you cannot add a new set.';
const NOT_RUNNING = 'Samples can be added only while the trial is running.';
const MINUTE_MS = 60_000;
const HOUR_MS = 60 * MINUTE_MS;
const RUNNING_SINCE = '2026-12-31T11:37:00Z';
const TRIAL_MS = 30 * 24 * HOUR_MS;

afterEach(() => {
  vi.useRealTimers();
  focusManager.setFocused(undefined);
});

const trial = (state: Handler | Reply, more: Record<string, Handler | Reply> = {}) =>
  new FakeApi({ 'GET /me': administrator(), [STATE]: state, ...more });

const heading = (name: string) => screen.findByRole('heading', { level: 1, name });
const button = (name: string) => screen.findByRole('button', { name });
const confirmRemoval = async (user: Awaited<ReturnType<typeof openApp>>['user']) => {
  await user.click(await button('Remove samples'));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Remove samples' }));
};
/** The notice above the pages is the only place with this link. A dialog hides it from a screen reader. */
const notice = () => screen.queryByRole('link', { name: 'About the trial', hidden: true });

test('without a trial on the server nothing of it can be seen', async () => {
  await openApp('/trial', trial(NOT_OFFERED));
  await heading('Page not found');
  expect(screen.queryByRole('link', { name: 'Free trial', hidden: true })).not.toBeInTheDocument();
  expect(screen.queryByText(RUNS_TEXT)).not.toBeInTheDocument();
  expect(screen.queryByText(ENDED_TEXT)).not.toBeInTheDocument();
});

test('samples that are still there after the operator turned trials off can only be removed', async () => {
  await openApp('/trial', trial(forAdministrator(NOT_OFFERED, { samples: SAMPLES })));
  await heading('Samples');
  expect(await button('Remove samples')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add samples' })).not.toBeInTheDocument();
  expect(screen.queryByText('Not started')).not.toBeInTheDocument();
  expect(screen.queryByText(SECOND_SET)).not.toBeInTheDocument();
});

test('an administrator starts the trial once, and the page then names its last day', async () => {
  let isStarted = false;
  let letGo = () => {};
  // The page moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const server = trial(
    () => (isStarted ? forAdministrator(RUNNING, { canAddSamples: true }) : forAdministrator(AVAILABLE, { canStart: true })),
    { [START]: async () => {
      await gate;
      isStarted = true;
      return forAdministrator(RUNNING, { canAddSamples: true });
    } },
  );
  const { user } = await openApp('/trial', server);
  expect(await screen.findByText('The trial takes 30 days.')).toBeInTheDocument();
  expect(screen.getByText('The trial starts at once. An organization can start it only one time.')).toBeInTheDocument();
  await user.click(await button('Start the trial'));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Start the trial' })).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await screen.findByText('Running')).toBeInTheDocument();
  expect(screen.getByText('Jan 30, 2027')).toBeInTheDocument();
  expect(screen.getByText(/^Jan 30, 2027, 2:37.PM \(Europe\/Istanbul\)$/)).toBeInTheDocument();
  expect(screen.getByText(RUNS_TEXT)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Start the trial' })).not.toBeInTheDocument();
  await waitFor(async () => expect(await heading('Free trial')).toHaveFocus());
  expect(server.sent(START)).toHaveLength(1);
});

test('a trial that ends at midnight has the day before as its last one, and the notice names the midnight', async () => {
  await openApp('/trial', trial(forAdministrator({ ...RUNNING, endsAt: '2027-01-30T21:00:00Z' })));
  expect(await screen.findByText('Jan 30, 2027')).toBeInTheDocument();
  expect(await screen.findByText(/^The free trial runs until Jan 31, 2027, 12:00.AM \(Europe\/Istanbul\)\.$/)).toBeInTheDocument();
});

test.each([
  [90, 'After the end the data is kept for 90 days. This app does not delete it by itself after that.'],
  [null, 'The operator has set no limit for how long the data is kept after the end.'],
])('before the start an administrator reads how long the data is kept: %s', async (keepDataDays, text) => {
  await openApp('/trial', trial(forAdministrator(AVAILABLE, { canStart: true, keepDataDays })));
  expect(await screen.findByText(text)).toBeInTheDocument();
});

test('a trial that does not start gives the reason and keeps the button', async () => {
  const server = trial(forAdministrator(AVAILABLE, { canStart: true }), { [START]: () => problem(503, 'trial.unavailable') });
  const { user } = await openApp('/trial', server);
  await user.click(await button('Start the trial'));
  await expectAlert('This server offers no trial.');
  // Astryx locks a button only with this attribute.
  expect(await button('Start the trial')).not.toHaveAttribute('aria-disabled', 'true');
});

test('somebody else sees the state and what the end means, and can change nothing', async () => {
  await openApp('/trial', new FakeApi({ 'GET /me': account(), [STATE]: RUNNING }));
  await heading('Free trial');
  expect(await screen.findByText('Nothing is deleted at the end. People can still sign in and read everything.')).toBeInTheDocument();
  expect(screen.getByText('The operator of this server decides whether changes stay possible after the end.')).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Samples' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /sample|start/i })).not.toBeInTheDocument();
});

test('before the start somebody else learns who can start it', async () => {
  await openApp('/trial', new FakeApi({ 'GET /me': account(), [STATE]: AVAILABLE }));
  expect(await screen.findByText('An administrator of the organization can start the trial.')).toBeInTheDocument();
  expect(notice()).not.toBeInTheDocument();
});

test.each([
  ['open', ENDED_OPEN, 'Ended, everything goes on', false],
  ['read only', READ_ONLY, 'Ended, read only', true],
])('an end that is %s says so, and nothing is deleted', async (_name, entitlement, state, hasNotice) => {
  const server = trial(forAdministrator({ ...entitlement, dataKeptUntil: '2028-01-30T21:00:00Z' }, { contactUrl: 'https://help.test/trial' }));
  await openApp('/trial', server);
  expect(await screen.findByText(state)).toBeInTheDocument();
  expect(screen.getByText(/^Nothing is deleted at the end\./)).toBeInTheDocument();
  expect(screen.getByText(/^The operator names Jan 30, 2028 as the last day .* does not delete it by itself/)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Ask how to go on' })).toHaveAttribute('href', 'https://help.test/trial');
  expect(screen.queryAllByText(/^Some things stay possible: close the access of a person/)).toHaveLength(hasNotice ? 1 : 0);
  expect(notice() !== null).toBe(hasNotice);
});

test('a trial that the operator lets go on has no end and no notice', async () => {
  await openApp('/trial', trial(forAdministrator(CONTINUED)));
  expect(await screen.findByText('Continued without an end')).toBeInTheDocument();
  expect(screen.queryByText('Last day')).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'What the end means' })).not.toBeInTheDocument();
  expect(notice()).not.toBeInTheDocument();
});

test('a state that cannot be read is an error and not a missing page', async () => {
  await openApp('/trial', trial(() => problem(403, 'auth.forbidden')));
  await heading('Free trial');
  await expectAlert('You are not allowed to do this.');
});

test('samples are added, and the page says how many there are', async () => {
  let isAdded = false;
  const server = trial(() => forAdministrator(RUNNING, isAdded ? { samples: SAMPLES } : { canAddSamples: true }), {
    [ADD]: () => {
      isAdded = true;
      return SAMPLES;
    },
  });
  const { user } = await openApp('/trial', server);
  expect(await screen.findByText(/You can remove them again, also after the trial\. A sample that something of your own refers to stays\.$/)).toBeInTheDocument();
  await user.click(await button('Add samples'));
  expect(await screen.findByText('There are 12 sample records.')).toBeInTheDocument();
  expect(screen.getByText('The samples are added.')).toBeInTheDocument();
  expect(screen.getByText(SECOND_SET)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the site with the samples' })).toHaveAttribute('href', `/locations/${SITE.id}`);
  expect(screen.queryByRole('button', { name: 'Add samples' })).not.toBeInTheDocument();
});

test('the removal asks first, and names the samples whose recorded time goes with them', async () => {
  let isRemoved = false;
  const server = trial(() => forAdministrator(RUNNING, isRemoved ? { canAddSamples: true } : { samples: SAMPLES }), {
    [REMOVE]: () => {
      isRemoved = true;
      return { removed: 12, kept: [] };
    },
  });
  const { user } = await openApp('/trial', server);
  await user.click(await button('Remove samples'));
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('Remove 12 sample records? Your own records stay as they are.');
  expect(question).toHaveTextContent('Time that was recorded on samples is deleted too. It affects 2 samples.');
  expect(question).toHaveTextContent('Everything that was changed or entered on a sample that is removed is deleted with it.');
  expect(server.sent(REMOVE)).toEqual([]);
  await user.click(within(question).getByRole('button', { name: 'Remove samples' }));
  expect(await screen.findByText('12 sample records are removed.')).toBeInTheDocument();
  expect(await button('Add samples')).toBeInTheDocument();
  expect(screen.queryByRole('list', { name: 'Samples that have stayed' })).not.toBeInTheDocument();
});

test('without recorded time the question says that none is lost', async () => {
  const { user } = await openApp('/trial', trial(forAdministrator(ENDED_OPEN, { samples: { ...SAMPLES, withRecordedTime: 0 } })));
  await user.click(await button('Remove samples'));
  expect(await screen.findByRole('alertdialog')).toHaveTextContent('At the moment no sample has recorded time.');
});

test('the page says which samples stayed and why, and that they block a second set', async () => {
  const kept = [
    { kind: 'Facility', id: SITE.id, name: 'Sample site' },
    { kind: 'Asset', id: '0199b3a0-0000-7000-8000-0000000000e2', name: 'Sample pump' },
  ];
  let isRemoved = false;
  const server = trial(() => forAdministrator(RUNNING, { samples: isRemoved ? { ...SAMPLES, records: 2, withRecordedTime: 0 } : SAMPLES }), {
    [REMOVE]: () => {
      isRemoved = true;
      return { removed: 10, kept };
    },
  });
  const { user } = await openApp('/trial', server);
  await user.click(await button('Remove samples'));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Remove samples' }));
  expect(await screen.findByRole('heading', { name: '2 samples have stayed' })).toBeInTheDocument();
  expect(screen.getByText(/^Something else refers to them/)).toBeInTheDocument();
  expect(screen.getByText(KEPT_BLOCKS)).toBeInTheDocument();
  const list = within(screen.getByRole('list', { name: 'Samples that have stayed' }));
  expect(list.getByRole('link', { name: /Sample site/ })).toHaveAttribute('href', `/locations/${SITE.id}`);
  expect(list.getByRole('link', { name: /Sample pump/ })).toHaveAttribute('href', `/assets/${kept[1]?.id}`);
  expect(await screen.findByText('There are 2 sample records.')).toBeInTheDocument();
  expect(screen.getByText(SECOND_SET)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add samples' })).not.toBeInTheDocument();
});

test('after the end a sample that stayed does not speak of a new set', async () => {
  const server = trial(forAdministrator(ENDED_OPEN, { samples: SAMPLES }), {
    [REMOVE]: { removed: 0, kept: [{ kind: 'Facility', id: SITE.id, name: 'Sample site' }] },
  });
  const { user } = await openApp('/trial', server);
  await confirmRemoval(user);
  expect(await screen.findByRole('heading', { name: '1 sample has stayed' })).toBeInTheDocument();
  expect(screen.getByText('This time no sample record is removed.')).toBeInTheDocument();
  expect(screen.queryByText(KEPT_BLOCKS)).not.toBeInTheDocument();
  expect(screen.queryByText(SECOND_SET)).not.toBeInTheDocument();
});

test('with trials turned off the page stays after everything is removed, and shows the result', async () => {
  let isRemoved = false;
  const server = trial(() => forAdministrator(NOT_OFFERED, { samples: isRemoved ? null : SAMPLES }), {
    [REMOVE]: () => {
      isRemoved = true;
      return { removed: 12, kept: [] };
    },
  });
  const { user } = await openApp('/trial', server);
  await confirmRemoval(user);
  expect(await screen.findByText('12 sample records are removed.')).toBeInTheDocument();
  expect(await heading('Samples')).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Remove samples' })).not.toBeInTheDocument());
  expect(screen.queryByText('Page not found')).not.toBeInTheDocument();
  // There is no trial here, so nothing may point to one.
  expect(screen.queryByText(NOT_RUNNING)).not.toBeInTheDocument();
});

test('the question tells what is there when it opens and not what was there when the page did', async () => {
  let withRecordedTime = 0;
  const server = trial(() => forAdministrator(RUNNING, { samples: { ...SAMPLES, withRecordedTime } }));
  const { user } = await openApp('/trial', server);
  await button('Remove samples');
  withRecordedTime = 3;
  await user.click(await button('Remove samples'));
  expect(await screen.findByRole('alertdialog')).toHaveTextContent('It affects 3 samples.');
});

test('the question does not open when the state cannot be read again', async () => {
  let isLost = false;
  const server = trial(() => (isLost ? problem(403, 'auth.forbidden') : forAdministrator(RUNNING, { samples: SAMPLES })));
  const { user } = await openApp('/trial', server);
  await button('Remove samples');
  isLost = true;
  await user.click(await button('Remove samples'));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(server.sent(REMOVE)).toEqual([]);
});

test('a removal whose answer got lost is named also when no sample is left, and a second try says so', async () => {
  let isRemoved = false;
  const server = trial(() => forAdministrator(RUNNING, isRemoved ? { canAddSamples: true } : { samples: SAMPLES }), {
    [REMOVE]: () => {
      if (isRemoved) {
        return { removed: 0, kept: [] };
      }

      isRemoved = true;
      return problem(503, 'server.unavailable');
    },
  });
  const { user } = await openApp('/trial', server);
  await confirmRemoval(user);
  await user.click(await button('Try again'));
  expect(await screen.findByText('There is no further sample.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument();
  expect(server.sent(REMOVE)).toHaveLength(2);
});

/** An open page with a running trial. The clock starts when the trial starts and goes on by itself, so that a search can wait. */
const openWhileRunning = async (state: () => Reply) => {
  vi.useFakeTimers({
    toFake: ['setTimeout', 'clearTimeout', 'Date'], now: new Date(RUNNING_SINCE), shouldAdvanceTime: true,
  });
  const server = new FakeApi({
    'GET /me': account(), [STATE]: state,
    'GET /profile': { displayName: 'Ada Yılmaz', email: 'ada@north.test', locale: null, timeZone: null, version: 1 },
  });
  await openApp('/profile', server);
  expect(await screen.findByText(RUNS_TEXT)).toBeInTheDocument();
  return { asked: () => server.asked(STATE).length };
};

test('a page that stays open asks nothing before the end of the trial, so that an idle session can end', async () => {
  const { asked } = await openWhileRunning(() => RUNNING);
  const atFirst = asked();
  // The whole time is longer than one timer of a browser can be.
  await act(() => vi.advanceTimersByTimeAsync(TRIAL_MS - HOUR_MS));
  expect(asked()).toBe(atFirst);
});

test('a page that stays open notices that the trial has ended, and then asks no more', async () => {
  let state = RUNNING;
  const { asked } = await openWhileRunning(() => state);
  await act(() => vi.advanceTimersByTimeAsync(TRIAL_MS - HOUR_MS));
  const before = asked();
  state = READ_ONLY;
  await act(() => vi.advanceTimersByTimeAsync(HOUR_MS + MINUTE_MS));
  expect(await screen.findByText(ENDED_TEXT)).toBeInTheDocument();
  expect(asked()).toBe(before + 1);
  await act(() => vi.advanceTimersByTimeAsync(HOUR_MS));
  expect(asked()).toBe(before + 1);
});

test('a server that still calls the trial running after its end is not asked again and again', async () => {
  const { asked } = await openWhileRunning(() => RUNNING);
  const before = asked();
  await act(() => vi.advanceTimersByTimeAsync(TRIAL_MS + HOUR_MS));
  expect(asked()).toBe(before + 1);
});

test('somebody who comes back to the window sees at once that the trial has ended', async () => {
  let state = RUNNING;
  const { asked } = await openWhileRunning(() => state);
  const before = asked();
  state = READ_ONLY;
  act(() => {
    focusManager.setFocused(false);
    focusManager.setFocused(true);
  });
  expect(await screen.findByText(ENDED_TEXT)).toBeInTheDocument();
  expect(asked()).toBe(before + 1);
});

test('while the trial runs a quiet notice stands above every page and leads to the trial', async () => {
  const { user } = await openApp('/profile', new FakeApi({
    'GET /me': account(), [STATE]: RUNNING,
    'GET /profile': { displayName: 'Ada Yılmaz', email: 'ada@north.test', locale: null, timeZone: null, version: 1 },
  }));
  expect(await screen.findByText(RUNS_TEXT)).toBeInTheDocument();
  await user.click(screen.getByRole('link', { name: 'About the trial' }));
  await heading('Free trial');
});

test('only somebody who administers the trial finds it in the menu', async () => {
  const first = await openApp('/menu', trial(forAdministrator(RUNNING)));
  expect((await screen.findAllByRole('link', { name: 'Free trial' })).length).toBeGreaterThan(0);
  first.unmount();
  await openApp('/menu', new FakeApi({ 'GET /me': account(), [STATE]: RUNNING }));
  expect(await screen.findByText(RUNS_TEXT)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Free trial', hidden: true })).not.toBeInTheDocument();
});

test('a trial that ends while somebody writes refuses the change with its reason, and the text stays', async () => {
  const one = `${ROOT}/work-orders/${JOB.id}`;
  const empty = { items: [], total: 0 };
  let hasEnded = false;
  const server = new FakeApi({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    // The page was open since before the trial, so that the notice is new and not only another one.
    [STATE]: () => (hasEnded ? READ_ONLY : AVAILABLE),
    [`GET ${one}`]: () => JOB,
    [`GET ${one}/history`]: empty,
    [`GET ${one}/time-entries`]: empty,
    [`GET ${one}/files`]: empty,
    ...sideRoutes(one),
    [`GET ${one}/mention-candidates`]: empty,
    [`POST ${one}/comments`]: () => {
      hasEnded = true;
      return problem(403, 'trial.ended');
    },
  });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  await user.click(await button('Write a comment'));
  const dialog = within(await screen.findByRole('dialog', { name: 'Write a comment' }));
  await user.type(dialog.getByRole('textbox', { name: /^Comment/ }), 'The valve is closed.');
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await expectAlert(ENDED_TEXT);
  // The notice appears above the page. The dialog must live on with its text.
  await waitFor(() => expect(notice()).toBeInTheDocument());
  expect(screen.getByRole('dialog', { name: 'Write a comment' })).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Comment/ })).toHaveValue('The valve is closed.');
});

test('after a read-only end the access of a person can still be closed', async () => {
  const route = `POST ${ROOT}/members/${BORA.id}/deactivate`;
  const server = trial(forAdministrator(READ_ONLY), {
    'GET /me': administrator({ permissions: WHOLE_ORGANIZATION }),
    [`GET ${ROOT}/locations/tree`]: () => TREE,
    [`GET ${ROOT}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    [route]: () => ({ ...BORA, isActive: false }),
  });
  const { user } = await openApp('/admin/members', server);
  expect(await screen.findByText(ENDED_TEXT)).toBeInTheDocument();
  await user.click((await rowOf('Bora Kaya')).getByRole('button', { name: 'Close access: Bora Kaya' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Close access' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: BORA.version }]));
});
