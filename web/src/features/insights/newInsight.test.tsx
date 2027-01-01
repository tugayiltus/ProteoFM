// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { ASSISTANCE, ASSISTANCE_ON } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import {
  COLD_ORDER, COLD_PREVIEW, INSIGHT_PREVIEW, INSIGHT_START, INSIGHT_SWITCH, INSIGHTS, onInsights, REPORT_ORDER, ROUND_ORDER,
} from '../../../test/insights';
import { FAILED, inspectionServer } from '../../../test/inspections';
import { SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { COMPLETED_WORK, onReportCatalogue } from '../../../test/reportCatalogue';
import { NIGHT, TEAMS } from '../../../test/teams';

const ORG = `/orgs/${NORTH.id}`;
const RUN = '0199b3a0-0000-7000-8000-0000000f7001';
const METER = COLD_STORE.measurement.id;
const COLD_PAGE = `/insights/new?measurement=${METER}`;
const REPORT_QUERY = `from=2026-12-06&to=2027-01-04&site=${SITE.id}&team=${NIGHT.id}&asset=${BOOSTER.id}`;
const EXPLAIN = { name: 'Look for explanations' };
const SEND = { name: 'Send and look for explanations' };

const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders', 'ViewReports'] as const;
const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);
const server = (more: Record<string, Handler | Reply> = {}) => onInsights(onReportCatalogue(onMeasurements(new FakeApi({
  'GET /me': may(PLANNER),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  ...inspectionServer({ item: FAILED }).routes,
})))).on(more);

const send = () => screen.findByRole('button', SEND);
const factsOf = async (name: string) => within(await screen.findByRole('list', { name })).getAllByRole('listitem').map(({ textContent }) => textContent);

test('the days that a person chose at a measurement go along to the preview', async () => {
  const { user } = await openApp(`/measurements/${METER}`, server());
  const link = await screen.findByRole('link', EXPLAIN);
  await user.type(screen.getByLabelText(/^Read from/), '2026-12-01{Enter}');
  await waitFor(() => expect(link).toHaveAttribute('href', `${COLD_PAGE}&from=2026-12-01`));
  await user.type(screen.getByLabelText(/^Read until/), '2026-12-15{Enter}');
  await waitFor(() => expect(link).toHaveAttribute('href', `${COLD_PAGE}&from=2026-12-01&to=2026-12-15`));
});

test('a measurement leads to the preview with its days, and only the second button sends anything', async () => {
  const api = server({ [INSIGHT_START]: () => Response.json({ id: RUN }, { status: 201 }) });
  const { user, address } = await openApp(`/measurements/${METER}`, api);
  const link = await screen.findByRole('link', EXPLAIN);
  // Nobody chose a day here, so the server takes its usual period and the preview names the days.
  expect(link).toHaveAttribute('href', COLD_PAGE);
  expect(api.sent(INSIGHT_PREVIEW)).toEqual([]);
  await user.click(link);

  expect(await screen.findByRole('heading', { level: 1, name: 'What would be sent' })).toBeInTheDocument();
  expect(await screen.findByText('Nothing has been sent yet. Read the data first. Only the button at the end sends it.')).toBeInTheDocument();
  expect(await factsOf('Facts')).toEqual(COLD_PREVIEW.facts.map(({ text }) => text));
  expect(screen.getByText(/^Name possible explanations for these facts\./)).toHaveTextContent(COLD_PREVIEW.prompt.replaceAll('\n', ' '));
  expect(screen.getByText('°C')).toBeInTheDocument();
  expect(screen.getByText(/^Oct 2.*Dec 30, 2026$/)).toBeInTheDocument();
  expect(screen.getByText(/^Dec 31, 2026/)).toBeInTheDocument();
  expect(await screen.findByRole('link', { name: 'Cold store temperature' })).toHaveAttribute('href', `/measurements/${METER}`);
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
  expect(api.sent(INSIGHT_START)).toEqual([]);

  await user.click(await send());
  await waitFor(() => expect(address()).toBe(`/insights/${RUN}`));
  const [order] = api.sent(INSIGHT_PREVIEW);
  expect(order).toMatchObject(COLD_ORDER);
  expect(api.sent(INSIGHT_START)).toEqual([{ order, digest: COLD_PREVIEW.digest }]);
});

test('a report is explained with the filter that the person sees', async () => {
  const api = server();
  const { user } = await openApp(`/reports/${COMPLETED_WORK.id}?${REPORT_QUERY}`, api);
  await user.click(await screen.findByRole('link', EXPLAIN));

  expect(await screen.findByRole('link', { name: COMPLETED_WORK.name })).toHaveAttribute('href', `/reports/${COMPLETED_WORK.id}?${REPORT_QUERY}`);
  expect(api.sent(INSIGHT_PREVIEW)).toEqual([REPORT_ORDER]);
  expect(await screen.findByText(NIGHT.name)).toBeInTheDocument();
  expect(await screen.findByText(SITE.name)).toBeInTheDocument();
  expect(await screen.findByText(new RegExp(BOOSTER.name))).toBeInTheDocument();
});

test('a report without a choice says that it covers everything, and a hidden choice says so', async () => {
  const open = await openApp(`/insights/new?report=${COMPLETED_WORK.id}`, server());
  expect(await screen.findByText('None. It covers everything that you may see.')).toBeInTheDocument();
  open.unmount();

  await openApp(`/insights/new?report=${COMPLETED_WORK.id}&team=${NIGHT.id}`, server({ 'GET /me': may(['ViewReports']) }));
  expect(await screen.findByText('Chosen, but you cannot see its name')).toBeInTheDocument();
});

test('an inspection lists what nobody has answered apart from the facts', async () => {
  const api = server();
  const { user } = await openApp(`/inspections/${FAILED.id}`, api);
  await user.click(await screen.findByRole('link', EXPLAIN));

  expect(await factsOf('Facts')).toEqual(['Questions: 4', 'Failed: Does the pump leak?']);
  expect(await factsOf('Questions without an answer')).toEqual(['Pressure']);
  expect(screen.getByText('Nobody has answered these. They do not count as done, and no machine answers them.')).toBeInTheDocument();
  expect(api.sent(INSIGHT_PREVIEW)).toEqual([ROUND_ORDER]);
});

test.each([
  ['too little data', { isEnough: false }, 'There is too little data for an explanation'],
  ['sensitive data', { state: 'Withheld' as const }, 'This data stays here'],
])('%s cannot be sent, and the page says why', async (_name, more, title) => {
  await openApp(COLD_PAGE, server({ [INSIGHT_PREVIEW]: () => ({ ...COLD_PREVIEW, ...more }) }));
  expect(await screen.findByText(title)).toBeInTheDocument();
  expect(await factsOf('Facts')).toHaveLength(COLD_PREVIEW.facts.length);
  expect(screen.queryByRole('button', SEND)).not.toBeInTheDocument();
});

test('data that has changed since is read again before it is sent', async () => {
  let isNew = false;
  const next = { ...COLD_PREVIEW, facts: [{ ...COLD_PREVIEW.facts[0], text: 'Readings that count: 13' }], digest: 'digest-2' };
  const api = server({
    [INSIGHT_PREVIEW]: () => (isNew ? next : COLD_PREVIEW),
    [INSIGHT_START]: () => (isNew ? Response.json({ id: RUN }, { status: 201 }) : problem(409, 'insight.source_changed')),
  });
  const { user, address } = await openApp(COLD_PAGE, api);
  await user.click(await send());
  await expectAlert('The data has changed since you read it here. Nothing was sent.');
  expect(screen.queryByRole('button', SEND)).not.toBeInTheDocument();

  isNew = true;
  await user.click(screen.getByRole('button', { name: 'Read the data again' }));
  expect(await send()).toBeInTheDocument();
  expect(await factsOf('Facts')).toEqual(['Readings that count: 13']);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
  await user.click(await send());
  await waitFor(() => expect(address()).toBe(`/insights/${RUN}`));
  expect(api.sent(INSIGHT_START).at(-1)).toMatchObject({ digest: 'digest-2' });
});

test('a try that is repeated after a lost connection opens the run of the first one', async () => {
  let isLost = true;
  const api = server({
    [INSIGHT_START]: () => {
      if (isLost) {
        throw new TypeError('Failed to fetch');
      }

      return problem(409, 'idempotency.replayed', {}, { Location: `/api/v1${INSIGHTS}/${RUN}` });
    },
  });
  const { user, address } = await openApp(COLD_PAGE, api);
  await user.click(await send());
  await screen.findByText(/^It is not certain that this was saved/);
  isLost = false;
  await user.click(await send());
  await waitFor(() => expect(address()).toBe(`/insights/${RUN}`));
  const keys = api.calls.filter(({ route }) => route === INSIGHT_START).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(new Set(keys).size).toBe(1);
});

test('an address without a source says where to begin', async () => {
  const api = server();
  await openApp('/insights/new', api);
  expect(await screen.findByRole('heading', { level: 2, name: 'Nothing is chosen' })).toBeInTheDocument();
  expect(api.sent(INSIGHT_PREVIEW)).toEqual([]);
});

test.each([
  ['auth.forbidden', 403, 'You are not allowed to do this.'],
  ['insight.off', 409, 'Explanations are switched off in this organization.'],
  ['insight.too_large', 409, 'There is too much data. Choose a shorter period.'],
])('%s is said in words, and nothing can be sent', async (code, status, text) => {
  await openApp(COLD_PAGE, server({ [INSIGHT_PREVIEW]: () => problem(status, code) }));
  await expectAlert(text);
  expect(screen.queryByRole('button', SEND)).not.toBeInTheDocument();
});

const PLACES = [
  ['measurement', `/measurements/${METER}`, COLD_STORE.measurement.name],
  ['report', `/reports/${COMPLETED_WORK.id}`, COMPLETED_WORK.name],
  ['inspection', `/inspections/${FAILED.id}`, FAILED.procedure.title],
] as const;

test.each(PLACES)('while explanations are off, a %s does not offer them', async (_name, path, title) => {
  const api = server({ [INSIGHT_SWITCH]: () => problem(409, 'insight.off') });
  await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: title });
  await waitFor(() => expect(api.sent(INSIGHT_SWITCH)).toHaveLength(1));
  expect(screen.queryByRole('link', EXPLAIN)).not.toBeInTheDocument();
  expect(alertText()).toBe('');
});

test.each([PLACES[0], PLACES[2]])('without the right to plan work, a %s does not offer explanations', async (_name, path, title) => {
  const api = server({ 'GET /me': may(['ViewLocations', 'ViewAssets', 'ViewWorkOrders']) });
  await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: title });
  await waitFor(() => expect(screen.queryByRole('progressbar')).not.toBeInTheDocument());
  expect(screen.queryByRole('link', EXPLAIN)).not.toBeInTheDocument();
  expect(api.sent(INSIGHT_SWITCH)).toEqual([]);
});

test('the action is there as soon as the settings turn explanations on', async () => {
  let isOn = false;
  const settings = () => ({ ...ASSISTANCE_ON, explains: isOn });
  const api = server({
    'GET /me': account({ permissions: [...PLANNER, 'ManageOrgSettings' as const].map((permission) => ({ permission, facilityIds: null })) }),
    [INSIGHT_SWITCH]: () => (isOn ? problem(404, 'not_found') : problem(409, 'insight.off')),
    [`GET ${ASSISTANCE}`]: settings,
    [`PUT ${ASSISTANCE}`]: () => {
      isOn = true;
      return settings();
    },
  });
  const { user, router } = await openApp(`/reports/${COMPLETED_WORK.id}`, api);
  await waitFor(() => expect(api.sent(INSIGHT_SWITCH)).toHaveLength(1));
  expect(screen.queryByRole('link', EXPLAIN)).not.toBeInTheDocument();

  await router.navigate('/settings/assistance');
  await user.click(await screen.findByRole('checkbox', { name: 'Offer possible explanations' }));
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await screen.findByText('Your changes are saved.');
  await router.navigate(`/reports/${COMPLETED_WORK.id}`);
  expect(await screen.findByRole('link', EXPLAIN)).toBeInTheDocument();
});
