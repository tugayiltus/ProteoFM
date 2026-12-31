// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, MOTOR } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { REVIEW, reviewRoute, riskAnswers, WARM } from '../../../test/risks';
import type { Permission } from '../../api/session';

const READER: Permission[] = ['ViewAssets', 'ViewLocations'];
const MANAGER: Permission[] = [...READER, 'ViewReports'];
const PUMP_PAGE = `/assets/${BOOSTER.id}/health`;
const CHECK = 'Check against the past: Unusual sensor values';

function health(more: Record<string, Handler | Reply> = {}, permissions = MANAGER) {
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
    [`GET /orgs/${NORTH.id}/assets/${MOTOR.id}`]: () => MOTOR,
    ...riskAnswers(),
    ...more,
  });
}

/** The number beside a name in one table of the check. */
async function countOf(table: string, name: string) {
  const row = within(await screen.findByRole('table', { name: table })).getByText(name).closest('tr');
  return within(row as HTMLElement).getAllByRole('cell')[1];
}

test('the assessment stands beside its reasons and the open risks', async () => {
  await openApp(PUMP_PAGE, health());

  expect(await screen.findByRole('heading', { level: 1, name: 'Health: Booster pump' })).toBeVisible();
  expect(await screen.findByText('Watch it')).toBeVisible();
  expect(screen.getByText('Stands out')).toBeVisible();
  expect(screen.getByText('Nothing stands out')).toBeVisible();
  expect(screen.getByRole('table', { name: 'Reasons: Unusual sensor values' })).toHaveTextContent('71.5 degC');
  expect(screen.getByRole('link', { name: 'Unusual sensor values' })).toHaveAttribute('href', `/reliability/risks/${WARM.id}`);
});

test('a silent stretch of a sensor is drawn as a gap and called unknown', async () => {
  await openApp(PUMP_PAGE, health());

  expect(await screen.findByRole('img', { name: 'Sensor 1: 5 hr of 24 hr without values, unknown' })).toBeVisible();
  expect(screen.getByText('Unknown, not normal')).toBeVisible();
});

test('with too little data there is no assessment, and the page says why', async () => {
  await openApp(`/assets/${MOTOR.id}/health`, health());

  expect(await screen.findByText(/^There is too little data for an assessment\./)).toBeVisible();
  expect(screen.getByText('No sensor of this asset sends values.')).toBeVisible();
  expect(screen.getByText('Too few failures are recorded for a comparison.')).toBeVisible();
  expect(screen.getAllByText('Not known')).toHaveLength(2);
  expect(screen.getByText('No value has arrived yet')).toBeVisible();
  for (const word of ['Good', 'Watch it', 'Poor', 'Nothing stands out']) {
    expect(screen.queryByText(word)).not.toBeInTheDocument();
  }
});

test('the check against the past counts false alarms and missed failures and makes no rate', async () => {
  await openApp(PUMP_PAGE, health());

  expect(await countOf(CHECK, 'False alarms')).toHaveTextContent(/^3$/);
  expect(await countOf(CHECK, 'Missed failures')).toHaveTextContent(/^2$/);
  expect(screen.getAllByText(/^There are too few failures in this period to judge the method\./)).toHaveLength(1);
  expect(document.body).not.toHaveTextContent('%');
});

test('the days of the check go from the address to the server', async () => {
  const api = health();
  await openApp(`${PUMP_PAGE}?from=2026-10-01&to=2026-12-01`, api);

  await waitFor(() => expect(api.asked(reviewRoute(BOOSTER.id)).at(-1)).toContain('from=2026-10-01&to=2026-12-01'));
});

test('a period that the server refuses is explained, and the health stays', async () => {
  await openApp(`${PUMP_PAGE}?from=2020-01-01&to=2026-12-01`, health({
    [reviewRoute(BOOSTER.id)]: () => problem(400, 'validation.failed', { errors: { from: ['invalid'] } }),
  }));

  await expectAlert('Choose a period of at most 366 days');
  expect(screen.getByText('Watch it')).toBeVisible();
});

test('without the right to reports there is no check and no question for it', async () => {
  const api = health({ [reviewRoute(BOOSTER.id)]: () => REVIEW }, READER);
  await openApp(PUMP_PAGE, api);

  expect(await screen.findByText('Watch it')).toBeVisible();
  expect(screen.queryByRole('heading', { name: 'Check against the past' })).not.toBeInTheDocument();
  expect(api.asked(reviewRoute(BOOSTER.id))).toHaveLength(0);
});
