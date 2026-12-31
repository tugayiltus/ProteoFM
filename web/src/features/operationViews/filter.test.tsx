// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onOperationViews, OPERATION_ROUTE } from '../../../test/operationViews';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';
import { DEPARTMENTS, NIGHT, OPERATIONS, TEAMS } from '../../../test/teams';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const READER = ['ViewReports', 'ViewLocations', 'ViewTeams', 'ViewWorkOrders'] as const;
const PRODUCTIVITY = `GET ${OPERATION_ROUTE}/OP01`;
const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: READER.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
}));
const asked = (api: FakeApi, route = PRODUCTIVITY) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const pageOne = { page: '1', pageSize: '25' };

test('a reload asks the same question, with the days, the hours and every choice', async () => {
  const api = server();
  const filters = `site=${SITE.id}&type=${INSPECTION.id}&status=Closed&department=${OPERATIONS.id}&team=${NIGHT.id}`;
  await openApp(`/reports/operations/OP01?from=2027-01-04&fromTime=08:00&to=2027-01-05&toTime=16:30&${filters}&page=2`, api);
  await waitFor(() => expect(asked(api)).toEqual({
    page: '2', pageSize: '25', from: '2027-01-04', fromTime: '08:00', to: '2027-01-05', toTime: '16:30', facilityId: SITE.id, workTypeId: INSPECTION.id,
    status: 'Closed', departmentId: OPERATIONS.id, teamId: NIGHT.id,
  }));
  expect(await screen.findByText(/^Jan 4, 2027 8:00\sAM to Jan 5, 2027 4:30\sPM\. /)).toBeInTheDocument();
  expect(screen.getByText('The hours are those of each site. The time at the end no longer counts. At most 366 days.')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1, name: 'Productivity' })).toBeInTheDocument();
});

test('a day, its time and a site go into the address and to the server', async () => {
  const api = server();
  const app = await openApp('/reports/operations/OP01', api);
  const time = await screen.findByRole('textbox', { name: /^From time/ });
  // The field stays in the tab order and says why it is locked, so only this attribute tells it apart.
  expect(time).toHaveAttribute('aria-disabled', 'true');
  await app.user.type(screen.getByLabelText(/^First day/), '2027-01-04{Enter}');
  await waitFor(() => expect(time).not.toHaveAttribute('aria-disabled', 'true'));
  await app.user.type(time, '8:00 AM');
  await app.user.tab();
  await waitFor(() => expect(asked(api)).toEqual({ ...pageOne, from: '2027-01-04', fromTime: '08:00' }));
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Site/ }), SITE.name);
  await waitFor(() => expect(asked(api)).toEqual({ ...pageOne, from: '2027-01-04', fromTime: '08:00', facilityId: SITE.id }));
  expect(app.address()).toContain('fromTime=08%3A00');
});

test('what the server would not read is left out, and a time goes with its day', async () => {
  const api = server();
  await openApp('/reports/operations/OP01?fromTime=08:00&to=2027-01-05&toTime=late&site=main&status=Rejected', api);
  await waitFor(() => expect(asked(api)).toEqual({ ...pageOne, to: '2027-01-05' }));
});

test('a view about periods of a plan offers no state of work', async () => {
  const api = server();
  await openApp('/reports/operations/OP05?status=Closed', api);
  await waitFor(() => expect(asked(api, `GET ${OPERATION_ROUTE}/OP05`)).toEqual(pageOne));
  expect(screen.queryByLabelText(/^State/)).not.toBeInTheDocument();
});

test('a refused filter is named and marked', async () => {
  const api = server().on({
    [PRODUCTIVITY]: () => problem(400, 'validation.failed', { errors: { toTime: ['invalid'], teamId: ['not_supported'] } }),
  });
  await openApp(`/reports/operations/OP01?from=2027-01-04&fromTime=10:00&to=2027-01-04&toTime=09:00&team=${NIGHT.id}`, api);
  await expectAlert('Until time: Check this value. Team: Choose a value from the list.');
  expect(screen.getByRole('textbox', { name: /^Until time/ })).toBeInvalid();
  expect(screen.getByRole('textbox', { name: /^From time/ })).toBeValid();
});

test('a period that is too long says so', async () => {
  await openApp('/reports/operations/OP01?from=2020-01-01', server().on({ [PRODUCTIVITY]: () => problem(400, 'report.range') }));
  await expectAlert('This period is too long for the report. Choose fewer days.');
});

test('a view that nobody knows and one that is closed say so', async () => {
  const { router } = await openApp('/reports/operations/OP99', server());
  expect(await screen.findByRole('heading', { name: 'There is no such operation report.' })).toBeInTheDocument();
  await router.navigate('/reports/operations/OP06');
  expect(await screen.findByRole('heading', { name: 'You do not have the rights for the records of this report.' })).toBeInTheDocument();
});
