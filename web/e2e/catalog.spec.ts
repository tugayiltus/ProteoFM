import { expect, test, type Page } from '@playwright/test';
import { OTHER_SITE, SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { DEVICE, NO_POWER, onCatalog, POS_DRAFT, POS_ITEM, POS_REQUEST, POS_ROUTE, POS_SERVICE } from '../test/requestCatalog';
import { WATER } from '../test/workCatalog';
import { expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const CREATE = `POST /orgs/${NORTH.id}/requests`;
const PLACES = `GET /orgs/${NORTH.id}/requests/locations`;
const DRAFT = `/admin/request-catalog/${POS_ITEM.id}/draft`;
const SAVE = `PUT ${POS_ROUTE}/draft`;
const SMALLEST = { width: 320, height: 640 };

/** The places as the picker asks for them: two at first, and only the main site for a typed text. */
function offerTwoPlaces(api: ReturnType<typeof server>) {
  const [other, main] = [OTHER_SITE, SITE].map(({ id, name }) => ({ id, facilityId: id, kind: 'Facility', path: [name] }));
  return api.on({
    [PLACES]: () => {
      const items = api.asked(PLACES).at(-1)?.includes('search=') ? [main] : [other, main];
      return { items, total: items.length };
    },
  });
}

async function press(page: Page, name: string | RegExp) {
  await page.getByRole('button', { name }).focus();
  await page.keyboard.press('Enter');
}

test('a request is sent with the form of its service, with the keyboard only', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = onCatalog(server()).on({ [CREATE]: () => Response.json(POS_REQUEST, { status: 201 }) });
  offerTwoPlaces(api);
  await open(page, '/portal/requests/new', api);
  await page.getByRole('combobox', { name: /^Place/ }).focus();
  await searchFor(page, 'Main');
  // The field first offers every place. It takes no key for a choice until the answer to the typed text is there.
  await expect(page.getByRole('option')).toHaveText([new RegExp(SITE.name)]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  const services = page.getByRole('list', { name: 'Services' });
  await expect(services).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await services.getByRole('button', { name: new RegExp(POS_SERVICE.title) }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: POS_SERVICE.title })).toBeFocused();
  await page.getByRole('textbox', { name: /^Description/ }).focus();
  await page.keyboard.type('It stays dark.');
  await page.getByRole('textbox', { name: /^Device number/ }).focus();
  await page.keyboard.type('POS-17');
  await page.getByRole('radio', { name: NO_POWER.label }).focus();
  await page.keyboard.press('Space');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.screenshot({ path: 'test-results/catalog-form.png', fullPage: true });

  await press(page, 'Continue');
  await expect(page.getByRole('heading', { name: 'Check your request' })).toBeFocused();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await press(page, 'Send the request');
  await expect(page).toHaveURL(new RegExp(`/portal/requests/${POS_REQUEST.id}$`));
  expect(api.sent(CREATE)).toHaveLength(1);
  expect(api.sent(CREATE)).toMatchObject([{ facilityId: SITE.id, answers: [{ fieldId: DEVICE.id, text: 'POS-17' }, { optionIds: [NO_POWER.id] }] }]);
});

test('a draft gets a field with the keyboard only', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = server().on({ [SAVE]: (body) => ({ ...POS_DRAFT, ...(body as object), version: POS_DRAFT.version + 1 }) });
  await open(page, DRAFT, api);
  await press(page, 'Add field');
  const label = page.getByRole('textbox', { name: /^Question or label/ });
  await label.focus();
  await page.keyboard.type('Shelf');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.screenshot({ path: 'test-results/catalog-draft.png', fullPage: true });
  await press(page, 'Save');
  await expect(page.getByText('The draft is saved.')).toBeVisible();
  expect(JSON.stringify(api.sent(SAVE))).toContain('Shelf');
});

test('the warnings of a confidential category fit the smallest screen', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = server().on({ [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: [WATER], total: 1 }) });
  await open(page, '/admin/request-catalog?tab=categories', api);
  await press(page, 'Placement of Water');
  const dialog = page.getByRole('dialog', { name: 'Placement of Water' });
  await dialog.getByRole('checkbox', { name: /^This category is confidential/ }).focus();
  await page.keyboard.press('Space');
  await expect(dialog.getByText('A confidential category stays confidential. This cannot be undone.', { exact: true })).toBeVisible();
  await expect(dialog.getByRole('combobox', { name: /^Teams in Main site/ })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.keyboard.press('Escape');
  await expect(page.getByRole('alertdialog').or(dialog).first()).toBeVisible();
});
