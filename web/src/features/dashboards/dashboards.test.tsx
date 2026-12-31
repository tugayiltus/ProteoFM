// @vitest-environment jsdom
import { act, screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import {
  answerOf, cardRoute, CLOSED_CARD, COLUMN_CARD, DASHBOARDS, LINE_CARD, MORNING_VIEW, NUMBER_CARD, onDashboards, MY_NOTES, RING_CARD, NIGHT_VIEW, TABLE_CARD,
} from '../../../test/dashboards';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { CATALOGUE, COMPLETED_WORK, figure, LATE_WORK, onReportCatalogue, USED_PARTS } from '../../../test/reportCatalogue';

const reader = (...more: ('ViewLocations')[]) => account({
  permissions: (['ViewReports', ...more] as const).map((permission) => ({ permission, facilityIds: null })),
});
const dashboards = (more: Record<string, Handler | Reply> = {}) => onDashboards(onReportCatalogue(new FakeApi({
  'GET /me': reader('ViewLocations'), [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);
const page = (id: string, query = '') => `/dashboards/${id}${query}`;
const card = async (name: string) => within(await screen.findByRole('group', { name }));
const NAME = { number: 'Repairs in time', ring: 'Work of the sites', month: 'Work of each month', day: 'Work of each day' };

test('the list tells own dashboards from shared ones, and who may read them', async () => {
  const { user } = await openApp('/dashboards', dashboards());
  const table = await screen.findByRole('table', { name: 'Dashboards' });
  const texts = within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent));
  expect(texts).toEqual([
    [MORNING_VIEW.name, 'Everyone with the right “See work”', '6'], [NIGHT_VIEW.name, 'Shared by another person', '1'], [MY_NOTES.name, 'Only you', '0'],
  ]);
  await user.click(within(table).getByRole('link', { name: MORNING_VIEW.name }));
  expect(await screen.findByRole('heading', { level: 1, name: MORNING_VIEW.name })).toBeInTheDocument();
});

test('a number card shows its target, its tone and the period before in words', async () => {
  await openApp(page(MORNING_VIEW.id), dashboards());
  const one = await card(NAME.number);
  expect(await one.findByText('80%')).toBeInTheDocument();
  expect(one.getByText('8 against 10')).toBeInTheDocument();
  expect(one.getByText('75% in the period before. Now it is higher.')).toBeInTheDocument();
  expect(one.getByText('Target: at least 90%')).toBeInTheDocument();
  expect(one.getByText('Target missed')).toBeInTheDocument();
  expect(one.getByText('Attention')).toBeInTheDocument();
});

test('a limit is kept below its target', async () => {
  const limited = { ...NUMBER_CARD, isTargetLimit: true };
  const dashboard = { ...MORNING_VIEW, cards: [{ card: limited, reportName: 'Repaired on time', obstacle: null }] };
  await openApp(page(MORNING_VIEW.id), dashboards({ [`GET ${DASHBOARDS}/${MORNING_VIEW.id}`]: () => dashboard }));
  const one = await card(NAME.number);
  expect(await one.findByText('Target: at most 90%')).toBeInTheDocument();
  expect(one.getByText('Target met')).toBeInTheDocument();
});

test('a card without anything to measure reads no data, and neither misses nor meets its target', async () => {
  const answer = answerOf(NUMBER_CARD);
  const totals = [figure(null, { numerator: 0, denominator: 0, rows: 0 })];
  await openApp(page(MORNING_VIEW.id), dashboards({ [cardRoute(MORNING_VIEW, NUMBER_CARD)]: () => ({ ...answer, result: { ...answer.result, totals } }) }));
  const one = await card(NAME.number);
  expect(await one.findByText('No data')).toBeInTheDocument();
  expect(one.queryByText(/^Target (met|missed)$/)).not.toBeInTheDocument();
  expect(one.queryByText(/^0%/)).not.toBeInTheDocument();
});

test('a table card shows its groups', async () => {
  await openApp(page(MORNING_VIEW.id), dashboards());
  const table = await (await card(LATE_WORK.name)).findByRole('table', { name: `${LATE_WORK.name}, By Site` });
  expect(within(table).getByText(SITE.name)).toBeInTheDocument();
  expect(within(table).getByText('9')).toBeInTheDocument();
});

test('a ring names each part with its value and its share', async () => {
  await openApp(page(MORNING_VIEW.id), dashboards());
  const one = await card(NAME.ring);
  expect(await one.findByRole('img', { name: /By Site: a drawing of 2 values/ })).toBeInTheDocument();
  expect(one.getByText(`${SITE.name}: 9, 75%`, { selector: 'span' })).toBeInTheDocument();
  expect(one.getByText(`${OTHER_SITE.name}: 3, 25%`, { selector: 'span' })).toBeInTheDocument();
});

test.each([[NAME.ring, SITE.name, '9'], [NAME.month, 'January 2027', '5'], [NAME.day, 'Jan 3, 2027', '4']])('the drawing of "%s" has a table with the same numbers', async (name, label, value) => {
  const { user } = await openApp(page(MORNING_VIEW.id), dashboards());
  const one = await card(name);
  await user.click(await one.findByRole('button', { name: 'Show the numbers as a table' }));
  const row = within(one.getByRole('table')).getByRole('row', { name: new RegExp(label) });
  expect(within(row).getByText(value)).toBeInTheDocument();
});

test('a card opens its report with the filter that it used', async () => {
  const server = dashboards();
  await openApp(page(MORNING_VIEW.id, `?site=${SITE.id}`), server);
  const link = await (await card(NAME.month)).findByRole('link', { name: NAME.month });
  expect(link).toHaveAttribute('href', `/reports/${COMPLETED_WORK.id}?from=2026-12-06&to=2027-01-04&site=${SITE.id}&dimension=Month`);
  expect(new URLSearchParams(server.asked(cardRoute(MORNING_VIEW, COLUMN_CARD)).at(-1)).get('facilityId')).toBe(SITE.id);
});

test('the days of the dashboard reach only the cards that take days', async () => {
  const server = dashboards();
  await openApp(page(MORNING_VIEW.id, '?from=2027-01-01&to=2027-01-04'), server);
  await waitFor(() => expect(server.asked(cardRoute(MORNING_VIEW, TABLE_CARD))).not.toEqual([]));
  await waitFor(() => expect(server.asked(cardRoute(MORNING_VIEW, LINE_CARD))).not.toEqual([]));
  expect(new URLSearchParams(server.asked(cardRoute(MORNING_VIEW, TABLE_CARD)).at(-1)).has('from')).toBe(false);
  expect(new URLSearchParams(server.asked(cardRoute(MORNING_VIEW, LINE_CARD)).at(-1)).get('from')).toBe('2027-01-01');
});

test('a card of a closed report says why and asks for nothing', async () => {
  const server = dashboards();
  await openApp(page(MORNING_VIEW.id), server);
  expect(await (await card(USED_PARTS.name)).findByText('You do not have the rights for the records of this report.')).toBeInTheDocument();
  expect(server.asked(cardRoute(MORNING_VIEW, CLOSED_CARD))).toEqual([]);
});

/** What the browser tells when somebody comes back to the page. Everything on it is read again. */
const comeBack = () => act(() => {
  window.dispatchEvent(new Event('visibilitychange'));
});
const LOST = 'You cannot see this card any more. Your rights or the dashboard have changed.';

test('a lost right takes the figures from the page and from the memory', async () => {
  let answer: () => Reply | Promise<Reply> = () => answerOf(TABLE_CARD);
  const { router } = await openApp(page(NIGHT_VIEW.id), dashboards({ [cardRoute(NIGHT_VIEW, TABLE_CARD)]: () => answer() }));
  await (await card(LATE_WORK.name)).findByText('12');
  answer = () => problem(403, 'permission.denied');
  comeBack();
  expect(await screen.findByText(LOST)).toBeInTheDocument();
  expect(screen.queryByText('12')).not.toBeInTheDocument();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
  // Nothing is left that could be shown while the next answer is on its way.
  answer = () => new Promise<Reply>(() => undefined);
  await act(() => router.navigate('/dashboards'));
  await act(() => router.navigate(page(NIGHT_VIEW.id)));
  await card(LATE_WORK.name);
  expect(screen.queryByText('12')).not.toBeInTheDocument();
});

test('a dashboard that is not shared any more leaves nothing behind', async () => {
  let isShared = true;
  let answer: () => Reply | Promise<Reply> = () => answerOf(TABLE_CARD);
  const { router } = await openApp(page(NIGHT_VIEW.id), dashboards({
    [`GET ${DASHBOARDS}/${NIGHT_VIEW.id}`]: () => (isShared ? NIGHT_VIEW : problem(404, 'not_found')), [cardRoute(NIGHT_VIEW, TABLE_CARD)]: () => answer(),
  }));
  await (await card(LATE_WORK.name)).findByText('12');
  isShared = false;
  comeBack();
  await expectAlert('This item does not exist any more.');
  expect(screen.queryByRole('group', { name: LATE_WORK.name })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: NIGHT_VIEW.name })).not.toBeInTheDocument();
  isShared = true;
  answer = () => new Promise<Reply>(() => undefined);
  await act(() => router.navigate('/dashboards'));
  await act(() => router.navigate(page(NIGHT_VIEW.id)));
  await card(LATE_WORK.name);
  expect(screen.queryByText('12')).not.toBeInTheDocument();
});

test('a card reads again at its interval, and only while somebody looks', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    const server = dashboards();
    await openApp(page(MORNING_VIEW.id), server);
    const route = cardRoute(MORNING_VIEW, NUMBER_CARD);
    await (await card(NAME.number)).findByText('80%');
    const first = server.asked(route).length;
    const others = server.asked(cardRoute(MORNING_VIEW, RING_CARD)).length;
    await act(() => vi.advanceTimersByTimeAsync(5 * 60_000));
    expect(server.asked(route)).toHaveLength(first + 1);
    expect(server.asked(cardRoute(MORNING_VIEW, RING_CARD))).toHaveLength(others);
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    await act(() => vi.advanceTimersByTimeAsync(15 * 60_000));
    expect(server.asked(route)).toHaveLength(first + 1);
  } finally {
    vi.restoreAllMocks();
    vi.useRealTimers();
  }
});

test('the owner deletes a dashboard after a question', async () => {
  const remove = `DELETE ${DASHBOARDS}/${MORNING_VIEW.id}`;
  const { address, user } = await openApp(page(MORNING_VIEW.id), dashboards({ [remove]: () => new Response(null, { status: 204 }) }));
  await user.click(await screen.findByRole('button', { name: 'Delete dashboard' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete dashboard' }));
  await waitFor(() => expect(address()).toBe('/dashboards'));
});

test('a shared dashboard cannot be deleted by its readers', async () => {
  await openApp(page(NIGHT_VIEW.id), dashboards());
  await card(LATE_WORK.name);
  expect(screen.queryByRole('button', { name: 'Delete dashboard' })).not.toBeInTheDocument();
});

test('an unknown dashboard and a list without entries are explained', async () => {
  const missing = `GET ${DASHBOARDS}/${MORNING_VIEW.id}`;
  const first = await openApp(page(MORNING_VIEW.id), dashboards({ [missing]: () => problem(404, 'not_found') }));
  await expectAlert('This item does not exist any more.');
  first.unmount();
  await openApp('/dashboards', onDashboards(dashboards(), []));
  expect(await screen.findByRole('heading', { name: 'There is no dashboard yet.' })).toBeInTheDocument();
});

test('the menu leads to the dashboards only with the right to see reports', async () => {
  const first = await openApp('/reports', dashboards());
  expect((await screen.findAllByRole('link', { name: 'Dashboards' }))[0]).toHaveAttribute('href', '/dashboards');
  first.unmount();
  const server = new FakeApi({ 'GET /me': account({ permissions: [] }), [`GET ${CATALOGUE}`]: () => problem(403, 'permission.denied') });
  await openApp('/dashboards', server);
  expect(server.asked(`GET ${DASHBOARDS}`)).toEqual([]);
});
