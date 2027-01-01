// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { EVENTS, LOST_START, onMachines, STOPPED } from '../../../test/machines';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const PAGE = '/machine-events';
const REVIEW = `POST ${EVENTS}/${LOST_START.id}/review`;
const PLANNER: Permission[] = ['ViewAssets', 'ManageWorkOrders'];
/** The site is not in the time zone of the person. */
const FAR_AWAY = TREE.map((item) => (item.id === SITE.id ? { ...item, timeZone: 'America/New_York' } : item));

function serverFor(permissions: Permission[] = PLANNER, more: Record<string, Handler | Reply> = {}) {
  return onMachines(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  })).on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

async function openReview(app: App) {
  await app.user.click((await rowOf('X-9')).getByRole('button', { name: /^Mark as checked: X-9/ }));
  return within(await screen.findByRole('dialog', { name: 'Mark as checked' }));
}

test('a message tells its code, its asset, start or end and both times as the clocks of the site show them', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET /orgs/${NORTH.id}/locations/tree`]: () => FAR_AWAY }));
  const stopped = await rowOf('F-12');
  expect(stopped.getByText('Motor overload')).toBeInTheDocument();
  expect(stopped.getByRole('link', { name: 'Booster pump' })).toHaveAttribute('href', `/assets/${STOPPED.asset.id}`);
  expect(stopped.getByText('Start')).toBeInTheDocument();
  expect(stopped.getByText('Downtime')).toBeInTheDocument();
  expect(stopped.getByText(/1:00/)).toBeInTheDocument();
  expect(stopped.getByText(/1:02/)).toBeInTheDocument();
  expect(stopped.getByText('Nothing to do')).toBeInTheDocument();
  expect(screen.getByText('All times are the times of the clocks at the site of the asset.')).toBeInTheDocument();
});

test('a message that was checked names the person and the note, and has no button', async () => {
  await openApp(PAGE, serverFor());
  const checked = await rowOf('W-3');
  expect(checked.getByText('The network was down')).toBeInTheDocument();
  expect(checked.getByText(/^Checked by Bora Kaya/)).toBeInTheDocument();
  expect(checked.queryByRole('button')).not.toBeInTheDocument();
});

test.each([
  ['OutOfOrder', /older than one that was there already/, /Compare the times\./],
  ['EndWithoutStart', /there was no open alarm for it/, /record the downtime by hand/],
  ['EndBeforeStart', /The end lies before the start/, /Check the clock of the machine\./],
  ['Overlap', /inside a downtime that is over already/, /Find out whether the machine still stands still\./],
  ['AssetOutOfUse', /No downtime and no work was opened\./, /connect it to the right asset/],
  ['HeldByPerson', /a person recorded or corrected the downtime/, /end the downtime by hand/],
] as const)('%s stands in words with what to do next', async (review, reason, next) => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET ${EVENTS}`]: () => ({ items: [{ ...LOST_START, review }], total: 1 }) }));
  const row = await rowOf('X-9');
  expect(row.getByText('Needs a look')).toBeInTheDocument();
  expect(row.getByText(reason)).toBeInTheDocument();
  expect(row.getByText(next)).toBeInTheDocument();
});

test('the filters stand in the address and in the question', async () => {
  const server = serverFor();
  const app = await openApp(PAGE, server);
  await rowOf('F-12');
  const field = screen.getByRole('combobox', { name: /^Check/ });
  await app.user.click(field);
  await app.user.click(await listOf(field).findByRole('option', { name: 'Needs a look', hidden: true }));
  await waitFor(() => expect(app.address()).toBe(`${PAGE}?review=open`));
  await waitFor(() => expect(screen.queryByText('F-12')).not.toBeInTheDocument());
  expect(server.asked(`GET ${EVENTS}`).at(-1)).toContain('needsReview=true');
  const site = screen.getByRole('button', { name: /^Site/ });
  await app.user.click(site);
  await app.user.click(await listOf(site).findByRole('option', { name: OTHER_SITE.name, hidden: true }));
  await waitFor(() => expect(server.asked(`GET ${EVENTS}`).at(-1)).toContain(`facilityId=${OTHER_SITE.id}`));
});

test('the times name their zone when the clocks of the sites cannot be read', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET /orgs/${NORTH.id}/locations/tree`]: () => problem(403, 'auth.forbidden') }));
  expect(await screen.findByText(/^The clocks of the site count: /)).toBeInTheDocument();
  await expectAlert('You are not allowed to do this.');
});

test('a list without messages says so', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET ${EVENTS}`]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No messages found' })).toBeInTheDocument();
});

test('a message is checked with a note, and leaves the list of those that need a look', async () => {
  let items = [LOST_START];
  const server = serverFor(PLANNER, {
    [`GET ${EVENTS}`]: () => ({ items, total: items.length }),
    [REVIEW]: () => {
      items = [];
      return undefined;
    },
  });
  const app = await openApp(`${PAGE}?review=open`, server);
  const dialog = await openReview(app);
  expect(dialog.getByText(/It changes neither the alarm nor the downtime\./)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Mark as checked' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Note/ })).toBeInvalid());
  expect(server.sent(REVIEW)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'It ran the whole time');
  await app.user.click(dialog.getByRole('button', { name: 'Mark as checked' }));
  await waitFor(() => expect(server.sent(REVIEW)).toEqual([{ version: 2, note: 'It ran the whole time' }]));
  expect(await screen.findByRole('heading', { name: 'No messages found' })).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Machine messages' })).toHaveFocus());
});

test('when somebody else was first, the dialog says so and offers the current list', async () => {
  const server = serverFor(PLANNER, { [REVIEW]: () => problem(409, 'machine_event.nothing_to_review') });
  const app = await openApp(PAGE, server);
  const dialog = await openReview(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Note/ }), 'It ran the whole time');
  await app.user.click(dialog.getByRole('button', { name: 'Mark as checked' }));
  await expectAlert('Nobody has to look at this message, or somebody did already.');
  const asked = server.asked(`GET ${EVENTS}`).length;
  await app.user.click(dialog.getByRole('button', { name: 'Load the current version' }));
  await app.user.click(within(await screen.findByRole('alertdialog', { name: 'Load the current version?' })).getByRole('button', { name: 'Close and load' }));
  await waitFor(() => expect(server.asked(`GET ${EVENTS}`).length).toBeGreaterThan(asked));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Mark as checked' })).not.toBeInTheDocument());
});

test('a person who only sees assets reads the reason and has no button', async () => {
  await openApp(PAGE, serverFor(['ViewAssets']));
  const row = await rowOf('X-9');
  expect(row.getByText('Needs a look')).toBeInTheDocument();
  expect(row.queryByRole('button')).not.toBeInTheDocument();
});

test('a person who may not see assets does not get the page', async () => {
  const server = serverFor(['ViewWorkOrders']);
  await openApp(PAGE, server);
  await expectAlert('You are not allowed to do this.');
  expect(server.asked(`GET ${EVENTS}`)).toEqual([]);
});
