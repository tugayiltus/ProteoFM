// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { CHOSEN, LEAK_DRAFT, onSuggestion, PREVIEW, SUGGESTIONS } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { groupOf } from '../../../test/queries';
import { CAN, PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import { CAN_AT_WORK, ECE_AT_WORK, PEOPLE } from '../../../test/workforce';
import type { SuggestionItem } from './suggestions';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${SUGGESTIONS}/${LEAK_DRAFT.id}`;
const WORK = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/suggestions/${LEAK_DRAFT.id}`;
const APPROVE = `POST ${ONE}/approve`;
const REJECT = `POST ${ONE}/reject`;
const APPROVED: SuggestionItem = {
  ...CHOSEN, state: 'Approved', version: 6,
  decision: {
    isApproved: true, workOrder: { id: PUMP_CHECK.id, number: PUMP_CHECK.number }, isExistingWork: false, reason: null, changes: ['title'],
    decidedByName: 'Bora Kaya', decidedAt: '2026-12-30T10:00:00Z',
  },
};
const REJECTED: SuggestionItem = {
  ...CHOSEN, state: 'Rejected', version: 6,
  decision: {
    isApproved: false, workOrder: null, isExistingWork: false, reason: 'Already repaired.', changes: [], decidedByName: 'Bora Kaya',
    decidedAt: '2026-12-30T10:00:00Z',
  },
};

const planner = (suggestion: SuggestionItem = CHOSEN, more: Record<string, Handler | Reply> = {}) => onSuggestion(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }, { permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${PEOPLE}`]: () => ({ items: [CAN_AT_WORK, ECE_AT_WORK], total: 2 }),
  [`GET ${WORK}`]: () => PUMP_CHECK,
  [`GET ${WORK}/history`]: () => ({ items: [], total: 0 }),
  [`GET ${WORK}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${WORK}/files`]: () => ({ items: [], total: 0 }),
  ...sideRoutes(WORK),
}), suggestion).on({
  [`GET ${ONE}/preview`]: () => ({ ...PREVIEW, person: { id: CAN.id, name: CAN.name } }),
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;

/** Opens one of the two dialogs. The button waits for the clock of the site and for the proposal. */
async function decide(app: App, name: 'Approve and make the work' | 'Reject the suggestion') {
  const button = await screen.findByRole('button', { name });
  await waitFor(() => expect(button.getAttribute('aria-disabled')).not.toBe('true'));
  await app.user.click(button);
  return within(await screen.findByRole('dialog', { name }));
}

test('an approval assigns nobody unless a person is chosen, and leads to the work', async () => {
  const server = planner(CHOSEN, { [APPROVE]: () => APPROVED });
  const app = await openApp(PAGE, server);
  const dialog = await decide(app, 'Approve and make the work');
  expect(dialog.getByText('Nobody is assigned unless you choose a person here.')).toBeTruthy();
  expect(dialog.getByRole<HTMLInputElement>('radio', { name: /^Nobody yet/ }).checked).toBe(true);
  await app.user.click(dialog.getByRole('button', { name: 'Approve and make the work' }));
  await waitFor(() => expect(app.address()).toBe(`/work-orders/${PUMP_CHECK.id}`));
  expect(server.sent(APPROVE)).toEqual([{ version: 5 }]);
});

test('the proposed person and time are booked only when the planner takes them, and a taken time says what to do', async () => {
  const server = planner(CHOSEN, { [APPROVE]: problem(409, 'schedule.overlap') });
  const app = await openApp(PAGE, server);
  const dialog = await decide(app, 'Approve and make the work');
  await app.user.click(dialog.getByRole('radio', { name: /^A person at a fixed time/ }));
  expect(dialog.getByText('The person and the time are only proposed. Check them before you approve.')).toBeTruthy();
  await waitFor(() => expect(dialog.getByRole('button', { name: new RegExp(CAN.name) })).toBeTruthy());
  await app.user.click(dialog.getByRole('button', { name: 'Approve and make the work' }));
  expect(await dialog.findByText('The person already has other work at this time.')).toBeTruthy();
  expect(dialog.getByText('Choose another time or person, or approve without a person.')).toBeTruthy();
  expect(server.sent(APPROVE)).toEqual([{ version: 5, start: { membershipId: CAN.id, startsAt: PREVIEW.startsAt, minutes: 45 } }]);
});

test('a changed source, a decided suggestion and a missing picture say in words what to do next', async () => {
  for (const [status, code, words] of [
    [409, 'suggestion.source_changed', 'The source has changed or is gone. Make a new suggestion.'],
    [409, 'suggestion.decided', 'Somebody has already decided about this suggestion.'],
    [422, 'field_rule.live_picture_required', 'Take a picture with the camera first. A file from the gallery does not count.'],
  ] as const) {
    const app = await openApp(PAGE, planner(CHOSEN, { [APPROVE]: problem(status, code) }));
    const dialog = await decide(app, 'Approve and make the work');
    await app.user.click(dialog.getByRole('button', { name: 'Approve and make the work' }));
    expect(await dialog.findByText(words)).toBeTruthy();
    app.unmount();
  }
});

test('an open choice, a missing field or a changed source blocks the approval and says why, but not the rejection', async () => {
  for (const [more, words] of [
    [{ needsChoice: true }, 'More than one asset fits, or the match is uncertain. Choose the right one before you approve.'],
    [{ missing: ['workTypeId'] }, /^Fill in first: /],
    [{ source: { ...CHOSEN.source, isCurrent: false } }, /^This suggestion cannot be approved any more\./],
  ] as const) {
    const app = await openApp(PAGE, planner({ ...CHOSEN, ...more, missing: 'missing' in more ? [...more.missing] : [] }));
    const part = await groupOf('Your decision');
    expect(part.getByText(words)).toBeTruthy();
    expect(part.getByRole('button', { name: 'Approve and make the work' }).getAttribute('aria-disabled')).toBe('true');
    expect(part.getByRole('button', { name: 'Reject the suggestion' }).getAttribute('aria-disabled')).not.toBe('true');
    app.unmount();
  }
});

test('a rejection needs a reason, makes no work and moves the focus to the title', async () => {
  let current = CHOSEN;
  const server = planner(CHOSEN, {
    [`GET ${ONE}`]: () => current,
    [REJECT]: () => {
      current = REJECTED;
      return current;
    },
  });
  const app = await openApp(PAGE, server);
  const dialog = await decide(app, 'Reject the suggestion');
  expect(dialog.getByText('No work is made. The reason stays with the suggestion.')).toBeTruthy();
  await app.user.click(dialog.getByRole('button', { name: 'Reject the suggestion' }));
  expect(server.sent(REJECT)).toHaveLength(0);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Already repaired.');
  await app.user.click(dialog.getByRole('button', { name: 'Reject the suggestion' }));
  expect(await screen.findByText('Rejected. No work was made.')).toBeTruthy();
  expect(server.sent(REJECT)).toEqual([{ version: 5, reason: 'Already repaired.' }]);
  expect(screen.getByText('Already repaired.')).toBeTruthy();
  await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('heading', { level: 1 })));
});

test('an approved suggestion names its work and what a person changed', async () => {
  await openApp(PAGE, planner(APPROVED));
  const part = await groupOf('Decision');
  expect(part.getByRole('link', { name: `Open work order ${PUMP_CHECK.number}` }).getAttribute('href')).toBe(`/work-orders/${PUMP_CHECK.id}`);
  expect(part.getByText('Changed by a person')).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'Approve and make the work' })).toBeNull();
});
