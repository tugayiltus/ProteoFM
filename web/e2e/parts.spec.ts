import { expect, test, type Page } from '@playwright/test';
import { DRAWER, IN_VAN, ISSUED, LARGE_SEAL, MAIN_STORE, NEEDS, ON_SHELF, PARTS, PROPOSAL, SHELF, SMALL_SEAL, SOURCES, STOCK, STORE_SOURCE, WORK_PARTS } from '../test/parts';
import { account, NORTH } from '../test/people';
import { JOB, PUMP_CHECK } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, NARROW_SCREEN, open, searchFor, server } from './app';

/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };
const STORE = `/warehouses/${MAIN_STORE.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

/** The entry that a list names to a screen reader, whichever part of it has the focus. */
const highlighted = (page: Page) => page.evaluate(() => document.activeElement?.getAttribute('aria-activedescendant') ?? null);

/** Opens a list with the keyboard and takes one of its entries with it. */
const choose = async (page: Page, field: ReturnType<Page['getByRole']>, option: string) => {
  await expect(field).toBeEnabled();
  await press(page, field);
  const entry = page.getByRole('option', { name: option });
  await expect(entry).toBeVisible();
  await expect(async () => {
    if (await highlighted(page) !== await entry.getAttribute('id')) {
      await page.keyboard.press('ArrowDown');
    }
    expect(await highlighted(page)).toBe(await entry.getAttribute('id'));
  }).toPass();
  await page.keyboard.press('Enter');
  await expect(field).toContainText(option);
};

const act = async (page: Page, line: string, action: string) => {
  await press(page, page.getByRole('button', { name: `Actions for ${line}` }));
  const entry = page.getByRole('menuitem', { name: action });
  await expect(entry).toBeVisible();
  await press(page, entry);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW);
});

test('a code opens the right one of two parts with the same name, and moves nothing', async ({ page }) => {
  const api = server().on({ [`GET ${PARTS}/lookup`]: () => LARGE_SEAL });
  await open(page, '/parts?view=cards', api);
  await expect(page.getByRole('link', { name: 'SEAL-25 · Shaft seal' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'SEAL-40 · Shaft seal' })).toBeVisible();
  await expectUsable(page);

  await press(page, page.getByRole('button', { name: 'Find by code' }));
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox', { name: /^Code/ }).fill(LARGE_SEAL.sku);
  await expectUsable(page);
  // A scanner types the code and ends it with Enter.
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(new RegExp(`/parts/${LARGE_SEAL.id}$`));
  await expect(page.getByText(LARGE_SEAL.sku).first()).toBeVisible();
  expect(api.calls.filter(({ route }) => !route.startsWith('GET '))).toEqual([]);
  await expectUsable(page);
});

test('a store keeper counts and transfers on a phone with the keyboard only', async ({ page }) => {
  const count = `POST ${STOCK}/count`;
  const transfer = `POST ${STOCK}/transfer`;
  let lines = [ON_SHELF];
  const api = server().on({
    [`GET ${STOCK}`]: () => ({ items: lines, total: lines.length }),
    [count]: () => {
      lines = [{ ...ON_SHELF, onHand: 5 }];
      return undefined;
    },
    [transfer]: () => {
      lines = [{ ...ON_SHELF, onHand: 3 }, { ...ON_SHELF, binId: DRAWER.id, binCode: DRAWER.code, onHand: 2, reserved: 0 }];
      return undefined;
    },
  });
  await open(page, STORE, api);
  await expect(page.getByText('4 pcs')).toBeVisible();
  await expectUsable(page);

  await act(page, 'SEAL-25, A-01', 'Count');
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('spinbutton', { name: /^Counted quantity/ }).fill('5');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('One had fallen behind the shelf.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Count', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByText('5 pcs')).toBeVisible();
  expect(api.sent(count)).toEqual([{ partId: SMALL_SEAL.id, binId: SHELF.id, counted: 5, reason: 'One had fallen behind the shelf.' }]);

  await act(page, 'SEAL-25, A-01', 'Transfer');
  await choose(page, dialog.getByRole('button', { name: /^Bin/ }), DRAWER.code);
  await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('2');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Transfer', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByText(DRAWER.code)).toBeVisible();
  expect(api.sent(transfer)).toEqual([{ partId: SMALL_SEAL.id, fromBinId: SHELF.id, toBinId: DRAWER.id, quantity: 2, reason: null }]);
  await expectUsable(page);
});

test('a planner reserves a part for work, and the rest of an issue comes back', async ({ page }) => {
  const reserve = `POST ${STOCK}/reserve`;
  const back = `POST ${STOCK}/return`;
  let parts = WORK_PARTS;
  const api = server().on({
    [`GET ${NEEDS}`]: () => parts,
    [`GET ${STOCK}/movements`]: () => ({ items: [ISSUED], total: 1 }),
    [reserve]: () => {
      parts = { ...WORK_PARTS, parts: WORK_PARTS.parts.map((part) => ({ ...part, reserved: 4, available: 0 })) };
      return undefined;
    },
    [back]: () => undefined,
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await act(page, 'SEAL-25 · Shaft seal', 'Reserve');
  const dialog = page.getByRole('dialog');
  await choose(page, dialog.getByRole('button', { name: /^Bin/ }), 'Main store · A-01 (available: 1 pcs)');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Reserve', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('table', { name: 'Parts' }).getByText('4 pcs')).toBeVisible();
  expect(api.sent(reserve)).toEqual([{ workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 1 }]);

  await press(page, page.getByRole('button', { name: 'Take back SEAL-25' }));
  await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('1');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Take back', exact: true }));
  await expect(dialog).toBeHidden();
  expect(api.sent(back)).toEqual([{ issueId: ISSUED.id, binId: SHELF.id, quantity: 1, reason: null }]);
  await expectUsable(page);
});

test('a technician reserves a part for the own job on a phone with the keyboard only', async ({ page }) => {
  const reserve = `POST ${STOCK}/reserve`;
  let parts = { ...WORK_PARTS, parts: WORK_PARTS.parts.map((part) => ({ ...part, unitCost: null, currency: null })) };
  const api = server().on({
    'GET /me': account({ permissions: (['ViewWorkOrders', 'ViewStock'] as const).map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`]: () => ({ ...JOB, id: PUMP_CHECK.id }),
    [`GET ${NEEDS}`]: () => parts,
    [`GET ${STOCK}/movements`]: () => ({ items: [ISSUED], total: 1 }),
    [reserve]: () => {
      parts = { ...parts, parts: parts.parts.map((part) => ({ ...part, reserved: 4, available: 0 })) };
      return undefined;
    },
  });
  await open(page, `/field/my-jobs/${PUMP_CHECK.id}`, api);
  await expect(page.getByRole('table', { name: 'Parts' }).getByText('5 pcs')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Take back SEAL-25' })).toBeHidden();
  await expectUsable(page);

  await act(page, 'SEAL-25 · Shaft seal', 'Reserve');
  const dialog = page.getByRole('dialog');
  await choose(page, dialog.getByRole('button', { name: /^Bin/ }), 'Main store · A-01 (available: 1 pcs)');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Reserve', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('table', { name: 'Parts' }).getByText('4 pcs')).toBeVisible();
  expect(api.sent(reserve)).toEqual([{ workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 1 }]);
  await expectUsable(page);
});

test('a proposal becomes accepted only when a person says so', async ({ page }) => {
  const accept = `POST ${STOCK}/proposals/${PROPOSAL.id}/accept`;
  let proposal = PROPOSAL;
  const api = server().on({
    [`GET ${STOCK}/proposals/${PROPOSAL.id}`]: () => proposal,
    [accept]: () => {
      proposal = { ...PROPOSAL, state: 'Accepted', version: 2 };
      return proposal;
    },
  });
  await open(page, `/stock/proposals/${PROPOSAL.id}`, api);
  await expect(page.getByText('Waits for a decision')).toBeVisible();
  await expectUsable(page);
  expect(api.sent(accept)).toEqual([]);
  await press(page, page.getByRole('button', { name: 'Accept the proposal' }));
  await expect(page.getByText('Accepted', { exact: true })).toBeVisible();
  expect(api.sent(accept)).toEqual([{ version: 1 }]);
  await expectUsable(page);
});

for (const [size, screen] of [['a phone', NARROW_SCREEN], ['a wide screen', { width: 1280, height: 800 }]] as const) {
  test(`a store that misses parts gets them from another store before a purchase on ${size}`, async ({ page }) => {
    await page.setViewportSize(screen);
    const transfer = `POST ${STOCK}/transfer`;
    const api = server().on({ [transfer]: () => [] });
    await open(page, `/parts/${SMALL_SEAL.id}`, api);
    await press(page, page.getByRole('tab', { name: 'Supply' }));
    await expect(page.getByRole('table', { name: 'Stores with this part' })).toBeVisible();
    await choose(page, page.getByRole('combobox', { name: 'Store that needs it' }), 'MAIN · Main store');
    const quantity = page.getByRole('spinbutton', { name: 'Quantity needed' });
    await quantity.fill('10');
    await quantity.press('Tab');

    await expect(page.getByRole('heading', { level: 3 })).toHaveText(['Who needs how many?', /^1\. Transfer 6 .* from Service van$/, /^2\. Buy 3 /]);
    await expectUsable(page);
    const opener = page.getByRole('button', { name: /^Transfer from Service van · BOX/ });
    await press(page, opener);
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('6');
    await expectUsable(page);
    await choose(page, dialog.getByRole('button', { name: /^Bin/ }), DRAWER.code);
    await press(page, dialog.getByRole('button', { name: 'Transfer' }));
    await expect(dialog).toBeHidden();
    expect(api.sent(transfer)).toEqual([{ partId: SMALL_SEAL.id, fromBinId: IN_VAN.binId, toBinId: DRAWER.id, quantity: 6, reason: null }]);
    await expect(opener).toBeFocused();
  });

  test(`a list of another system changes the stock of a store on ${size}`, async ({ page }) => {
    await page.setViewportSize(screen);
    const list = `POST ${SOURCES}/${STORE_SOURCE.id}/reconciliations`;
    const api = server().on({
      [`GET ${SOURCES}`]: () => ({ items: [STORE_SOURCE], total: 1 }), [list]: () => ({ source: STORE_SOURCE, changed: 1 }),
    });
    await open(page, `${STORE}?tab=source`, api);
    await expect(page.getByText(/^Ledger one keeps these quantities/)).toBeVisible();
    await expectUsable(page);
    await press(page, page.getByRole('button', { name: 'Book a list' }));
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('textbox', { name: /^System that sent the list/ }).fill('Ledger one');
    await dialog.getByRole('combobox', { name: /^Part/ }).focus();
    await searchFor(page, 'SEAL');
    await expect.poll(() => api.asked(`GET ${PARTS}`).at(-1)).toContain('search=SEAL');
    await page.getByRole('option', { name: /^SEAL-25/ }).click();
    // The field gives the focus to the chosen entry one frame later.
    await expect(dialog.getByRole('button', { name: /^Part.*SEAL-25/ })).toBeFocused();
    await choose(page, dialog.getByRole('button', { name: /^Bin/ }), SHELF.code);
    await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('7');
    await expectUsable(page);
    await press(page, dialog.getByRole('button', { name: 'Book a list' }));
    await expect(dialog).toBeHidden();
    expect(api.sent(list)).toEqual([{
      source: 'Ledger one', version: STORE_SOURCE.version, bins: [{ partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 7 }],
    }]);
  });
}
