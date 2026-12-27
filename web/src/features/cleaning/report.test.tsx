// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CLEANING_REPORT, onCleaning } from '../../../test/cleaning';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';

const REPORT = `GET ${CLEANING_REPORT}`;
const PAGE = '/reports/cleaning';
const PERIOD = 'from=2027-01-04&to=2027-01-17';
const REVERSED = 'The last day is before the first day.';
const READER = account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => onCleaning(new FakeApi({
  'GET /me': READER,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const asked = (api: FakeApi) => Object.fromEntries(new URLSearchParams(api.asked(REPORT).at(-1)));
const textsOf = (row: HTMLElement, role: 'cell' | 'columnheader') => within(row).getAllByRole(role).map(({ textContent }) => textContent);

test('each zone and shift says in numbers what was planned, cleaned and cleaned again', async () => {
  await openApp(`${PAGE}?${PERIOD}`, server());
  const [head, ...rows] = within(await screen.findByRole('table', { name: 'Cleaning report' })).getAllByRole('row');
  expect(head && textsOf(head, 'columnheader')).toEqual([
    'Zone', 'Shift', 'Site', 'Rounds', 'Complete rounds', 'Places planned', 'Places cleaned', 'Made up for', 'Cleaned again',
  ]);
  expect(rows.map((row) => textsOf(row, 'cell').slice(1))).toEqual([
    ['Evening', SITE.name, '4', '2', '12', '9', '3', '0'],
    ['Morning', SITE.name, '5', '5', '15', '15', '0', '2'],
  ]);
});

test('the filters reach the server and stay in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`${PAGE}?${PERIOD}`, api);
  await screen.findByRole('table', { name: 'Cleaning report' });
  expect(asked(api)).toEqual({ from: '2027-01-04', to: '2027-01-17' });

  const site = screen.getByRole('button', { name: /^Site/ });
  await user.click(site);
  await user.click(await screen.findByRole('option', { name: SITE.name, hidden: true }));
  await waitFor(() => expect(address()).toContain(`site=${SITE.id}`));
  await waitFor(() => expect(asked(api)).toEqual({ from: '2027-01-04', to: '2027-01-17', facilityId: SITE.id }));
});

test('without a choice the page asks for this week and the seven before it', async () => {
  const api = server();
  await openApp(PAGE, api);
  await screen.findByRole('table', { name: 'Cleaning report' });
  const { from = '', to = '' } = asked(api);
  const day = 86_400_000;
  expect(new Date(from).getUTCDay()).toBe(1);
  expect(Math.floor((Date.parse(to) - Date.parse(from)) / day / 7)).toBe(7);
});

test('days in the wrong order are explained at the last day, and the server is asked only after the correction', async () => {
  const api = server();
  const { user } = await openApp(`${PAGE}?from=2027-01-17&to=2027-01-04`, api);
  const last = await screen.findByLabelText(/^Last day/);
  await waitFor(() => expect(last).toHaveAccessibleDescription(new RegExp(REVERSED)));
  expect(last).toBeInvalid();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
  expect(screen.queryByRole('progressbar', { name: 'Loading' })).not.toBeInTheDocument();
  expect(api.asked(REPORT)).toEqual([]);

  await user.clear(last);
  await user.type(last, '2027-01-31{Enter}');
  expect(await screen.findByRole('table', { name: 'Cleaning report' })).toBeInTheDocument();
  const corrected = screen.getByLabelText(/^Last day/);
  expect(corrected).not.toBeInvalid();
  expect(corrected).not.toHaveAccessibleDescription(new RegExp(REVERSED));
  expect(asked(api)).toEqual({ from: '2027-01-17', to: '2027-01-31' });
});

test('a period without cleaning says so', async () => {
  await openApp(`${PAGE}?${PERIOD}`, server({ [REPORT]: () => [] }));
  expect(await screen.findByText('There was no cleaning in this period.')).toBeInTheDocument();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test('the page says that it is loading, and then what went wrong', async () => {
  let answer: (reply: Response) => void = () => undefined;
  const api = server({ [REPORT]: () => new Promise<Response>((resolve) => { answer = resolve; }) });
  await openApp(`${PAGE}?${PERIOD}`, api);
  await waitFor(() => expect(api.asked(REPORT)).toHaveLength(1));
  const main = within(screen.getByRole('main'));
  expect(main.getByRole('progressbar', { name: 'Loading' })).toBeInTheDocument();
  answer(problem(403, 'auth.forbidden'));
  await expectAlert('You are not allowed to do this.');
  expect(main.queryByRole('table')).not.toBeInTheDocument();
  expect(main.queryByRole('progressbar', { name: 'Loading' })).not.toBeInTheDocument();
});

test('only a person who may see reports finds the page in the navigation', async () => {
  const { unmount } = await openApp('/menu', server());
  expect((await screen.findAllByRole('link', { name: 'Cleaning report' }))[0]).toHaveAttribute('href', PAGE);
  unmount();

  await openApp('/menu', server({ 'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }) }));
  expect((await screen.findAllByRole('link', { name: 'Cleaning rounds' })).length).toBeGreaterThan(0);
  expect(screen.queryByRole('link', { name: 'Cleaning report' })).not.toBeInTheDocument();
});
