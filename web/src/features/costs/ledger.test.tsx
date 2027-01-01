// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import {
  ACCEPTED_LINE, CORRECTING_LINE, LEDGER, LEDGER_LINES, MANAGING_COSTS, onCosts, READING_COSTS, REFUSED_LINE, SILENT_LINE,
} from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { listOf } from '../../../test/queries';

const PAGE = '/ledger-lines';
const REPEAT = `POST ${LEDGER}/${REFUSED_LINE.id}/repeat`;
const AGAIN = /^Send TRY\s600\.00 of 2026-\d+ again$/;

const costs = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => (
  onCosts(new FakeApi({ 'GET /me': account({ permissions }) })).on(more)
);
const lines = async () => within(await screen.findByRole('table', { name: 'Ledger lines' }));
const list = (...items: (typeof LEDGER_LINES)[number][]) => ({ [`GET ${LEDGER}`]: () => ({ items, total: items.length }) });

test('each line says what was sent and what the ledger answered', async () => {
  await openApp(PAGE, costs());
  const table = await lines();
  expect(table.getByText('Acceptance number: A-1001')).toBeVisible();
  expect(table.getByText('120 min')).toBeVisible();
  expect(table.getByText('-1 pcs')).toBeVisible();
  expect(table.getByText('Takes back the line A-1001')).toBeVisible();
  expect(table.getAllByText('EL-10')).toHaveLength(LEDGER_LINES.length);
  expect(table.getByText(/^The period of this day is closed in the ledger\. Have it opened there/)).toBeVisible();
  expect(table.getByText('The ledger did not answer.')).toBeVisible();
  expect(table.getByText(/^It is tried again by itself at /)).toBeVisible();
  expect(table.getAllByRole('link', { name: REFUSED_LINE.workOrderNumber })[0]).toHaveAttribute('href', `/work-orders/${REFUSED_LINE.workOrderId}`);
});

test.each([
  ['CostCentreUnknown', /^The ledger does not know this cost centre\. Correct the code of the department/],
  ['Rejected', /^The ledger refused this line for a reason of its own\. Ask the people who keep it/],
  ['ConnectionEnded', /^The connection ended before the line went out\. Open a connection that may book costs/],
] as const)('the problem %s says what to do next', async (reason, words) => {
  await openApp(PAGE, costs(list({ ...REFUSED_LINE, problem: reason, costCentre: null })));
  const table = await lines();
  expect(table.getByText(words)).toBeVisible();
  expect(table.getByText('None')).toBeVisible();
});

test('a line that is not tried by itself any more waits for a person', async () => {
  await openApp(PAGE, costs(list({ ...SILENT_LINE, nextTryAt: null })));
  expect((await lines()).getByText(/^It is not tried by itself any more\./)).toBeVisible();
});

test('a correction says that it waits until the first line is accepted', async () => {
  await openApp(PAGE, costs(list({ ...CORRECTING_LINE, correctsNumber: null })));
  expect((await lines()).getByText(/^Takes back a line that the ledger has not accepted yet\./)).toBeVisible();
});

test('of four lines only the refused one is sent again', async () => {
  let refused = REFUSED_LINE;
  let letGo = () => {};
  // The page moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const api = costs({
    [`GET ${LEDGER}`]: () => ({ items: LEDGER_LINES.map((line) => (line.id === refused.id ? refused : line)), total: LEDGER_LINES.length }),
    [REPEAT]: async () => {
      await gate;
      refused = { ...REFUSED_LINE, state: 'Waiting', problem: null, version: 4 };
      return refused;
    },
  });
  const { user } = await openApp(PAGE, api);
  const table = await lines();
  // The line that waits and the line that was accepted have no button.
  expect(table.getAllByRole('button', { name: /again$/ })).toHaveLength(2);
  const again = table.getByRole('button', { name: AGAIN });
  await user.click(again);
  await waitFor(() => expect(again).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await screen.findByText('The line is on its way again. The other lines stay as they are.')).toBeVisible();
  expect(api.sent(REPEAT)).toEqual([{ version: REFUSED_LINE.version }]);
  expect(api.calls.filter(({ route }) => route.startsWith('POST '))).toHaveLength(1);
  expect(table.queryByRole('button', { name: AGAIN })).toBeNull();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Ledger lines' })).toHaveFocus());
});

test.each([
  ['ledger.no_connection', 'No open connection may book costs in the ledger of this work. Open one first.'],
  ['ledger.not_failed', 'This line does not wait for a repetition. Load the list again.'],
  ['ledger.no_adapter', 'No ledger is set for this installation. Ask the operator.'],
])('the refusal %s stands in words and the list is read again', async (code, words) => {
  const api = costs({ [REPEAT]: () => problem(409, code) });
  const { user } = await openApp(PAGE, api);
  await user.click((await lines()).getByRole('button', { name: AGAIN }));
  await expectAlert(words);
  await waitFor(() => expect(api.asked(`GET ${LEDGER}`)).toHaveLength(2));
});

test('whoever only reads costs gets no button', async () => {
  await openApp(PAGE, costs({}, READING_COSTS));
  expect((await lines()).queryByRole('button', { name: /again$/ })).toBeNull();
});

test('state, site and work order stand in the address', async () => {
  const api = costs();
  const app = await openApp(`${PAGE}?site=${SITE.id}&work=${ACCEPTED_LINE.workOrderId}`, api);
  await lines();
  expect(screen.getByText('Only the ledger lines of one work order are shown.')).toBeVisible();
  const state = screen.getByRole('combobox', { name: /^State/ });
  await app.user.click(state);
  await app.user.click(await listOf(state).findByRole('option', { name: 'Refused', hidden: true }));
  await waitFor(() => expect(app.address()).toContain('state=Refused'));
  await waitFor(() => expect(api.asked(`GET ${LEDGER}`).at(-1)).toContain(`workOrderId=${ACCEPTED_LINE.workOrderId}&state=Refused&facilityId=${SITE.id}`));
});

test('an empty list says so', async () => {
  await openApp(PAGE, costs(list()));
  expect(await screen.findByRole('heading', { name: 'There is nothing here yet.' })).toBeVisible();
});

test('without the right to costs the server refuses the page', async () => {
  await openApp(PAGE, costs({ [`GET ${LEDGER}`]: () => problem(403, 'auth.forbidden') }, []));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('table')).toBeNull();
});

test('the costs lead to the ledger lines', async () => {
  await openApp('/costs', costs());
  expect(await screen.findByRole('link', { name: 'Ledger lines' })).toHaveAttribute('href', PAGE);
  expect(screen.getByRole('link', { name: 'Ledger lines' })).not.toHaveAttribute('aria-current');
  // The bar also names the page on which the person stands.
  expect(within(screen.getByRole('navigation', { name: 'Cost pages' })).getByRole('link', { name: 'Costs' })).toHaveAttribute('aria-current');
});
