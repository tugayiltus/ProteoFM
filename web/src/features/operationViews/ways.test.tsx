// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import type { FakeApi } from '../../../test/fakeApi';
import { interventionServer } from '../../../test/interventions';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { CONDITIONS, LATE_WORK, OPERATION_ROUTE, PAUSED } from '../../../test/operationViews';
import { NORTH } from '../../../test/people';
import { COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';
import { DASHBOARD, OVERVIEW } from '../../../test/reports';
import { NIGHT } from '../../../test/teams';
import { onWorkBoard } from '../../../test/workBoard';
import { PUMP_CHECK } from '../../../test/workOrders';
import { onWorkforce } from '../../../test/workforce';
import { wayTo } from './ways';

const ORG = `/orgs/${NORTH.id}`;
const LATE = `GET ${OPERATION_ROUTE}/V04`;
const last = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const readerOf = (filters: Record<string, string>) => (name: string) => filters[name] ?? null;
const partsOf = (address: string) => {
  const [path, query] = address.split('?');
  return { path, values: Object.fromEntries(new URLSearchParams(query)) };
};

test('a way takes along what the view knows and names what it does not', () => {
  const read = readerOf({ site: SITE.id, team: NIGHT.id, status: 'Assigned', measure: 'Overdue', today: 'true', page: '3' });
  const origin = '/reports/work-orders?page=3';
  expect(partsOf(wayTo(LATE_WORK, read, origin))).toEqual({
    path: '/reports/operations/V04', values: { site: SITE.id, team: NIGHT.id, status: 'Assigned', without: 'today,measure', back: origin },
  });
  expect(partsOf(wayTo(PAUSED, read, origin)).values).toEqual({ site: SITE.id, team: NIGHT.id, without: 'today,status,measure', back: origin });
  expect(partsOf(wayTo(CONDITIONS, read, origin)).values).toMatchObject({ site: SITE.id, without: expect.stringContaining('measure') as string });
});

test('a card of the dashboard opens the view with its filter, and the way back brings the same dashboard', async () => {
  const api = interventionServer('ViewWorkOrders', 'ViewLocations').on({
    [`GET ${ORG}/dashboard`]: () => DASHBOARD, [`GET ${ORG}/dashboard/overview`]: () => OVERVIEW,
  });
  const start = `/dashboard?site=${SITE.id}&from=2027-01-04&team=${NIGHT.id}`;
  const { user, address } = await openApp(start, api);
  await user.click(await screen.findByRole('link', { name: 'Late work and work without a person' }));
  expect(await screen.findByRole('table', { name: 'Late work and work without a person' })).toBeInTheDocument();
  expect(last(api, LATE)).toEqual({ facilityId: SITE.id, teamId: NIGHT.id, from: '2027-01-04', page: '1', pageSize: '25' });
  await user.click(screen.getByRole('link', { name: 'Back to Dashboard' }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Dashboard' })).toBeInTheDocument();
  expect(address()).toBe(start);
});

test('the board leads to a view with the site that it shows', async () => {
  const api = onWorkBoard(onWorkforce(interventionServer('ViewWorkOrders', 'ManageWorkOrders', 'ViewLocations', 'ViewTeams', 'ViewMembers')), () => [PUMP_CHECK]);
  const { user, address } = await openApp(`/workforce?team=${NIGHT.id}`, api);
  await user.click(await screen.findByRole('link', { name: 'Paused work' }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Paused work' })).toBeInTheDocument();
  await waitFor(() => expect(last(api, `GET ${OPERATION_ROUTE}/A13`)).toMatchObject({ facilityId: SITE.id, teamId: NIGHT.id }));
  await user.click(screen.getByRole('link', { name: 'Back to Workforce' }));
  await waitFor(() => expect(address()).toBe(`/workforce?team=${NIGHT.id}`));
});

test('a report leads to the views that stand on it and gets its own filter and page back', async () => {
  const api = onReportCatalogue(interventionServer('ViewWorkOrders', 'ViewLocations', 'ViewTeams'));
  const start = `/reports/${COMPLETED_WORK.id}?site=${SITE.id}&page=2`;
  const { user, address } = await openApp(start, api);
  const link = await screen.findByRole('link', { name: 'Work by kind and place' });
  // This view stands on other reports.
  expect(screen.queryByRole('link', { name: 'Paused work' })).not.toBeInTheDocument();
  await user.click(link);
  await user.click(await screen.findByRole('link', { name: 'Back to Report' }));
  await waitFor(() => expect(address()).toBe(start));
});

test('a filter that the view does not take is said in words', async () => {
  await openApp('/reports/operations/V04?without=measure,today,invented', interventionServer('ViewWorkOrders'));
  expect(await screen.findByText('This view does not take over these filters: Today, Figure.')).toBeInTheDocument();
});

test.each(['https://elsewhere.test/dashboard', '//elsewhere.test', '/dashboard.elsewhere', 'javascript:alert(1)', '/admin/organization'])(
  'an invented way back to %s is not offered', async (back) => {
    await openApp(`/reports/operations/V04?${new URLSearchParams({ back })}`, interventionServer('ViewWorkOrders'));
    expect(await screen.findByRole('table', { name: 'Late work and work without a person' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /^Back to/ })).not.toBeInTheDocument();
  },
);

test('the list of the views leads back to all reports', async () => {
  await openApp('/reports/operations', interventionServer('ViewWorkOrders'));
  // While the page loads, another main part stands in its place.
  await waitFor(() => (
    expect(within(screen.getByRole('main')).getByRole('link', { name: 'All reports' })).toHaveAttribute('href', '/reports')
  ));
});
