// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { HISTORY, MORNING, WEEKS } from '../../../test/rounds';

const LIST = `GET ${HISTORY}`;
const READER = account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] });
const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': READER, [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE, [LIST]: () => WEEKS, ...more,
});
const asked = (api: FakeApi) => Object.fromEntries(new URLSearchParams(api.asked(LIST).at(-1)));
const cells = (table: HTMLElement) => within(table).getAllByRole('row').slice(1).map((row) => (
  within(row).getAllByRole('cell').map(({ textContent }) => textContent)
));

test('the table says each week in numbers, and the bar beside a score is only for the eye', async () => {
  await openApp(`/reports/inspections?by=Program&from=2027-01-04&to=2027-01-17`, server());
  const table = await screen.findByRole('table', { name: 'Weekly inspections' });
  expect(cells(table)).toEqual([
    ['Morning round', 'Jan 4, 2027', '7', '5', '1', '2', '1', expect.stringMatching(/^83\.33% \(scored: 4\)/) as unknown],
    ['Morning round', 'Jan 11, 2027', '2', '0', '0', '0', '0', '–'],
    ['Without a program', 'Jan 4, 2027', '0', '0', '0', '0', '0', '–'],
  ]);
  expect(within(table).queryByRole('progressbar')).not.toBeInTheDocument();
});

test('the filters reach the server and stay in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/reports/inspections?by=Program&program=${MORNING.id}&site=${SITE.id}&from=2027-01-04&to=2027-01-17`, api);
  const table = await screen.findByRole('table', { name: 'Weekly inspections' });
  expect(asked(api)).toEqual({ from: '2027-01-04', to: '2027-01-17', by: 'Program', facilityId: SITE.id, programId: MORNING.id });
  expect(screen.getByText('Program: Morning round')).toBeInTheDocument();

  const counted = screen.getByRole('combobox', { name: 'What is counted' });
  await user.click(counted);
  await user.click(listOf(counted).getByRole('option', { name: 'Single inspections', hidden: true }));
  await waitFor(() => expect(address()).toContain('count=inspections'));
  expect(cells(table)[0]?.slice(2, 5)).toEqual(['14', '10', '3']);

  const by = screen.getByRole('combobox', { name: 'Group by' });
  await user.click(by);
  await user.click(listOf(by).getByRole('option', { name: 'Team', hidden: true }));
  await waitFor(() => expect(asked(api)).toMatchObject({ by: 'Team' }));
});

test('without a choice the page asks for eight weeks by site, and weeks without anything say so', async () => {
  const api = server({ [LIST]: () => ({ ...WEEKS, groups: [] }) });
  await openApp('/reports/inspections', api);
  expect(await screen.findByText('There is nothing in these weeks.')).toBeInTheDocument();
  const { from = '', to = '', by } = asked(api);
  expect(by).toBe('Facility');
  const day = 86_400_000;
  // A Monday, and seven whole weeks before the week of today.
  expect(new Date(from).getUTCDay()).toBe(1);
  expect(Math.floor((Date.parse(to) - Date.parse(from)) / day / 7)).toBe(7);
});
