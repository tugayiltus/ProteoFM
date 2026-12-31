// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { ACTIVE_PLAN, DRAFT_PLAN, onMaintenance, PLANS } from '../../../test/maintenance';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { ACCEPTED, PROPOSALS, PROPOSED, REJECTED, riskAnswers, WARM } from '../../../test/risks';
import type { Permission } from '../../api/session';

const READER: Permission[] = ['ViewAssets', 'ViewLocations'];
const PLANNER: Permission[] = [...READER, 'ManageWorkOrders'];
const OPEN_PAGE = `/reliability/intervals/${PROPOSED.id}`;
const LIST = `GET ${PROPOSALS}`;
const ONE = `GET ${PROPOSALS}/${PROPOSED.id}`;
const ACCEPT = `POST ${PROPOSALS}/${PROPOSED.id}/accept`;
const REJECT = `POST ${PROPOSALS}/${PROPOSED.id}/reject`;
const PLAN = `GET ${PLANS}/${ACTIVE_PLAN.id}`;

function intervals(more: Record<string, Handler | Reply> = {}, permissions = PLANNER) {
  return onMaintenance(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
    ...riskAnswers(),
  })).on(more);
}

const comparison = () => screen.findByRole('table', { name: 'Present and proposed plan' });

/** The cells beside a name of the comparison: the present plan, then the proposed one. */
async function sidesOf(name: string) {
  const row = within(await comparison()).getByText(name).closest('tr');
  return within(row as HTMLElement).getAllByRole('cell').slice(1).map((cell) => cell.textContent);
}

test('the list shows the present interval beside the proposed one, and its filters stand in the address', async () => {
  const server = intervals();
  const { user } = await openApp(`/reliability/intervals?asset=${BOOSTER.id}&plan=${ACTIVE_PLAN.id}&state=Open`, server);

  expect(await screen.findByRole('heading', { level: 1, name: 'Interval proposals' })).toBeVisible();
  expect(await screen.findAllByText('1 week, proposed: 2 weeks')).toHaveLength(2);
  const query = new URLSearchParams(server.asked(LIST).at(-1));
  expect([query.get('assetId'), query.get('planId'), query.get('state')]).toEqual([BOOSTER.id, ACTIVE_PLAN.id, 'Open']);

  await user.click(screen.getByRole('button', { name: 'Show all plans' }));
  await waitFor(() => expect(new URLSearchParams(server.asked(LIST).at(-1)).has('planId')).toBe(false));
});

test('a list without a match says so', async () => {
  await openApp('/reliability/intervals', intervals({ [LIST]: () => ({ items: [], total: 0 }) }));

  expect(await screen.findByText('No proposal matches.')).toBeVisible();
});

test('interval, work, downtime and cost stand side by side', async () => {
  await openApp(OPEN_PAGE, intervals());

  expect(await screen.findByRole('heading', { level: 1, name: 'Other interval: Booster pump' })).toBeVisible();
  expect(await sidesOf('Interval')).toEqual(['1 week', '2 weeks']);
  expect(await sidesOf('Work')).toEqual(['78 hr', '39 hr']);
  expect(await sidesOf('Downtime')).toEqual(['24 hr', '48 hr']);
  expect(await sidesOf('Cost')).toEqual([expect.stringContaining('1,200'), expect.stringContaining('950.50')]);
  expect(await screen.findByRole('link', { name: 'Check the pump' })).toHaveAttribute('href', `/maintenance/plans/${ACTIVE_PLAN.id}`);
  expect(screen.queryByText(/leaves them out|left out/)).toBeNull();
});

test('costs that the person may not see are named, not shown as nothing', async () => {
  await openApp(OPEN_PAGE, intervals({ [ONE]: () => ({ ...PROPOSED, costs: null, isWithoutLabour: true }) }));

  expect(await screen.findByText('You may not see costs here, so the comparison leaves them out.')).toBeVisible();
  expect(within(await comparison()).queryByText('Cost')).toBeNull();
  expect(screen.queryByText(/^Labour is left out/)).toBeNull();
});

test('costs without labour say so', async () => {
  await openApp(OPEN_PAGE, intervals({ [ONE]: () => ({ ...PROPOSED, isWithoutLabour: true }) }));

  expect(await screen.findByText('Labour is left out of the costs, because you may not see its rate.')).toBeVisible();
});

test('accepting says what changes, sends the reason once and leads to the title', async () => {
  let present = PROPOSED;
  const server = intervals({
    [ONE]: () => present,
    [ACCEPT]: () => {
      present = ACCEPTED;
      return present;
    },
  });
  const { user } = await openApp(OPEN_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Accept' }));

  const dialog = within(await screen.findByRole('dialog', { name: 'Accept the proposal' }));
  expect(dialog.getByText(/^The interval of the plan changes from 1 week to 2 weeks\./)).toBeVisible();
  expect(dialog.getByText('Nothing in the plan has changed yet.')).toBeVisible();
  expect(server.sent(ACCEPT)).toEqual([]);
  const plansRead = server.asked(PLAN).length;

  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The weekly check finds nothing');
  await user.click(dialog.getByRole('button', { name: 'Accept' }));
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
  expect(server.sent(ACCEPT)).toEqual([{ version: PROPOSED.version, reason: 'The weekly check finds nothing' }]);
  expect(await screen.findByText('Accepted')).toBeVisible();
  expect(screen.getByText('The weekly check finds nothing')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Accept' })).toBeNull();
  await waitFor(() => expect(server.asked(PLAN).length).toBeGreaterThan(plansRead));
});

test('a rejection needs a reason, is kept, and never touches the plan', async () => {
  let present = PROPOSED;
  const server = intervals({
    [ONE]: () => present,
    [REJECT]: () => {
      present = { ...REJECTED, id: PROPOSED.id };
      return present;
    },
  });
  const { user } = await openApp(OPEN_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Reject' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Reject the proposal' }));
  expect(dialog.getByText(/^The plan stays as it is\./)).toBeVisible();
  await user.click(dialog.getByRole('button', { name: 'Reject' }));
  expect(server.sent(REJECT)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'A new pump is ordered');
  await user.click(dialog.getByRole('button', { name: 'Reject' }));
  expect(await screen.findByText('Rejected')).toBeVisible();
  expect(screen.getByText('A new pump is ordered')).toBeVisible();
  expect(server.sent(REJECT)).toEqual([{ version: PROPOSED.version, reason: 'A new pump is ordered' }]);
  expect(server.calls.filter(({ route }) => !route.startsWith('GET ') && route.includes('/maintenance'))).toEqual([]);
});

test('a waiting draft leaves only the rejection and says what to do first', async () => {
  await openApp(OPEN_PAGE, intervals({ [PLAN]: () => ({ ...ACTIVE_PLAN, version: 5, draft: DRAFT_PLAN.draft }) }));

  expect(await screen.findByText(/^The plan has a draft that waits.*Publish the draft first\. Then reject this proposal/)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Accept' })).toBeNull();
  expect(screen.getByRole('button', { name: 'Reject' })).toBeVisible();
});

test('a plan that changed since then leaves only the rejection', async () => {
  await openApp(OPEN_PAGE, intervals({ [PLAN]: () => ({ ...ACTIVE_PLAN, version: 6 }) }));

  expect(await screen.findByText(/^The plan has changed since this proposal was made/)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Accept' })).toBeNull();
});

test.each([
  ['maintenance.wrong_state', /^The plan has a draft that waits/],
  ['version.conflict', /^The plan has changed since this proposal was made/],
])('a refusal with %s says the next step and keeps the reason', async (code, next) => {
  const server = intervals({ [ACCEPT]: () => problem(409, code) });
  const { user } = await openApp(OPEN_PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Accept' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Accept the proposal' }));
  const reason = dialog.getByRole('textbox', { name: /^Reason/ });
  await user.type(reason, 'Fewer visits');
  await user.click(dialog.getByRole('button', { name: 'Accept' }));

  expect(await dialog.findByText(next)).toBeVisible();
  expect(reason).toHaveValue('Fewer visits');
});

test('a decided proposal has no buttons and names who decided', async () => {
  await openApp(`/reliability/intervals/${REJECTED.id}`, intervals());

  expect(await screen.findByText('a former member')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Reject' })).toBeNull();
});

test('a plan gets a proposal, and the page leads to it', async () => {
  const server = intervals({ [`POST ${PROPOSALS}`]: () => PROPOSED });
  const { user } = await openApp(`/maintenance/plans/${ACTIVE_PLAN.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Propose another interval' }));

  expect(await screen.findByRole('heading', { level: 1, name: 'Other interval: Booster pump' })).toBeVisible();
  expect(server.sent(`POST ${PROPOSALS}`)).toEqual([{ planId: ACTIVE_PLAN.id }]);
});

test('a plan with an open proposal leads to that proposal', async () => {
  const server = intervals({ [`POST ${PROPOSALS}`]: () => problem(409, 'interval_proposal.already_open') });
  const { user } = await openApp(`/maintenance/plans/${ACTIVE_PLAN.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Propose another interval' }));

  await expectAlert('This plan has an open proposal. Decide about it first.');
  expect(screen.getByRole('link', { name: 'See the open proposal' }))
    .toHaveAttribute('href', `/reliability/intervals?plan=${ACTIVE_PLAN.id}&state=Open`);
});

test('too few data say what a proposal needs', async () => {
  const server = intervals({ [`POST ${PROPOSALS}`]: () => problem(409, 'interval_proposal.insufficient_data') });
  const { user } = await openApp(`/maintenance/plans/${ACTIVE_PLAN.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Propose another interval' }));

  await expectAlert('It needs 180 days with the present interval and at least 3 unplanned downtimes in that time.');
});

test('a risk leads a planner to the proposals of its asset', async () => {
  await openApp(`/reliability/risks/${WARM.id}`, intervals());
  expect(await screen.findByRole('link', { name: 'Interval proposals for the asset' }))
    .toHaveAttribute('href', `/reliability/intervals?asset=${BOOSTER.id}`);
});

test('a person without the right finds no way to the proposals', async () => {
  await openApp(`/reliability/risks/${WARM.id}`, intervals({}, READER));

  expect(await screen.findByRole('heading', { level: 1, name: 'Unusual sensor values: Booster pump' })).toBeVisible();
  expect(screen.queryByRole('link', { name: /Interval proposals/ })).toBeNull();
});
