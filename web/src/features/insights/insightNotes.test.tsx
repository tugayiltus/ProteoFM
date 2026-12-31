// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { COLD_NOTE, COLD_RUN, INSIGHT_NOTES, onChangingRun, onInsights, onNotes, REPORT_NOTE, ROUND_NOTE } from '../../../test/insights';
import { FAILED, inspectionServer } from '../../../test/inspections';
import { TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';

const METER = `/measurements/${COLD_STORE.measurement.id}`;
const TITLE = { level: 2, name: 'Accepted notes' };
const SHARED = 'People accepted these possible explanations. They are notes and no proof of a cause, and no work came from them.';
const OWN = /^You accepted these possible explanations for this report, each with its own days and filter\. Only you can read them here\./;

/** The organization of these tests has turned explanations off, unless a test turns them on. */
const server = (more: Record<string, Handler | Reply> = {}) => onReportCatalogue(onMeasurements(new FakeApi({
  'GET /me': administrator({ permissions: WHOLE_ORGANIZATION }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  ...inspectionServer({ item: FAILED }).routes,
}))).on(more);

test.each([
  ['measurement', METER, SHARED, /^The door may have stood open\./, COLD_NOTE, `meterId=${COLD_STORE.measurement.id}`],
  ['inspection', `/inspections/${FAILED.id}`, SHARED, 'A worn seal may let water out.', ROUND_NOTE, `inspectionId=${FAILED.id}`],
  ['report', `/reports/${COMPLETED_WORK.id}`, OWN, 'A quiet month may explain it.', REPORT_NOTE, `reportId=${COMPLETED_WORK.id}`],
])('a %s shows its notes with the facts behind them, also after explanations were turned off', async (_name, path, help, text, note, query) => {
  const api = onNotes(server());
  const { user } = await openApp(path, api);
  expect(await screen.findByRole('heading', TITLE)).toBeInTheDocument();
  expect(screen.getByText(help)).toBeInTheDocument();
  expect(screen.getByText(text)).toBeInTheDocument();
  expect(screen.getByText(note.writtenBy ? /^Bora Kaya accepted this on Dec 31, 2026/ : /^Accepted on Dec 31, 2026/)).toBeInTheDocument();
  expect(api.asked(INSIGHT_NOTES)).toEqual([query]);

  await user.click(screen.getByRole('button', { name: /^Facts behind the note of Dec 31, 2026/ }));
  const facts = within(await screen.findByRole('list', { name: 'Facts' })).getAllByRole('listitem').map(({ textContent }) => textContent);
  expect(facts).toEqual(note.facts.filter(({ key }) => key !== 'open').map((fact) => fact.text));
});

test('without a note the page says nothing about notes', async () => {
  const api = server();
  await openApp(METER, api);
  await waitFor(() => expect(api.sent(INSIGHT_NOTES)).toHaveLength(1));
  await waitFor(() => expect(screen.queryByRole('progressbar')).not.toBeInTheDocument());
  expect(screen.queryByRole('heading', TITLE)).not.toBeInTheDocument();
});

test('notes that cannot be read are an error, and the rest of the page stays', async () => {
  await openApp(METER, server({ [INSIGHT_NOTES]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('heading', { level: 1, name: 'Cold store temperature' })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Enter a reading' })).toBeInTheDocument();
});

test('a note is there at once after it was accepted', async () => {
  const api = onChangingRun(onInsights(server()), COLD_RUN);
  const { user, router } = await openApp(METER, api);
  await waitFor(() => expect(api.sent(INSIGHT_NOTES)).toHaveLength(1));
  expect(screen.queryByRole('heading', TITLE)).not.toBeInTheDocument();

  await router.navigate(`/insights/${COLD_RUN.id}`);
  await user.click(await screen.findByRole('button', { name: 'Accept as a note' }));
  await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Accept as a note' }));
  await user.click(await screen.findByRole('link', { name: 'Cold store temperature' }));
  expect(await screen.findByRole('heading', TITLE)).toBeInTheDocument();
  expect(screen.getByText(/^The door may have stood open\./)).toBeInTheDocument();
});
