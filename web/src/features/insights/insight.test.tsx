// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { COLD_RUN, onInsights, REPORT_RUN, ROUND_RUN, runRoute, WAITING_RUN } from '../../../test/insights';
import { FAILED, inspectionServer } from '../../../test/inspections';
import { SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';
import { NIGHT, TEAMS } from '../../../test/teams';

const ORG = `/orgs/${NORTH.id}`;
const LATER = { timeout: 6000 };
const pageOf = ({ id }: { id: string }) => `/insights/${id}`;
const server = (more: Record<string, Handler | Reply> = {}) => onInsights(onReportCatalogue(onMeasurements(new FakeApi({
  'GET /me': administrator({ permissions: [...WHOLE_ORGANIZATION, { permission: 'ViewReports', facilityIds: null }] }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  ...inspectionServer({ item: FAILED }).routes,
})))).on(more);
const textsOf = async (name: string) => within(await screen.findByRole('list', { name })).getAllByRole('listitem').map(({ textContent }) => textContent);
const NOTICE = 'Made by a machine, not checked';

test('facts and possible explanations stand apart, and the second part says in words that nobody has checked it', async () => {
  await openApp(pageOf(COLD_RUN), server());
  expect(await screen.findByRole('heading', { level: 1, name: 'Explanation' })).toBeInTheDocument();
  expect(await textsOf('Facts')).toEqual(COLD_RUN.facts.map(({ text }) => text));
  expect(await textsOf('Possible explanations')).toEqual(COLD_RUN.explanations);
  expect(screen.getByRole('heading', { level: 2, name: 'Facts' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 2, name: 'Possible explanations' })).toBeInTheDocument();
  expect(screen.getByText(NOTICE)).toBeInTheDocument();
  expect(screen.getByText(/^A machine made these from the facts above\. They can be wrong\./)).toBeInTheDocument();
});

test('the page names its source, its days, the unit, the model and the version of the instructions', async () => {
  await openApp(pageOf(COLD_RUN), server());
  expect(await screen.findByRole('link', { name: COLD_STORE.measurement.name })).toHaveAttribute('href', `/measurements/${COLD_STORE.measurement.id}`);
  expect(screen.getByText(/^Oct 2.*Dec 30, 2026$/)).toBeInTheDocument();
  expect(screen.getByText('°C')).toBeInTheDocument();
  expect(screen.getByText('model-7')).toBeInTheDocument();
  expect(screen.getByText('Version of the instructions')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Start a new explanation' }))
    .toHaveAttribute('href', `/insights/new?measurement=${COLD_STORE.measurement.id}&from=2026-10-02&to=2026-12-30`);
});

test('the run of a report leads back to the report with the same filter', async () => {
  await openApp(pageOf(REPORT_RUN), server());
  const query = `from=2026-12-06&to=2027-01-04&site=${SITE.id}&team=${NIGHT.id}&asset=${BOOSTER.id}`;
  expect(await screen.findByRole('link', { name: COMPLETED_WORK.name })).toHaveAttribute('href', `/reports/${COMPLETED_WORK.id}?${query}`);
  expect(screen.getByRole('link', { name: 'Start a new explanation' })).toHaveAttribute('href', `/insights/new?report=${COMPLETED_WORK.id}&${query}`);
  expect(await screen.findByText(NIGHT.name)).toBeInTheDocument();
});

test('a question without an answer is listed as unanswered and never as a fact', async () => {
  await openApp(pageOf(ROUND_RUN), server());
  expect(await textsOf('Questions without an answer')).toEqual(['Pressure']);
  expect((await textsOf('Facts')).join(' ')).not.toContain('Pressure');
  expect(await screen.findByRole('link', { name: FAILED.procedure.title })).toHaveAttribute('href', `/inspections/${FAILED.id}`);
});

test('a waiting run looks again by itself until the answer is there', async () => {
  let current = WAITING_RUN;
  await openApp(pageOf(WAITING_RUN), server({ [runRoute(WAITING_RUN)]: () => current }));
  expect(await screen.findByText('The explanation is being written. This page looks again by itself.')).toBeInTheDocument();
  expect(screen.queryByText(NOTICE)).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Start a new explanation' })).not.toBeInTheDocument();
  expect(await textsOf('Facts')).toHaveLength(WAITING_RUN.facts.length);

  current = { ...COLD_RUN, id: WAITING_RUN.id };
  expect(await screen.findByText(NOTICE, undefined, LATER)).toBeInTheDocument();
  expect(screen.queryByText(/^The explanation is being written/)).not.toBeInTheDocument();
  await waitFor(() => expect(document.querySelector('[data-astryx-live-region][aria-live="polite"]')).toHaveTextContent('The explanation is ready.'));
}, 10_000);

test.each([
  ['Failed', 'No explanation was made'],
  ['Refused', 'The answer was thrown away'],
  ['Off', 'Nothing was sent'],
  ['Withheld', 'Nothing was sent'],
] as const)('a run in the state %s says so in words and keeps its facts', async (state, title) => {
  const run = { ...COLD_RUN, state, refusal: state === 'Refused' ? 'UnknownNumber' as const : null, explanations: [], text: null };
  await openApp(pageOf(run), server({ [runRoute(run)]: () => run }));
  expect(await screen.findByText(title)).toBeInTheDocument();
  expect(await textsOf('Facts')).toHaveLength(run.facts.length);
  expect(screen.queryByRole('heading', { name: 'Possible explanations' })).not.toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Start a new explanation' })).toBeInTheDocument();
});

test.each([
  ['switched off', 409, 'insight.off', 'Explanations are switched off in this organization.'],
  ['of somebody else', 404, 'not_found', 'This item does not exist any more.'],
])('a run that is %s says so', async (_name, status, code, text) => {
  await openApp(pageOf(COLD_RUN), server({ [runRoute(COLD_RUN)]: () => problem(status, code) }));
  await expectAlert(text);
  await waitFor(() => expect(screen.queryByRole('heading', { level: 2 })).not.toBeInTheDocument());
});

test('a name of the filter that could not be read is not taken for a missing right', async () => {
  await openApp(pageOf(REPORT_RUN), server({
    [`GET ${ORG}/teams`]: () => problem(503, 'server.unavailable'), [`GET ${ORG}/assets/${BOOSTER.id}`]: () => problem(403, 'auth.forbidden'),
  }));
  expect(await screen.findByText('Chosen, but its name could not be read', undefined, LATER)).toBeInTheDocument();
  expect(screen.getByText('Chosen, but you cannot see its name')).toBeInTheDocument();
});
