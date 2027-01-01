// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onParts, SMALL_SEAL } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import {
  BUYING, COMPARED, COMPARISONS, EXPIRED_OFFER, OFFERS, onPurchases, PACK_OFFER, PUMP_OFFER, SINGLE_OFFER,
} from '../../../test/purchasing';
import { chooseEntry, rowOf } from '../../../test/queries';
import { PUMP_CARE } from '../../../test/vendors';

const COMPARE_PAGE = `/purchasing/comparison?site=${SITE.id}&part=${SMALL_SEAL.id}&quantity=10`;
const SEAL = `${SMALL_SEAL.sku} · ${SMALL_SEAL.name}`;

const purchases = (more: Record<string, Handler | Reply> = {}, permissions: typeof BUYING = BUYING) => onPurchases(onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const line = (number: number) => within(screen.getByRole('group', { name: `Line ${number}` }));
const fill = async ({ user }: App, number: number, values: Record<string, string>) => {
  for (const [name, value] of Object.entries(values)) {
    await user.type(line(number).getByLabelText(new RegExp(`^${name}`)), value);
  }
};

test('a pack of ten and a single one are compared by the price of one unit', async () => {
  const server = purchases();
  await openApp(COMPARE_PAGE, server);
  const pack = await rowOf('Pump Care');
  expect(pack.getByText('Rank 1')).toBeVisible();
  expect(pack.getByText('TRY 90.00')).toBeVisible();
  expect(pack.getByText('TRY 1,080.00 with tax')).toBeVisible();
  expect(pack.getByText('TRY 900.00 without tax')).toBeVisible();
  expect(pack.getByText('In 3 days')).toBeVisible();
  const table = within(screen.getByRole('table', { name: 'Offers of the vendors' }));
  expect(table.getByText('TRY 95.00')).toBeVisible();
  expect(table.getByText('Rank 2')).toBeVisible();
  const asked = server.asked(`GET ${COMPARISONS}`)[0];
  expect(asked).toContain(`facilityId=${SITE.id}`);
  expect(asked).toContain(`partId=${SMALL_SEAL.id}`);
  expect(asked).toContain('quantity=10');
});

test('an expired offer has no rank and says that it cannot be ordered', async () => {
  await openApp(COMPARE_PAGE, purchases({ [`GET ${COMPARISONS}`]: () => ({ ...COMPARED, offers: [EXPIRED_OFFER] }) }));
  const old = await rowOf(EXPIRED_OFFER.vendor.name);
  expect(old.getByText('Expired, cannot be ordered')).toBeVisible();
  expect(old.queryByText(/^Rank/)).toBeNull();
});

test('currencies without a rate are not ranked, and the page says why', async () => {
  const offers = [{ ...PACK_OFFER, rank: null }, { ...SINGLE_OFFER, rank: null, currency: 'EUR' }];
  await openApp(COMPARE_PAGE, purchases({ [`GET ${COMPARISONS}`]: () => ({ ...COMPARED, isRanked: false, offers }) }));
  expect(await screen.findByText('The offers are not ranked')).toBeVisible();
  expect(screen.getByText(/there is no exchange rate/)).toBeVisible();
  expect(screen.getByText('€95.00')).toBeVisible();
  expect(screen.queryByText(/^Rank/)).toBeNull();
});

test('a quantity that cannot be read asks the server nothing', async () => {
  const server = purchases();
  const app = await openApp(COMPARE_PAGE, server);
  await rowOf('Pump Care');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Quantity/ }), 'ten', { initialSelectionStart: 0, initialSelectionEnd: 2 });
  await app.user.tab();
  await press(app, 'Compare');
  expect(await screen.findByText('Enter a number.')).toBeVisible();
  expect(server.asked(`GET ${COMPARISONS}`)).toHaveLength(1);
});

test('an offer is withdrawn after a question and leaves the list', async () => {
  let items = [PUMP_OFFER];
  // An answer at once would come before the page is drawn as busy, which no real network does.
  let answer = () => {};
  const isAnswered = new Promise<void>((resolve) => { answer = resolve; });
  const route = `POST ${OFFERS}/${PUMP_OFFER.id}/withdraw`;
  const server = purchases({
    [`GET ${OFFERS}`]: () => ({ items, total: items.length }),
    [route]: async () => {
      await isAnswered;
      items = [];
      return PUMP_OFFER;
    },
  });
  const app = await openApp('/purchasing/offers', server);
  expect((await rowOf('Pump Care')).getByText('TRY 900.00 for 10 pcs')).toBeVisible();
  await press(app, 'Withdraw the offer of Pump Care');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: /^Withdraw/ }));
  const question = within(screen.getByRole('alertdialog'));
  await waitFor(() => expect(question.getByRole('button', { name: /^Withdraw/ })).toHaveAttribute('aria-busy', 'true'));
  answer();
  expect(await screen.findByText('No offers')).toBeVisible();
  expect(server.sent(route)).toEqual([{ version: PUMP_OFFER.version }]);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

/** Fills in everything but the lines. */
const startOffer = async (server: FakeApi) => {
  const app = await openApp('/purchasing/offers/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Vendor/ }), 'Pump Care');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  for (const [name, day] of [['Valid from', '2027-01-01{Enter}'], ['Valid until', '2027-02-28{Enter}']] as const) {
    await app.user.type(screen.getByLabelText(new RegExp(`^${name}`)), day);
  }
  await chooseEntry(app.user, line(1).getByRole('combobox', { name: /^Part/ }), SEAL);
  await fill(app, 1, { 'Units in a pack': '10', 'Price of a pack': '900', 'Tax rate': '20', 'Code at the vendor': 'PC-25' });
  return app;
};

test('an offer is added with the price of its line', async () => {
  const server = purchases({ [`POST ${OFFERS}`]: () => PUMP_OFFER });
  const app = await startOffer(server);
  await press(app, 'Save');
  await waitFor(() => expect(app.address()).toBe('/purchasing/offers'));
  expect(server.sent(`POST ${OFFERS}`)).toEqual([{
    vendorId: PUMP_CARE.id, reference: null, currency: 'TRY', validFrom: '2027-01-01', validUntil: '2027-02-28',
    lines: [{
      partId: SMALL_SEAL.id,
      price: { packSize: 10, packPrice: 900, discountPercent: 0, taxPercent: 20, carriage: 0, deliveryDays: null, vendorCode: 'PC-25' },
    }],
  }]);
});

test('an error of the server stands beside the field of its line, also after a line was taken away', async () => {
  const server = purchases({
    [`POST ${OFFERS}`]: () => problem(400, 'validation.failed', { errors: { 'lines[1].vendorCode': ['purchase.vendor_code_repeated'] } }),
  });
  const app = await startOffer(server);
  await press(app, 'Add a line');
  await press(app, 'Add a line');
  await press(app, 'Remove line 2');
  expect(screen.getByRole('button', { name: 'Add a line' })).toHaveFocus();
  await chooseEntry(app.user, line(2).getByRole('combobox', { name: /^Part/ }), SEAL);
  await fill(app, 2, { 'Units in a pack': '1', 'Price of a pack': '95', 'Tax rate': '20', 'Code at the vendor': 'PC-25' });
  await press(app, 'Save');
  await waitFor(() => expect(line(2).getByLabelText(/^Code at the vendor/)).toHaveFocus());
  expect(line(2).getByLabelText(/^Code at the vendor/)).toBeInvalid();
  expect(line(1).getByLabelText(/^Code at the vendor/)).not.toBeInvalid();
});

test.each(['Valid from', 'Valid until'])('a day in "%s" that cannot be read stops the offer', async (name) => {
  const server = purchases();
  const app = await startOffer(server);
  const day = screen.getByLabelText<HTMLInputElement>(new RegExp(`^${name}`));
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await press(app, 'Save');
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(`POST ${OFFERS}`)).toEqual([]);
});

test('a price that cannot be read stops the offer', async () => {
  const server = purchases();
  const app = await startOffer(server);
  await app.user.type(line(1).getByLabelText(/^Price of a pack/), 'nine', { initialSelectionStart: 0, initialSelectionEnd: 3 });
  await app.user.tab();
  await press(app, 'Save');
  expect(await line(1).findByText('Enter a number.')).toBeVisible();
  expect(server.sent(`POST ${OFFERS}`)).toEqual([]);
});

test('the filters of an address name their vendor and their part after a reload', async () => {
  const server = purchases();
  await openApp(`/purchasing/offers?vendor=${PUMP_CARE.id}&part=${SMALL_SEAL.id}`, server);
  expect(await screen.findByRole('button', { name: /^Vendor.*Pump Care/ })).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: new RegExp(SEAL) })).toBeInTheDocument();
  expect(server.asked(`GET ${OFFERS}`).at(-1)).toContain(`vendorId=${PUMP_CARE.id}`);
});
