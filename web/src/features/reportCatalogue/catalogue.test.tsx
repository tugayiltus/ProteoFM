// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { CATALOGUE, COMPLETED_WORK, HEALTH, onReportCatalogue, ON_TIME, USED_PARTS } from '../../../test/reportCatalogue';
import type { Permission } from '../../api/session';

const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const catalogue = (...rights: Permission[]) => onReportCatalogue(new FakeApi({ 'GET /me': may('ViewReports', ...rights) }));
const group = async (name: string) => within(await screen.findByRole('list', { name }));

test('the reports stand in their groups, each with its description and a link', async () => {
  await openApp('/reports', catalogue());
  const operations = await group('Operations');
  expect(operations.getByRole('link', { name: COMPLETED_WORK.name })).toHaveAttribute('href', `/reports/${COMPLETED_WORK.id}`);
  expect(operations.getByText(COMPLETED_WORK.description)).toBeInTheDocument();
  expect(screen.getAllByRole('heading', { level: 2 }).map(({ textContent }) => textContent))
    .toEqual(['Operations', 'Maintenance', 'Inspection', 'Material and cost', 'Reports with their own page']);
});

test.each([
  [USED_PARTS, /You do not have the rights for the records of this report\./],
  [HEALTH, /ProteoFM does not keep the records for this report yet\./],
])('a report that cannot be opened says why and has no link', async (report, reason) => {
  await openApp('/reports', catalogue());
  expect(await screen.findByText(reason)).toBeInTheDocument();
  expect(screen.getByText(report.name)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: report.name })).not.toBeInTheDocument();
});

test('the search looks at names and descriptions and stands in the address', async () => {
  const { address, user } = await openApp('/reports', catalogue());
  await group('Operations');
  await user.type(screen.getByRole('searchbox', { name: 'Search by name or description' }), 'MET ITS TARGET');
  await waitFor(() => expect(screen.queryByRole('link', { name: COMPLETED_WORK.name })).not.toBeInTheDocument());
  expect(screen.getByRole('link', { name: ON_TIME.name })).toBeInTheDocument();
  expect(new URLSearchParams(address().split('?')[1]).get('search')).toBe('MET ITS TARGET');
});

test('a search without a match says so', async () => {
  await openApp('/reports?search=elevator', catalogue());
  expect(await screen.findByRole('heading', { name: 'No report matches this search.' })).toBeInTheDocument();
});

test('the reports with their own page stay reachable, each for those who may open it', async () => {
  const { unmount } = await openApp('/reports', catalogue());
  const pages = await group('Reports with their own page');
  expect(pages.getByRole('link', { name: 'Work order report' })).toHaveAttribute('href', '/reports/work-orders');
  expect(pages.queryByRole('link', { name: 'Incident report' })).not.toBeInTheDocument();
  unmount();
  await openApp('/reports', catalogue('HandleIncidents', 'ViewAssets'));
  const all = (await group('Reports with their own page')).getAllByRole('link').map((link) => link.getAttribute('href'));
  expect(all).toEqual([
    '/reports/operations', '/reports/work-orders', '/reports/critical-assets', '/reports/cleaning', '/reports/inspections', '/reports/patrols', '/reports/incidents',
  ]);
});

test('the reports with their own page stay reachable when the others cannot be read', async () => {
  await openApp('/reports', catalogue().on({ [`GET ${CATALOGUE}`]: () => problem(403, 'auth.forbidden') }));
  const pages = await group('Reports with their own page');
  expect(pages.getByRole('link', { name: 'Work order report' })).toBeVisible();
  await expectAlert('You are not allowed to do this.');
});
