import { expect, test, type Page } from '@playwright/test';
import { DASHBOARDS, MORNING_VIEW, NUMBER_CARD, RING_CARD, type DashboardItem } from '../test/dashboards';
import { COMPLETED_WORK, ON_TIME } from '../test/reportCatalogue';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const [FIRST, SECOND] = ['Repairs in time', 'Work of the sites'];
const WIDE_SCREEN = { width: 1440, height: 1200 };
const PAIR = { ...MORNING_VIEW, cards: MORNING_VIEW.cards.filter(({ card }) => card === NUMBER_CARD || card === RING_CARD) };
const ITEM = `${DASHBOARDS}/${PAIR.id}`;

const lastCards = (api: ReturnType<typeof server>, route: string) => (api.sent(route).at(-1) as { cards: DashboardItem['cards'][number]['card'][] }).cards;
const cardOf = (page: Page, name: string) => page.getByRole('group', { name, exact: true });

async function addCard(page: Page, report: string, title: string) {
  await page.getByRole('button', { name: 'Add a card' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Add a card' });
  const field = dialog.getByRole('button', { name: /^Report/ });
  await field.click();
  await searchFor(page, report);
  await page.getByRole('option', { name: report, exact: true }).click();
  await expect(field).toBeFocused();
  await dialog.getByRole('textbox', { name: 'Title of the card' }).fill(title);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Add', exact: true }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
}

test('on a phone a dashboard is put together with the keyboard and saved', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const create = `POST ${DASHBOARDS}`;
  const api = server().on({ [create]: () => PAIR });
  await open(page, '/dashboards', api);
  await page.getByRole('link', { name: 'New dashboard' }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('textbox', { name: 'Name' }).fill(PAIR.name);
  await addCard(page, ON_TIME.name, FIRST);
  await addCard(page, COMPLETED_WORK.name, SECOND);

  const menu = cardOf(page, FIRST).getByRole('button', { name: `Actions for ${FIRST}` });
  const choose = async (action: string) => {
    await menu.focus();
    await page.keyboard.press('Enter');
    await page.getByRole('menuitem', { name: action }).focus();
    await page.keyboard.press('Enter');
  };
  await choose('Move later');
  await expect(cardOf(page, FIRST).getByText('Card 2 of 2, width: Medium')).toBeVisible();
  await expect(menu).toBeFocused();
  await choose('Wider');
  await expect(cardOf(page, FIRST).getByText('Card 2 of 2, width: Wide')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await page.getByRole('button', { name: 'Save dashboard' }).focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(new RegExp(`/dashboards/${PAIR.id}$`));
  expect(lastCards(api, create).map(({ title, size }) => [title, size])).toEqual([[SECOND, 'Medium'], [FIRST, 'Wide']]);
});

test('on a wide screen the mouse pulls a card to another place and to another width', async ({ page }) => {
  await page.setViewportSize(WIDE_SCREEN);
  const change = `PUT ${ITEM}`;
  const api = server().on({ [`GET ${ITEM}`]: () => PAIR, [change]: () => PAIR });
  await open(page, `/dashboards/${PAIR.id}/edit`, api);
  const first = cardOf(page, FIRST);
  await expect(first.getByText('Card 1 of 2, width: Small')).toBeVisible();

  const handle = await first.locator('[aria-hidden="true"]').last().boundingBox();
  const width = (await first.boundingBox())?.width ?? 0;
  if (!handle) {
    throw new Error('The card has no handle for its width.');
  }

  const [x, y] = [handle.x + handle.width / 2, handle.y + handle.height / 2];
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + width, y);
  await page.mouse.up();
  await expect(first.getByText('Card 1 of 2, width: Medium')).toBeVisible();

  await cardOf(page, SECOND).getByText('Card 2 of 2, width: Medium').dragTo(first.getByText('Card 1 of 2, width: Medium'));
  await expect(first.getByText('Card 2 of 2, width: Medium')).toBeVisible();
  await page.getByRole('button', { name: 'Save dashboard' }).click();
  await expect(page).toHaveURL(new RegExp(`/dashboards/${PAIR.id}$`));
  expect(lastCards(api, change).map(({ id, size }) => [id, size])).toEqual([[RING_CARD.id, 'Medium'], [NUMBER_CARD.id, 'Medium']]);
});
