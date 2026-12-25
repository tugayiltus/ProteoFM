import { expect, test, type Page } from '@playwright/test';
import { NORTH } from '../test/people';
import { COMMENTS, ECE, PUMP_CHECK } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, button: ReturnType<Page['getByRole']>) => {
  await button.focus();
  await page.keyboard.press('Enter');
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 740 });
});

test('on a phone a comment is written with the keyboard only', async ({ page }) => {
  const send = `POST ${ONE}/comments`;
  const long = { ...COMMENTS[0], text: `https://north.test/${'a'.repeat(200)}` };
  const api = server().on({ [send]: () => COMMENTS[0], [`GET ${ONE}/comments`]: () => ({ items: [long], total: 60 }) });
  await open(page, PAGE, api);
  await expectUsable(page);
  const opener = page.getByRole('button', { name: 'Write a comment' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Write a comment' });
  await dialog.getByRole('textbox', { name: /^Comment/ }).fill('The filter is here.');
  await press(page, dialog.getByRole('button', { name: `Add ${ECE.name}` }));
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Send the comment' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(send)).toEqual([{ text: 'The filter is here.', mentions: [ECE.id] }]);
  await expect(opener).toBeFocused();
});
