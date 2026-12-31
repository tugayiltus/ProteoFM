// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { onOperationViews, OPERATION_ROUTE } from '../../../test/operationViews';
import { account } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { saveFile } from '../../shell/saveFile';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const EXPORT = `GET ${OPERATION_ROUTE}/OP01/export`;
const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
}));
const fileOf = (name: string) => () => (
  new Response('content', { headers: { 'Content-Type': 'application/octet-stream', 'Content-Disposition': `attachment; filename=${name}` } })
);
const asked = (api: FakeApi) => Object.fromEntries(new URLSearchParams(api.asked(EXPORT).at(-1)));

test.each([['Export as CSV', 'Csv'], ['Export as Excel file', 'Xlsx']])('%s holds the whole view with the filter of the page', async (label, format) => {
  const name = `OP01.${format.toLowerCase()}`;
  const api = server().on({ [EXPORT]: fileOf(name) });
  const { user } = await openApp('/reports/operations/OP01?from=2027-01-04&fromTime=08:00&status=Closed&page=2', api);
  await screen.findByRole('table', { name: 'Productivity' });
  await user.click(screen.getByRole('button', { name: label }));
  expect(await screen.findByText(`The file ${name} was handed to the browser.`)).toBeInTheDocument();
  expect(asked(api)).toEqual({ from: '2027-01-04', fromTime: '08:00', status: 'Closed', format, language: 'en' });
  expect(vi.mocked(saveFile)).toHaveBeenCalledWith(expect.anything(), name);
});

test('the file can have another language than the page', async () => {
  const api = server().on({ [EXPORT]: fileOf('OP01.csv') });
  const { user } = await openApp('/reports/operations/OP01', api);
  await screen.findByRole('table', { name: 'Productivity' });
  const language = screen.getByRole('combobox', { name: /^Language of the file/ });
  await user.click(language);
  await user.click(await listOf(language).findByRole('option', { name: 'Deutsch', hidden: true }));
  await user.click(screen.getByRole('button', { name: 'Export as CSV' }));
  await waitFor(() => expect(asked(api)).toEqual({ format: 'Csv', language: 'de' }));
  expect(screen.getByRole('heading', { level: 1, name: 'Productivity' })).toBeInTheDocument();
});

test('a file with too many records is refused with the reason, and no file is saved', async () => {
  const api = server().on({ [EXPORT]: () => problem(422, 'report.export_too_large') });
  const { user } = await openApp('/reports/operations/OP01', api);
  await screen.findByRole('table', { name: 'Productivity' });
  await user.click(screen.getByRole('button', { name: 'Export as Excel file' }));
  await expectAlert('This report has more than 10,000 records. Choose a shorter period or more filters, then try again.');
  expect(vi.mocked(saveFile)).not.toHaveBeenCalled();
});
