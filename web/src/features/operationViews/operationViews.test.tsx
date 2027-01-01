// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { onOperationViews, OPERATION_ROUTE, POSTPONED, VIEWS } from '../../../test/operationViews';
import { account } from '../../../test/people';
import { CATALOGUE, COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';

const server = () => onOperationViews(onReportCatalogue(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
})));
const entries = async () => within(await screen.findByRole('list', { name: 'Operation reports' }));

test('every view stands in the list with its question and its reports', async () => {
  await openApp('/reports/operations', server());
  const list = await entries();
  expect(list.getAllByRole('listitem')).toHaveLength(VIEWS.length);
  expect(list.getByRole('link', { name: 'Productivity' })).toHaveAttribute('href', '/reports/operations/OP01');
  expect(list.getByText('How many works a site, a department and a team finish in an hour.')).toBeInTheDocument();
  expect((await list.findAllByRole('link', { name: COMPLETED_WORK.name }))[0]).toHaveAttribute('href', `/reports/${COMPLETED_WORK.id}`);
});

test('a view that cannot be opened stays in the list and says what is missing', async () => {
  await openApp('/reports/operations', server());
  const list = await entries();
  expect(list.getByText('Postponed work')).toBeInTheDocument();
  expect(list.queryByRole('link', { name: 'Postponed work' })).not.toBeInTheDocument();
  expect(list.getByText('You do not have the rights for the records of this report.')).toBeInTheDocument();
  expect(list.getByText('Not open')).toBeInTheDocument();
});

test('records that nobody keeps are named as the reason', async () => {
  const api = server().on({ [`GET ${OPERATION_ROUTE}`]: () => [{ ...POSTPONED, obstacle: 'NotKept' }] });
  await openApp('/reports/operations', api);
  expect(await screen.findByText('ProteoFM does not keep the records for this report yet.')).toBeInTheDocument();
});

test('the menu and the catalogue lead to the views', async () => {
  await openApp('/reports', server());
  const pages = within(await screen.findByRole('list', { name: 'Reports with their own page' }));
  expect(pages.getByRole('link', { name: 'Operation reports' })).toHaveAttribute('href', '/reports/operations');
  expect(document.querySelector('nav a[href="/reports/operations"]')).toHaveTextContent('Operation reports');
});

test('without the right to see reports the page is closed', async () => {
  const api = new FakeApi({ 'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }) });
  await openApp('/reports/operations', api);
  expect(await screen.findByRole('heading', { level: 1, name: 'This page is not open to you' })).toBeInTheDocument();
  expect(document.querySelector('nav a[href="/reports/operations"]')).toBeNull();
});

test('a catalogue that cannot be read is an error, and the views stay', async () => {
  await openApp('/reports/operations', server().on({ [`GET ${CATALOGUE}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect((await entries()).getByRole('link', { name: 'Productivity' })).toBeInTheDocument();
});
