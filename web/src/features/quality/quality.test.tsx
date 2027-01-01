// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { FAILED } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CAUSE, FORM, NEW_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';
import { HELD, holdDetails, HOLD_RULE, HOLDS, ISOLATED, NO_RULE, onQuality, REJECTED, RULE } from '../../../test/quality';
import { listOf, rowOf } from '../../../test/queries';
import type { QualityHoldItem } from './holds';

const RULE_PAGE = `/procedures/${PUMP_ROUND.id}/hold-rule`;
const CONFIRM = `POST ${HOLDS}/${HELD.id}/confirm-isolation`;
const DECIDE = `POST ${HOLDS}/${HELD.id}/decide`;

const server = (permission: 'ViewWorkOrders' | 'ManageCategories' = 'ViewWorkOrders') => onQuality(new FakeApi({
  'GET /me': account({ permissions: [{ permission, facilityIds: null }] }), ...procedureServer().routes,
}));

/** The page of the batch that waits. Each change gives the next state. */
function waiting(first: QualityHoldItem = HELD) {
  const state = { hold: first };
  const api = server().on({
    [`GET ${HOLDS}/${HELD.id}`]: () => holdDetails(state.hold),
    [CONFIRM]: () => {
      state.hold = { ...state.hold, isolation: ISOLATED.isolation, mayConfirmIsolation: false };
      return holdDetails(state.hold);
    },
    [DECIDE]: (body) => {
      const { outcome, reason } = body as { outcome: 'Released' | 'Rejected'; reason: string };
      state.hold = {
        ...state.hold, state: outcome, decision: { outcome, reason, decidedByName: 'Ece Arslan', decidedAt: '2027-01-04T12:00:00Z' },
        mayConfirmIsolation: false, mayDecide: false,
      };
      return holdDetails(state.hold);
    },
  });
  return api;
}

test('the list begins with the batches that wait and leads from the menu to the others', async () => {
  const api = server();
  const { user, address } = await openApp('/quality-holds', api);
  const held = await rowOf('L-2027-004');
  expect(held.getByRole('link', { name: 'L-2027-004' })).toHaveAttribute('href', `/quality-holds/${HELD.id}`);
  expect(held.getByText('Not confirmed yet')).toBeInTheDocument();
  expect((await rowOf('L-2027-005')).getByText('Cold store, shelf 9')).toBeInTheDocument();
  expect(screen.getByText(/ProteoFM blocks nothing in other systems\.$/)).toBeInTheDocument();
  expect(screen.getAllByRole('link', { name: 'Held batches' })[0]).toHaveAttribute('href', '/quality-holds');

  const status = screen.getByRole('combobox', { name: /^State/ });
  await user.click(status);
  await user.click(listOf(status).getByRole('option', { name: 'Rejected', hidden: true }));
  expect(await screen.findByRole('link', { name: 'Batch without a number' })).toBeInTheDocument();
  expect(address()).toContain('status=Rejected');
  expect(new URLSearchParams(api.asked(`GET ${HOLDS}`).at(-1)).get('state')).toBe('Rejected');
});

test('a held batch shows the work, the finding and the result, and says that nothing here decides about safety', async () => {
  await openApp(`/quality-holds/${HELD.id}`, server());
  await screen.findByRole('heading', { level: 1, name: 'Held batch: L-2027-004' });
  expect(await screen.findByText('This page shows what was recorded. It does not decide that a product is safe.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Result of the inspection' })).toHaveAttribute('href', `/inspections/${FAILED.id}/result`);
  expect(screen.getByRole('link', { name: 'The seal leaks' })).toBeInTheDocument();
  expect(screen.getByText('A person confirms where the batch stands apart. The end of the work confirms nothing.')).toBeInTheDocument();
});

test('a batch is released only after its isolation was confirmed, and with a reason', async () => {
  const api = waiting();
  const { user } = await openApp(`/quality-holds/${HELD.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Decide about the batch' }));
  const early = within(await screen.findByRole('dialog', { name: 'Decide about the batch' }));
  expect(early.getByRole('radio', { name: /^Release the batch/ })).toBeDisabled();
  expect(early.getByText('Confirm first that the batch stands apart.')).toBeInTheDocument();
  await user.click(early.getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  await user.click(screen.getByRole('button', { name: 'Confirm the isolation' }));
  const isolation = within(await screen.findByRole('dialog', { name: 'Confirm the isolation' }));
  await user.type(isolation.getByRole('textbox', { name: /^Where the batch stands/ }), ' Cold store, shelf 9 ');
  await user.click(isolation.getByRole('button', { name: 'Confirm' }));
  expect(await screen.findByText('Cold store, shelf 9')).toBeInTheDocument();
  expect(api.sent(CONFIRM)).toEqual([{ place: 'Cold store, shelf 9', note: null }]);
  // The confirmation is no decision.
  expect(screen.getByText('Waits for a decision')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Confirm the isolation' })).not.toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Decide about the batch' }));
  const decision = within(await screen.findByRole('dialog', { name: 'Decide about the batch' }));
  await user.click(decision.getByRole('button', { name: 'Save the decision' }));
  expect(api.sent(DECIDE)).toEqual([]);
  await user.click(decision.getByRole('radio', { name: /^Release the batch/ }));
  await user.type(decision.getByRole('textbox', { name: /^Reason/ }), 'The second sample is good.');
  await user.click(decision.getByRole('button', { name: 'Save the decision' }));
  expect(await screen.findByText('The second sample is good.')).toBeInTheDocument();
  expect(api.sent(DECIDE)).toEqual([{ outcome: 'Released', reason: 'The second sample is good.' }]);
  expect(screen.queryByRole('button', { name: 'Decide about the batch' })).not.toBeInTheDocument();
});

test('finished isolation work changes nothing on the hold', async () => {
  const work = HELD.isolationWork && { ...HELD.isolationWork, status: 'Closed' as const };
  await openApp(`/quality-holds/${HELD.id}`, waiting({ ...HELD, isolationWork: work }));
  expect(await screen.findByText('Waits for a decision')).toBeInTheDocument();
  expect(screen.getByText('Not confirmed yet')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Confirm the isolation' })).toBeInTheDocument();
});

test('whoever may not decide reads who can, and a decision stays with its reason', async () => {
  const { unmount } = await openApp(`/quality-holds/${ISOLATED.id}`, server());
  expect(await screen.findByText('Nobody has decided yet. Somebody with the right for quality decisions can do it.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Decide about the batch' })).not.toBeInTheDocument();
  unmount();
  await openApp(`/quality-holds/${REJECTED.id}`, server());
  expect(await screen.findByText('Too warm for two hours.')).toBeInTheDocument();
  expect(screen.getByText(/^Ece Arslan, /)).toBeInTheDocument();
});

test('a decision that somebody else took first is named', async () => {
  const api = waiting().on({ [DECIDE]: () => problem(409, 'quality_hold.decided') });
  const { user } = await openApp(`/quality-holds/${HELD.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Decide about the batch' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Decide about the batch' }));
  await user.click(dialog.getByRole('radio', { name: 'Reject the batch' }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too warm.');
  await user.click(dialog.getByRole('button', { name: 'Save the decision' }));
  await expectAlert('The decision about this batch was already taken.');
});

test('the rule of a procedure takes its batch from a question of the published form', async () => {
  let rule = NO_RULE;
  const save = `PUT ${HOLD_RULE}`;
  const api = server('ManageCategories').on({
    [`GET ${HOLD_RULE}`]: () => rule,
    [save]: (body) => (rule = { ...RULE, ...(body as object), version: 1 }),
  });
  const { user } = await openApp(RULE_PAGE, api);
  await user.click(await screen.findByRole('radio', { name: 'Only for critical findings' }));
  const batch = screen.getByRole('combobox', { name: /^Question for the batch/ });
  await user.click(batch);
  const choices = listOf(batch).getAllByRole('option', { hidden: true }).map((option) => option.textContent);
  // A number or a choice names no batch.
  expect(choices).toEqual(['Where does it leak?']);
  await user.click(listOf(batch).getByRole('option', { name: 'Where does it leak?', hidden: true }));
  await user.type(screen.getByRole('textbox', { name: /^Title of the isolation work/ }), 'Set the batch apart');
  await user.click(screen.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(api.sent(save)).toEqual([{
    version: 0, trigger: 'CriticalOnly', batchFieldId: CAUSE, productFieldId: null, isolationTitle: 'Set the batch apart',
  }]);

  await user.type(screen.getByRole('textbox', { name: /^Title of the isolation work/ }), ' at once');
  expect(screen.queryByText('Your changes are saved.')).not.toBeInTheDocument();
});

test('a rule that somebody else has changed is read again', async () => {
  let isChanged = false;
  const api = server('ManageCategories').on({
    [`GET ${HOLD_RULE}`]: () => (isChanged ? { ...RULE, isolationTitle: 'Lock the batch', version: 3 } : RULE),
    [`PUT ${HOLD_RULE}`]: () => {
      isChanged = true;
      return problem(409, 'version.conflict');
    },
  });
  const { user } = await openApp(RULE_PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Save' }));
  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByDisplayValue('Lock the batch')).toBeInTheDocument();
});

test('a procedure without a published text question offers no rule', async () => {
  const numbers = { sections: FORM.sections.map((section) => ({ ...section, fields: section.fields.filter(({ type }) => type !== 'text') })) };
  const api = server('ManageCategories').on({ ...procedureServer({ definition: numbers }).routes });
  const { unmount } = await openApp(RULE_PAGE, api);
  expect(await screen.findByRole('heading', { level: 2, name: 'No question can name a batch' })).toBeInTheDocument();
  unmount();

  const unpublished = server('ManageCategories').on({
    ...procedureServer({ item: NEW_ROUND }).routes, [`GET ${PROCEDURES}/${NEW_ROUND.id}/hold-rule`]: () => NO_RULE,
  });
  await openApp(`/procedures/${NEW_ROUND.id}/hold-rule`, unpublished);
  expect(await screen.findByRole('heading', { level: 2, name: 'No question can name a batch' })).toBeInTheDocument();
});

test('the page of a procedure leads to its rule', async () => {
  await openApp(`/procedures/${PUMP_ROUND.id}`, server('ManageCategories'));
  expect(await screen.findByRole('link', { name: 'Hold batches back' })).toHaveAttribute('href', RULE_PAGE);
});
