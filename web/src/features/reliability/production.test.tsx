// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { EFFECTIVE, MORNING, PRODUCTION, riskAnswers, WITHDRAWN } from '../../../test/risks';
import type { Permission } from '../../api/session';

const READER: Permission[] = ['ViewAssets', 'ViewLocations'];
const MANAGER: Permission[] = [...READER, 'ViewReports', 'ManageAssets'];
const PAGE = `/assets/${BOOSTER.id}/production`;
const LIST = `GET ${PRODUCTION}`;
const CREATE = `POST ${PRODUCTION}`;
const WITHDRAW = `POST /orgs/${NORTH.id}/production-records/${MORNING.id}/withdraw`;
const FIGURES = `GET /orgs/${NORTH.id}/assets/${BOOSTER.id}/effectiveness`;

function production(more: Record<string, Handler | Reply> = {}, permissions = MANAGER) {
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
    ...riskAnswers(),
    ...more,
  });
}

afterEach(() => {
  vi.useRealTimers();
});

const without = (missing: typeof EFFECTIVE.figures.missing, records = 2): typeof EFFECTIVE => ({
  ...EFFECTIVE, records, figures: { availability: null, performance: null, quality: null, effectiveness: null, missing },
});

test('the four figures stand on the page when everything is known', async () => {
  await openApp(PAGE, production());

  expect(await screen.findByRole('heading', { level: 1, name: 'Production: Booster pump' })).toBeVisible();
  expect(await screen.findByText('Overall (OEE)')).toBeVisible();
  expect(['90%', '80%', '95%', '68%'].map((text) => screen.queryAllByText(text).length)).toEqual([1, 1, 1, 1]);
  expect(screen.queryByText(/above 100/)).toBeNull();
});

test('a missing part is named, and no figure is shown', async () => {
  await openApp(PAGE, production({ [FIGURES]: () => without(['GoodAmount', 'IdealRate']) }));

  expect(await screen.findByText('No figure can be worked out for these days. This is missing:')).toBeVisible();
  expect(screen.getByText('The good amount of each record')).toBeVisible();
  expect(screen.getByText('The ideal rate of each record')).toBeVisible();
  expect(screen.queryByText('Overall (OEE)')).toBeNull();
  expect(screen.queryByText(/\d\s*%/)).toBeNull();
});

test('days without a record say so instead of naming each part', async () => {
  await openApp(PAGE, production({ [FIGURES]: () => without(['PlannedTime', 'ProducedAmount', 'GoodAmount', 'IdealRate'], 0) }));

  expect(await screen.findByText('There are no production records in these days.')).toBeVisible();
  expect(screen.queryByText('The planned time of each record')).toBeNull();
});

test('a performance above 100 % stays as it is, with a hint to check the ideal rate', async () => {
  await openApp(PAGE, production({
    [FIGURES]: () => ({ ...EFFECTIVE, figures: { ...EFFECTIVE.figures, performance: 1.25 } }),
  }));

  expect(await screen.findByText('125%')).toBeVisible();
  expect(screen.getByText(/^The performance is above 100 %\. Check the ideal rate/)).toBeVisible();
});

test('the days of the address reach the server, and a wrong period says what is allowed', async () => {
  const server = production({ [FIGURES]: () => problem(400, 'validation.failed', { errors: { from: ['invalid'] } }) });
  await openApp(`${PAGE}?from=2025-01-01&to=2026-12-30`, server);

  await expectAlert('Choose a period of at most 366 days');
  const query = new URLSearchParams(server.asked(FIGURES).at(-1));
  expect([query.get('from'), query.get('to')]).toEqual(['2025-01-01', '2026-12-30']);
  expect(screen.queryByText('Overall (OEE)')).toBeNull();
});

test('an unknown amount is called unknown, and a withdrawn record keeps its reason', async () => {
  await openApp(PAGE, production());

  const table = within(await screen.findByRole('table', { name: 'Production records' }));
  expect(table.getByText('1,140 pieces')).toBeVisible();
  expect(table.getAllByText('Unknown')).toHaveLength(2);
  expect(table.getByText('Withdrawn')).toBeVisible();
  expect(table.getByText(WITHDRAWN.withdrawalReason ?? '')).toBeVisible();
  expect(table.getAllByRole('button', { name: /^Actions for / })).toHaveLength(1);
});

const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
type Dialog = Awaited<ReturnType<typeof dialogOf>>;

async function enterTime(user: UserEvent, dialog: Dialog, name: RegExp, time: string) {
  const input = dialog.getByRole('textbox', { name });
  await user.clear(input);
  await user.type(input, time);
  await user.tab();
}

test('an empty amount is sent as unknown, never as zero', async () => {
  vi.useFakeTimers({ toFake: ['Date'], now: Date.parse('2027-01-04T09:00:00Z') });
  const server = production({ [CREATE]: () => MORNING });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Record production' }));
  const dialog = await dialogOf('Record production');
  expect(dialog.getByText('Leave an amount empty when nobody knows it. An empty amount is not zero.')).toBeVisible();
  await enterTime(user, dialog, /^Start time/, '8:00 AM');
  await enterTime(user, dialog, /^End time/, '11:00 AM');
  await user.type(dialog.getByRole('spinbutton', { name: /^Produced/ }), '300');
  await user.tab();
  // Nobody can add amounts without knowing what they count.
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(server.sent(CREATE)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Unit/ }), ' pieces ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(CREATE)).toEqual([{
    startedAt: '2027-01-04T05:00:00.000Z', endedAt: '2027-01-04T08:00:00.000Z', plannedMinutes: null, produced: 300, good: null, idealPerHour: null,
    unit: 'pieces',
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Record production' })).toBeNull());
});

test('an amount that cannot be read stops the record instead of becoming unknown', async () => {
  vi.useFakeTimers({ toFake: ['Date'], now: Date.parse('2027-01-04T09:00:00Z') });
  const server = production({ [CREATE]: () => MORNING });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Record production' }));
  const dialog = await dialogOf('Record production');
  await enterTime(user, dialog, /^Start time/, '8:00 AM');
  await enterTime(user, dialog, /^End time/, '11:00 AM');
  await user.type(dialog.getByRole('textbox', { name: /^Unit/ }), 'pieces');
  const produced = dialog.getByRole('spinbutton', { name: /^Produced/ });
  await user.type(produced, '3e');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(produced).toBeInvalid());
  expect(server.sent(CREATE)).toEqual([]);

  await user.clear(produced);
  await user.type(produced, '300');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ produced: 300 })]));
});

test('withdrawing needs a reason, reads the figures again and leads to the title', async () => {
  let records = [MORNING, WITHDRAWN];
  const server = production({
    [LIST]: () => ({ items: records, total: records.length }),
    [WITHDRAW]: () => {
      const gone = { ...MORNING, withdrawnAt: '2026-12-30T12:00:00Z', withdrawalReason: 'Counted twice', version: 2 };
      records = [gone, WITHDRAWN];
      return gone;
    },
  });
  const { user } = await openApp(PAGE, server);
  const trigger = await screen.findByRole('button', { name: /^Actions for / });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: 'Withdraw', hidden: true }));
  const dialog = await dialogOf('Withdraw the record');
  await user.click(dialog.getByRole('button', { name: 'Withdraw' }));
  expect(server.sent(WITHDRAW)).toEqual([]);

  const read = server.asked(FIGURES).length;
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Counted twice');
  await user.click(dialog.getByRole('button', { name: 'Withdraw' }));
  expect(await screen.findByText('Counted twice')).toBeVisible();
  expect(server.sent(WITHDRAW)).toEqual([{ version: MORNING.version, reason: 'Counted twice' }]);
  await waitFor(() => expect(server.asked(FIGURES).length).toBeGreaterThan(read));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Withdraw the record' })).toBeNull());
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a person without reports is told why the figures are missing, and nobody asks for them', async () => {
  const server = production({}, READER);
  await openApp(PAGE, server);

  expect(await screen.findByText('You may not see reports here, so the effectiveness is not shown.')).toBeVisible();
  expect(await screen.findByRole('table', { name: 'Production records' })).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Record production|Actions for)/ })).toBeNull();
  expect(server.asked(FIGURES)).toEqual([]);
});

test('an asset without records says so', async () => {
  await openApp(PAGE, production({ [LIST]: () => ({ items: [], total: 0 }) }));

  expect(await screen.findByText('No production has been recorded yet.')).toBeVisible();
});
