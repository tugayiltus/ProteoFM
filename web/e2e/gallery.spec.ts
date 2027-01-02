import { expect, test } from '@playwright/test';
import { GALLERY, galleryServer, HEATING_PUMP, LIFT_CHECK } from '../test/gallery';
import { FORM, NEW_ROUND, procedureServer } from '../test/procedures';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const NARROW = { width: 320, height: 740 };

test('a ready form is found, tried out and copied with the keyboard on a narrow screen', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const copied = { ...NEW_ROUND, title: HEATING_PUMP.title, origin: { code: HEATING_PUMP.code, version: HEATING_PUMP.version } };
  const gallery = galleryServer();
  const COPY = `POST ${GALLERY}/${HEATING_PUMP.code}/copy`;
  const api = server().on({
    ...procedureServer({ item: copied, definition: FORM }).routes,
    ...gallery.routes,
    [COPY]: gallery.copyInto(copied, HEATING_PUMP.code),
  });
  await open(page, '/procedures', api);
  await page.getByRole('button', { name: 'More actions' }).press('Enter');
  await page.getByRole('menuitem', { name: 'Ready forms' }).press('Enter');

  await expect(page.getByText(LIFT_CHECK.code)).toBeVisible();
  await page.getByRole('searchbox', { name: 'Search ready forms' }).focus();
  await page.keyboard.type('heating');
  await expect(page.getByText(LIFT_CHECK.code)).toHaveCount(0);
  await expect(page).toHaveURL('/ready-forms?search=heating');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('link', { name: HEATING_PUMP.title }).press('Enter');

  await expect(page.getByRole('heading', { level: 1, name: HEATING_PUMP.title })).toBeVisible();
  await page.getByRole('radio', { name: 'Yes' }).press('Space');
  await expect(page.getByRole('textbox', { name: /Where does it leak/ })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.goBack();
  await expect(page).toHaveURL('/ready-forms?search=heating');
  await expect(page.getByRole('searchbox', { name: 'Search ready forms' })).toHaveValue('heating');
  await page.goForward();

  await page.getByRole('button', { name: 'Copy into the library' }).press('Enter');
  const dialog = page.getByRole('dialog', { name: `Copy ${HEATING_PUMP.title}` });
  await dialog.getByRole('textbox', { name: /^Code/ }).fill('PMP-9');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(`/procedures/${copied.id}/edit`);
  await expect(page.getByRole('heading', { level: 1, name: `Draft of ${copied.title}` })).toBeVisible();
  expect(api.sent(COPY)).toEqual([{ code: 'PMP-9', version: HEATING_PUMP.version, title: null, language: 'en' }]);
});
