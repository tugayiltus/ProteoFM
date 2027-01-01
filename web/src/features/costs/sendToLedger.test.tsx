// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ACCEPTED_LINE, COSTS, CRANE, FILTER, LABOUR, LEDGER, LEDGER_CONNECTIONS, LEDGER_LINK, MANAGING_COSTS, onCosts, READING_COSTS } from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { JOB, sideRoutes } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const SEND = `POST ${LEDGER}`;
const TITLE = 'Send costs to a ledger';
const none = () => ({ items: [], total: 0 });

const work = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET ${ONE}`]: () => JOB,
  [`GET ${ONE}/history`]: none,
  [`GET ${ONE}/time-entries`]: none,
  [`GET ${ONE}/files`]: none,
  ...sideRoutes(ONE),
})).on({
  [`GET ${COSTS}`]: () => ({ items: [LABOUR, FILTER, CRANE], total: 3, isWithoutLabour: false }),
  [SEND]: () => ({ items: [ACCEPTED_LINE], added: 3, otherCosts: 0, isWithoutLabour: false }),
  ...more,
});

async function openDialog(api: FakeApi) {
  const { user } = await openApp(`/work-orders/${JOB.id}`, api);
  await user.click(await screen.findByRole('button', { name: TITLE }));
  const dialog = within(await screen.findByRole('dialog', { name: new RegExp(`^${TITLE}`) }));
  return { user, dialog, send: async () => user.click(await dialog.findByRole('button', { name: 'Send costs' })) };
}

test('the costs of a work go to the only connection of its site', async () => {
  const api = work();
  const { dialog, send } = await openDialog(api);
  await send();
  expect(await dialog.findByText('3 new lines are on their way to the ledger.')).toBeVisible();
  expect(api.sent(SEND)).toEqual([{ connectorId: LEDGER_LINK.id, workOrderNumber: JOB.number }]);
  expect(dialog.getByRole('link', { name: 'Ledger lines of this work' })).toHaveAttribute('href', `/ledger-lines?work=${JOB.id}`);
  expect(dialog.queryByRole('button', { name: 'Send costs' })).toBeNull();
  expect(dialog.queryByText(/stays? here/)).toBeNull();
  expect(dialog.queryByText(/^Labour was not sent/)).toBeNull();
});

test('what stays here and the missing labour are said, also when nothing was new', async () => {
  const { dialog, send } = await openDialog(work({ [SEND]: () => ({ items: [], added: 0, otherCosts: 1, isWithoutLabour: true }) }));
  await send();
  expect(await dialog.findByText('There was nothing new to send.')).toBeVisible();
  expect(dialog.getByText('1 other cost stays here, because the ledger takes no costs of this kind.')).toBeVisible();
  expect(dialog.getByText(/^Labour was not sent, because you may not read its hourly rate\./)).toBeVisible();
});

test('between two connections the person has to choose', async () => {
  const second = { ...LEDGER_LINK, id: '0199b3a0-0000-7000-8000-00000000d502', name: 'Second ledger', sourceSystem: 'south-erp' };
  const api = work({ [`GET ${LEDGER_CONNECTIONS}`]: () => ({ isReady: true, items: [LEDGER_LINK, second] }) });
  const { user, dialog, send } = await openDialog(api);
  await send();
  const field = dialog.getByRole('combobox', { name: /^Connection/ });
  expect(api.sent(SEND)).toEqual([]);
  await user.click(field);
  await user.click(await screen.findByRole('option', { name: 'Second ledger · south-erp', hidden: true }));
  await send();
  await waitFor(() => expect(api.sent(SEND)).toEqual([{ connectorId: second.id, workOrderNumber: JOB.number }]));
});

test.each([
  ['no ledger is set', { isReady: false, items: [] }, 'No ledger is set for this installation. Ask the operator.'],
  ['no connection is open', { isReady: true, items: [] }, /^No open connection may book costs at this site\./],
  ['the connection is for another site', { isReady: true, items: [{ ...LEDGER_LINK, facilityIds: [OTHER_SITE.id] }] }, /^No open connection may book costs at this site\./],
])('when %s, words stand in place of the button', async (_when, connections, words) => {
  const { dialog } = await openDialog(work({ [`GET ${LEDGER_CONNECTIONS}`]: () => connections }));
  expect(await dialog.findByText(words)).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Send costs' })).toBeNull();
});

test.each([
  ['ledger.no_adapter', 'No ledger is set for this installation. Ask the operator.'],
  ['ledger.other_ledger', 'The costs of this work are already in another ledger. Send the rest there.'],
  ['integration.revoked', 'This connection was closed. Make a new one.'],
  ['integration.expired', 'The time of this connection is over. Give it a new key first.'],
])('the refusal %s stands in words and the form stays', async (code, words) => {
  const { dialog, send } = await openDialog(work({ [SEND]: () => problem(409, code) }));
  await send();
  await expectAlert(words);
  await waitFor(() => expect(dialog.getByRole('button', { name: 'Send costs' })).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a try whose answer was lost is not told as a second sending', async () => {
  const { dialog, send } = await openDialog(work({ [SEND]: () => problem(409, 'idempotency.replayed') }));
  await send();
  expect(await dialog.findByText(/^An earlier try had already arrived\./)).toBeVisible();
});

test('whoever only reads costs sends nothing, and still finds the lines', async () => {
  const api = work({}, READING_COSTS);
  await openApp(`/work-orders/${JOB.id}`, api);
  expect(await screen.findByRole('link', { name: 'Ledger lines of this work' })).toBeVisible();
  expect(screen.queryByRole('button', { name: TITLE })).toBeNull();
  expect(api.asked(`GET ${LEDGER_CONNECTIONS}`)).toEqual([]);
});

test('work without costs has nothing to send', async () => {
  await openApp(`/work-orders/${JOB.id}`, work({ [`GET ${COSTS}`]: () => ({ items: [], total: 0, isWithoutLabour: false }) }));
  expect(await screen.findByText('Nothing has been counted for this work yet.')).toBeVisible();
  expect(screen.queryByRole('button', { name: TITLE })).toBeNull();
});
