// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import {
  ABSENCE, ALL_CONFLICTS, AWAY_IN_REQUEST, AWAY_IN_SHIFT, CAN_AT_WORK, CONFLICTS, NIGHT_SHIFT, onWorkforce, OUTSIDE_ABSENCE, PEOPLE, SHIFTS, SHORT_PROOF,
  THERE_IN_LEAVE,
} from '../../../test/workforce';
import type { Permission } from '../../api/session';

const PAGE = '/outside-people/conflicts';
const TITLE = 'Contradictions from outside systems';
const LIST = `GET ${CONFLICTS}`;
const DECIDE = `POST ${CONFLICTS}/${THERE_IN_LEAVE.id}/decide`;
const ACCEPT = new RegExp(`^Accept for ${THERE_IN_LEAVE.name}: There from`);
const REFUSE = new RegExp(`^Refuse for ${THERE_IN_LEAVE.name}: There from`);

const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const planner = (more: Record<string, Handler | Reply> = {}) => onWorkforce(new FakeApi({
  'GET /me': may('ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

const openPage = async (api: FakeApi, path = PAGE) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: TITLE });
  return app;
};

/** The row with this reason. One person can stand in several rows. */
const rowWith = async (reason: string | RegExp) => {
  const text = await screen.findByText(reason);
  return within(screen.getAllByRole('row').find((row) => row.contains(text)) ?? text);
};
const list = (...items: typeof ALL_CONFLICTS) => () => ({ items, total: items.length });

test('both periods stand beside each other on the clock of the site', async () => {
  await openPage(planner());
  const row = await rowWith(/^There by the outside system, but away here\./);
  expect(row.getByText(THERE_IN_LEAVE.name)).toBeInTheDocument();
  expect(row.getByText('There from Jan 22, 2027, 8:00 AM to Jan 22, 2027, 12:00 PM')).toBeInTheDocument();
  expect(await row.findByText('Away from Jan 22, 2027, 8:00 AM to Jan 22, 2027, 5:00 PM')).toBeInTheDocument();
});

test('an absence outside stands beside the shift, and one beside the days of a request', async () => {
  await openPage(planner());
  const shift = await rowWith('Away there, but has a shift here');
  expect(shift.getByText('Away from Jan 20, 2027, 9:00 PM to Jan 21, 2027, 7:00 AM')).toBeInTheDocument();
  expect(await shift.findByText(/^Night: 22:00 to 06:00, /)).toBeInTheDocument();
  const request = await rowWith('A request for leave waits for a decision in this time');
  expect(await request.findByText('Jan 20, 2027 to Jan 22, 2027')).toBeInTheDocument();
  expect(request.getByRole('link', { name: 'Show the requests for leave' })).toHaveAttribute('href', `/workforce?tab=leave&site=${SITE.id}`);
});

test('a proof from outside stands beside our own proof of the same skill', async () => {
  await openPage(planner({ [LIST]: list(SHORT_PROOF) }));
  const row = await rowWith('The proof there counts for other days than the one here');
  expect(row.getByText('Electrical work: Jan 15, 2026 to Dec 31, 2026')).toBeInTheDocument();
  expect(await row.findByText('Jan 15, 2026 to Jan 31, 2027')).toBeInTheDocument();
  expect(row.queryByText('Jan 1, 2020 to Dec 31, 2020')).toBeNull();
});

test('a proof that was taken back and one without an end are named as such', async () => {
  const endless = { ...SHORT_PROOF, id: '0199b3a0-0000-7000-8000-00000000fa05', validUntil: null };
  await openPage(planner({ [LIST]: list({ ...SHORT_PROOF, isWithdrawn: true }, endless) }));
  expect(await screen.findByText('Electrical work: the proof was taken back')).toBeInTheDocument();
  expect(screen.getByText('Electrical work: from Jan 15, 2026, without an end')).toBeInTheDocument();
});

test('an absence that came from outside is not shown as our own plan', async () => {
  const person = { ...CAN_AT_WORK, absences: [{ ...OUTSIDE_ABSENCE, startsAt: ABSENCE.startsAt, endsAt: ABSENCE.endsAt }] };
  await openPage(planner({ [LIST]: list(THERE_IN_LEAVE), [`GET ${PEOPLE}`]: () => ({ items: [person], total: 1 }) }));
  expect(await screen.findByText(/^Nothing of it stands in this site now\./)).toBeInTheDocument();
});

test('a shift of another site is not shown, and the page says so', async () => {
  await openPage(planner({ [LIST]: list(AWAY_IN_SHIFT), [`GET ${SHIFTS}`]: () => ({ items: [{ ...NIGHT_SHIFT, members: [] }], total: 1 }) }));
  expect(await screen.findByText(/^Nothing of it stands in this site now\./)).toBeInTheDocument();
});

test('only what is open is asked for at first, and the filters stand in the address', async () => {
  const api = planner();
  const { user, address } = await openPage(api);
  await waitFor(() => expect(api.asked(LIST)).toEqual([`facilityId=${SITE.id}&review=Open&page=1&pageSize=25`]));
  await user.click(await screen.findByRole('combobox', { name: /^State/ }));
  await user.click(await screen.findByRole('option', { name: 'Refused', hidden: true }));
  await waitFor(() => expect(api.asked(LIST).at(-1)).toBe(`facilityId=${SITE.id}&review=Ignored&page=1&pageSize=25`));
  expect(address()).toBe(`${PAGE}?review=Ignored`);
});

test('the site of the address is asked for', async () => {
  const api = planner();
  await openPage(api, `${PAGE}?site=${OTHER_SITE.id}`);
  await waitFor(() => expect(api.asked(LIST)).toEqual([`facilityId=${OTHER_SITE.id}&review=Open&page=1&pageSize=25`]));
});

test.each([
  ['accepted', ACCEPT, true, `The entry about ${THERE_IN_LEAVE.name} counts from now on.`],
  ['refused', REFUSE, false, `The entry about ${THERE_IN_LEAVE.name} does not count. Your plan stays.`],
])('an entry is %s with the version that was seen, and it leaves the open list', async (_, button, isAccepted, done) => {
  let items = [THERE_IN_LEAVE, AWAY_IN_SHIFT];
  let letGo = () => {};
  // The page moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const api = planner({
    [LIST]: () => ({ items, total: items.length }),
    [DECIDE]: async () => {
      await gate;
      items = [AWAY_IN_SHIFT];
      return { ...THERE_IN_LEAVE, review: isAccepted ? 'Accepted' : 'Ignored' };
    },
  });
  const { user } = await openPage(api);
  const decide = await screen.findByRole('button', { name: button });
  await user.click(decide);
  await waitFor(() => expect(decide).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await screen.findByText(done)).toBeInTheDocument();
  expect(api.sent(DECIDE)).toEqual([{ version: THERE_IN_LEAVE.version, isAccepted }]);
  await waitFor(() => expect(screen.queryByRole('button', { name: button })).toBeNull());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: TITLE })).toHaveFocus());
});

test('a decided entry says when, and offers only the other decision', async () => {
  const decided = { ...THERE_IN_LEAVE, review: 'Accepted' as const, decidedAt: '2027-01-19T09:00:00Z' };
  await openPage(planner({ [LIST]: list(decided) }), `${PAGE}?review=Accepted`);
  const row = await rowWith(/^There by the outside system, but away here\./);
  expect(row.getByText('Accepted')).toBeInTheDocument();
  expect(row.getByText('Jan 19, 2027, 12:00 PM')).toBeInTheDocument();
  expect(row.getByRole('button', { name: REFUSE })).toBeInTheDocument();
  expect(row.queryByRole('button', { name: ACCEPT })).toBeNull();
});

test('nobody decides about an entry of their own, and the page leads to the own leave', async () => {
  const { user } = await openPage(planner({ [DECIDE]: () => problem(409, 'schedule.own_leave') }));
  await user.click(await screen.findByRole('button', { name: ACCEPT }));
  await expectAlert('Another planner has to decide about your own leave.');
  expect(screen.getByRole('link', { name: 'My leave and qualifications' })).toHaveAttribute('href', '/workforce?tab=own');
  expect(screen.getByRole('button', { name: ACCEPT })).toBeInTheDocument();
});

test('an entry that changed meanwhile is read again', async () => {
  const api = planner({ [DECIDE]: () => problem(409, 'version.conflict') });
  const { user } = await openPage(api);
  const button = await screen.findByRole('button', { name: ACCEPT });
  const before = api.asked(LIST).length;
  await user.click(button);
  await waitFor(() => expect(api.asked(LIST).length).toBeGreaterThan(before));
  expect(screen.queryByText(/counts from now on\.$/)).toBeNull();
});

test('without a contradiction the page says so', async () => {
  await openPage(planner({ [LIST]: list() }));
  expect(await screen.findByRole('heading', { name: 'No contradiction waits for a decision.' })).toBeInTheDocument();
});

test('a list that cannot be read shows the refusal of the server', async () => {
  await openPage(planner({ [LIST]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('table')).toBeNull();
});

test('whoever plans no site sees that, and nothing is asked for', async () => {
  const api = planner({ 'GET /me': may('ViewLocations', 'ViewWorkOrders') });
  await openPage(api);
  expect(await screen.findByRole('heading', { name: 'You plan the work of no site.' })).toBeInTheDocument();
  expect(api.asked(LIST)).toEqual([]);
});

test('the workforce leads a planner here', async () => {
  await openApp('/workforce?tab=leave', planner());
  expect(await screen.findByRole('link', { name: TITLE })).toHaveAttribute('href', PAGE);
});

test('the workforce shows no way here to somebody who plans nothing', async () => {
  await openApp('/workforce', planner({ 'GET /me': may('ViewWorkOrders') }));
  await screen.findByRole('heading', { level: 1, name: 'Workforce' });
  expect(screen.queryByRole('link', { name: TITLE })).toBeNull();
});

test('no reason of an absence and no number of the outside system is shown', async () => {
  await openPage(planner({ [LIST]: list(AWAY_IN_REQUEST) }));
  const row = await rowWith('A request for leave waits for a decision in this time');
  expect(row.queryByText(/reason/i)).toBeNull();
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Person', 'Outside system', 'Your plan', 'Decision']);
});
