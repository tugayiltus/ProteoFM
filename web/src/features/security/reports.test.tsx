// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { INCIDENT_REPORT, onSecurity, PATROL_REPORT } from '../../../test/security';
import type { Permission } from '../../api/session';

const PERIOD = 'from=2027-01-04&to=2027-01-17';
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': may('ViewReports', 'HandleIncidents'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const asked = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(`GET ${route}`).at(-1)));
const textsOf = (row: HTMLElement, role: 'cell' | 'columnheader') => within(row).getAllByRole(role).map(({ textContent }) => textContent);
const rowsOf = async (name: string) => within(await screen.findByRole('table', { name })).getAllByRole('row');

test('the compliance counts only points whose time is over', async () => {
  const api = server();
  await openApp(`/reports/patrols?site=${SITE.id}&${PERIOD}`, api);
  const [head, ...rows] = await rowsOf('Patrol report');
  expect(head && textsOf(head, 'columnheader')).toEqual(['Patrol route', 'Site', 'Compliance', 'Patrols', 'Points', 'In time', 'Late', 'Missed']);
  expect(rows.map((row) => textsOf(row, 'cell'))).toEqual([
    ['Night patrol', SITE.name, '75%', '7', '21', '15', '2', '3'],
    ['Weekend patrol', SITE.name, '–', '1', '4', '0', '0', '0'],
  ]);
  expect(asked(api, PATROL_REPORT)).toEqual({ from: '2027-01-04', to: '2027-01-17', facilityId: SITE.id });
});

test('the report of incidents says in numbers how fast they were answered', async () => {
  const api = server();
  await openApp(`/reports/incidents?${PERIOD}`, api);
  const [head, ...rows] = await rowsOf('Incident report');
  expect(head && textsOf(head, 'columnheader')).toEqual([
    'Site', 'Severity', 'Incidents', 'Answered', 'Still open', 'Average response time', 'Longest response time',
  ]);
  expect(rows.map((row) => textsOf(row, 'cell'))).toEqual([
    [SITE.name, 'High', '4', '3', '1', '12 minutes', '30 minutes'],
    [SITE.name, 'Low', '1', '0', '1', '–', '–'],
  ]);
  expect(asked(api, INCIDENT_REPORT)).toEqual({ from: '2027-01-04', to: '2027-01-17' });
});

test.each([
  ['/reports/patrols', PATROL_REPORT, 'There was no patrol in this period.'],
  ['/reports/incidents', INCIDENT_REPORT, 'There was no incident in this period.'],
])('%s says when nothing happened', async (path, route, text) => {
  await openApp(`${path}?${PERIOD}`, server({ [`GET ${route}`]: () => [] }));
  expect(await screen.findByText(text)).toBeInTheDocument();
});

test('the menu offers the report of incidents only to people who see incidents', async () => {
  await openApp(`/reports/patrols?${PERIOD}`, server({ 'GET /me': may('ViewReports') }));
  await rowsOf('Patrol report');
  expect(document.querySelector('nav a[href="/reports/incidents"]')).toBeNull();
});

test('without the right the report of incidents tells nothing', async () => {
  await openApp(`/reports/incidents?${PERIOD}`, server({
    'GET /me': may('ViewReports'), [`GET ${INCIDENT_REPORT}`]: () => problem(403, 'auth.forbidden'),
  }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});
