// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { MY_RUN, RUNS } from '../../../test/reportSchedules';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const ADDRESS = `/reports/runs/${MY_RUN.id}`;
const FILE = `GET ${RUNS}/${MY_RUN.id}/file`;
const NAME = 'R02-2027-01-04.pdf';
const recipient = (answer: Handler) => new FakeApi({ 'GET /me': account(), [FILE]: answer });
const runCalls = (server: FakeApi) => server.calls.filter(({ route }) => route.includes('/report-'));

test('the file comes only after a press, in the language of the reader', async () => {
  const server = recipient(() => new Response('content', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': `attachment; filename=${NAME}` },
  }));
  const { user } = await openApp(ADDRESS, server);
  const button = await screen.findByRole('button', { name: 'Download report' });
  expect(runCalls(server)).toEqual([]);
  await user.click(button);
  expect(await screen.findByText(`The file ${NAME} was handed to the browser.`)).toBeInTheDocument();
  expect(server.asked(FILE)).toEqual(['language=en']);
  expect(vi.mocked(saveFile)).toHaveBeenCalledWith(expect.anything(), NAME);
});

test.each([
  ['expired or cancelled', 409, 'report_run.expired', 'This link does not work any more.'],
  ['foreign', 404, 'not_found', 'This link is not open to this account in this organization.'],
  ['closed by a lost right', 403, 'auth.forbidden', 'You do not have the right to open this report any more.'],
])('a link that is %s is explained, without what it held', async (_state, status, code, text) => {
  const { user } = await openApp(ADDRESS, recipient(() => problem(status, code)));
  await user.click(await screen.findByRole('button', { name: 'Download report' }));
  await expectAlert(text);
  expect(document.body).not.toHaveTextContent(MY_RUN.name);
  expect(document.body).not.toHaveTextContent(MY_RUN.reportName);
  expect(vi.mocked(saveFile)).not.toHaveBeenCalled();
});

test('after an error the button asks again', async () => {
  let isClosed = true;
  const { user } = await openApp(ADDRESS, recipient(() => (isClosed ? problem(503, 'unavailable') : new Response('content'))));
  await user.click(await screen.findByRole('button', { name: 'Download report' }));
  await waitFor(() => expect(screen.getAllByRole('alert').some((one) => one.textContent !== '')).toBe(true));
  isClosed = false;
  await user.click(screen.getByRole('button', { name: 'Download report' }));
  expect(await screen.findByText('The file report was handed to the browser.')).toBeInTheDocument();
});
