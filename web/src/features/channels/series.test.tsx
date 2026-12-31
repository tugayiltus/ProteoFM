// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { CHANNELS, COLD_SERIES, COUNTING, CYCLES_SERIES, ENERGY, onChannels, SILENT } from '../../../test/channels';
import { FakeApi, problem } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { CYCLES, METERS, onMeters } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import en from '../../i18n/locales/en.json';

const TECHNICIAN = ['ViewLocations', 'ViewAssets'] as const;
const PERIOD = 'from=2026-12-11&to=2026-12-13';
const SERIES = `GET ${METERS}/${CYCLES.meter.id}/series`;
const ENERGY_ROUTE = `GET /orgs/${NORTH.id}/energy`;

const serverFor = (permissions: readonly (typeof TECHNICIAN)[number][] = TECHNICIAN) => onChannels(onMeasurements(onMeters(new FakeApi({
  'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))));

type App = Awaited<ReturnType<typeof openApp>>;
const choose = async ({ user }: App, name: RegExp, option: string) => {
  const field = await screen.findByRole('combobox', { name });
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name: option, hidden: true }));
};

test('a gap has no use, is named in the table and is never shown as zero', async () => {
  const server = serverFor().on({ [SERIES]: () => CYCLES_SERIES });
  await openApp(`/meters/${CYCLES.meter.id}?${PERIOD}`, server);
  const table = within(await screen.findByRole('table', { name: 'Values of the chart' }));
  const [, first, gap, estimated] = table.getAllByRole('row');
  expect(first).toHaveTextContent('200 cycles');
  expect(gap).toHaveTextContent('No value');
  expect(gap).toHaveTextContent('Gap of 1 day');
  expect(gap).not.toHaveTextContent('0 cycles');
  expect(estimated).toHaveTextContent('Gap of 4 hours, partly estimated, 2 uncertain values, 1 bad value left out, 1 lower value left out');
  expect(screen.getByText('Use in this period: 300 cycles')).toBeInTheDocument();
  expect(screen.getByText('Used inside gaps, in no hour or day: 80 cycles')).toBeInTheDocument();
  expect(screen.getByText('The values are incomplete. The real use can be higher.')).toBeInTheDocument();
  expect(screen.getByRole('img', { name: 'Chart of Pump cycles. The table below has the same values.' })).toBeInTheDocument();
  expect(server.asked(SERIES).at(-1)).toContain(`${PERIOD}&step=Day`);
});

test('the days begin in the time zone of the site', async () => {
  const inTokyo = { ...CYCLES_SERIES, timeZone: 'Asia/Tokyo' };
  await openApp(`/meters/${CYCLES.meter.id}?${PERIOD}`, serverFor().on({ [SERIES]: () => inTokyo }));
  expect(await screen.findByText('Times of the site, Asia/Tokyo')).toBeInTheDocument();
  const table = within(screen.getByRole('table', { name: 'Values of the chart' }));
  // 21:00 in UTC is 06:00 of the next day in Tokyo.
  expect(table.getAllByRole('row')[1]).toHaveTextContent(/11.*6:00/);
});

test('the step stands in the address', async () => {
  const server = serverFor().on({ [SERIES]: () => CYCLES_SERIES });
  const app = await openApp(`/meters/${CYCLES.meter.id}?${PERIOD}`, server);
  await choose(app, /^For each/, 'Hour');
  await waitFor(() => expect(app.address()).toContain('step=Hour'));
  await waitFor(() => expect(server.asked(SERIES).at(-1)).toContain('step=Hour'));
});

test('a measurement shows the average, the lowest and the highest value', async () => {
  const channels = { items: [SILENT.channel], total: 1 };
  const path = `${METERS}/${COLD_STORE.measurement.id}/series`;
  const server = serverFor().on({ [`GET ${CHANNELS}`]: () => channels, [`GET ${path}`]: () => COLD_SERIES });
  await openApp(`/measurements/${COLD_STORE.measurement.id}?${PERIOD}`, server);
  const table = within(await screen.findByRole('table', { name: 'Values of the chart' }));
  const row = table.getAllByRole('row')[1];
  expect(row).toHaveTextContent('4 °C');
  expect(row).toHaveTextContent('2 °C');
  expect(row).toHaveTextContent('6 °C');
  expect(screen.getByText('The values are complete.')).toBeInTheDocument();
});

test('a meter without a channel has no course to show', async () => {
  const server = serverFor().on({ [`GET ${CHANNELS}`]: () => ({ items: [], total: 0 }) });
  await openApp(`/meters/${CYCLES.meter.id}`, server);
  expect(await screen.findByRole('heading', { level: 1, name: 'Pump cycles' })).toBeInTheDocument();
  await waitFor(() => expect(server.asked(`GET ${CHANNELS}`).at(-1)).toContain(`meterId=${CYCLES.meter.id}`));
  expect(screen.queryByRole('heading', { name: 'Course of the values' })).not.toBeInTheDocument();
  expect(server.asked(SERIES)).toEqual([]);
});

test('a period that is too long is refused in words, and the days stay', async () => {
  const server = serverFor().on({ [SERIES]: () => problem(422, 'channel.range', { errors: { to: ['channel.range'] } }) });
  const app = await openApp(`/meters/${CYCLES.meter.id}?from=2025-01-01&to=2026-12-13`, server);
  await expectAlert(en.problem.channel_range);
  expect(screen.queryByRole('table', { name: 'Values of the chart' })).not.toBeInTheDocument();
  expect(app.address()).toContain('from=2025-01-01');
});

test('energy names submeters and says that they are not in the total of the site', async () => {
  const server = serverFor().on({ [ENERGY_ROUTE]: () => ENERGY });
  await openApp('/energy?from=2026-12-01&to=2026-12-07', server);
  const sites = within(await screen.findByRole('table', { name: 'By site' }));
  const [, main, other] = sites.getAllByRole('row');
  expect(main).toHaveTextContent(SITE.name);
  expect(main).toHaveTextContent('1,200 kWh');
  expect(main).toHaveTextContent('Complete');
  expect(other).toHaveTextContent('50 kWh');
  expect(other).toHaveTextContent('Incomplete');
  expect(other).toHaveTextContent('Gap of 2 hours');
  expect(screen.getByText(/^Submeters are not in these totals/)).toBeInTheDocument();
  const submeter = within(screen.getByRole('table', { name: 'By asset' })).getAllByRole('row')[1];
  expect(submeter).toHaveTextContent(COUNTING.channel.meter.asset?.name ?? 'no asset');
  expect(submeter).toHaveTextContent('Submeter, not in the total of the site');
  expect(server.asked(ENERGY_ROUTE).at(-1)).toContain('from=2026-12-01&to=2026-12-07');
});

test('the site of the address limits the energy, and nothing says so', async () => {
  const server = serverFor().on({ [ENERGY_ROUTE]: () => ({ ...ENERGY, facilities: [], assets: [] }) });
  await openApp(`/energy?site=${OTHER_SITE.id}`, server);
  expect(await screen.findByText('No energy values in this period.')).toBeInTheDocument();
  expect(server.asked(ENERGY_ROUTE).at(-1)).toContain(`facilityId=${OTHER_SITE.id}`);
});

test('energy without the right says so', async () => {
  await openApp('/energy', serverFor().on({ [ENERGY_ROUTE]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a saved reading reads the course of the meter again', async () => {
  const save = `POST ${METERS}/${CYCLES.meter.id}/readings`;
  let series = CYCLES_SERIES;
  const server = serverFor().on({
    [SERIES]: () => series,
    [save]: () => {
      series = { ...CYCLES_SERIES, use: 450 };
      return CYCLES;
    },
  });
  const app = await openApp(`/meters/${CYCLES.meter.id}?${PERIOD}`, server);
  await screen.findByRole('table', { name: 'Values of the chart' });
  const before = server.asked(SERIES).length;
  await app.user.click(screen.getByRole('button', { name: 'Enter a reading' }));
  const dialog = within(await screen.findByRole('dialog'));
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Reading/ }), '41100');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(save)).toHaveLength(1));
  await waitFor(() => expect(server.asked(SERIES).length).toBeGreaterThan(before));
  expect(await screen.findByText('Use in this period: 450 cycles')).toBeInTheDocument();
});

test('a chart drops no day: the row of a gap is there for the chart too', async () => {
  await openApp(`/meters/${CYCLES.meter.id}?${PERIOD}`, serverFor().on({ [SERIES]: () => CYCLES_SERIES }));
  // The chart of the readings on the same page has a longer name.
  const chart = await screen.findByRole('img', { name: 'Chart of Pump cycles. The table below has the same values.' });
  const titles = [...chart.querySelectorAll('title')].map((title) => title.textContent);
  expect(titles).toHaveLength(CYCLES_SERIES.parts.length);
  expect(titles[1]).toContain('Gap of 1 day');
  // Two days have a use and so a bar, and two have a gap.
  expect(chart.querySelectorAll('rect[fill^="url("]')).toHaveLength(2);
  expect(chart.querySelectorAll('rect[rx]')).toHaveLength(2);
});
