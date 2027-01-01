import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { SITE } from '../test/locations';
import { CODES, DEVICES, EVENTS, LINE, LOST_START, OVERLOAD, PUMP_SIGNALS, SIGNALS, STOPPING, UNNAMED, WARNING } from '../test/machines';
import { NORTH } from '../test/people';
import { CLEANING } from '../test/workCatalog';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const fits = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test('on a phone a code gets a meaning, a machine its asset and an unclear message a note', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const change = `PUT ${CODES}/${UNNAMED.id}`;
  const connect = `POST ${DEVICES}`;
  const review = `POST ${EVENTS}/${LOST_START.id}/review`;
  let codes = [UNNAMED];
  let events = [LOST_START];
  const api = server().on({
    [`GET ${CODES}`]: () => ({ items: codes, total: codes.length }),
    [`GET ${EVENTS}`]: () => ({ items: events, total: events.length }),
    [change]: () => {
      codes = [];
      return undefined;
    },
    [connect]: () => Response.json(LINE, { status: 201 }),
    [review]: () => {
      events = [];
      return undefined;
    },
  });

  await open(page, '/machine-codes?named=no', api);
  await fits(page);
  await page.getByRole('button', { name: 'Edit: X-9' }).click();
  const code = page.getByRole('dialog', { name: 'Change the code' });
  await code.getByRole('textbox', { name: /^Meaning/ }).fill(OVERLOAD.meaning ?? '');
  await code.getByRole('checkbox', { name: /^Downtime: the machine stands still/ }).click();
  await code.getByRole('combobox', { name: /^Work type/ }).click();
  await page.getByRole('option', { name: 'Cleaning', exact: true }).click();
  await expect(code.getByRole('button', { name: /Cleaning/ })).toBeFocused();
  await expect(code.getByText(/The work is not assigned to anybody\./)).toBeVisible();
  await fits(page);
  await code.getByRole('button', { name: 'Save' }).click();
  await expect(code).toBeHidden();
  await expect(page.getByRole('heading', { name: 'No codes found' })).toBeVisible();
  expect(api.sent(change)).toEqual([{
    version: 1, terms: { meaning: 'Motor overload', isDowntime: true, workTypeId: CLEANING.id, categoryId: null, priority: 'Medium' },
  }]);

  await page.goto('/machine-devices');
  await expect(page.getByText(/It never sends a command to a machine\./)).toBeVisible();
  await fits(page);
  await page.getByRole('button', { name: 'Connect a machine' }).click();
  const machine = page.getByRole('dialog', { name: 'Connect a machine' });
  await machine.getByRole('button', { name: /^Site/ }).click();
  await page.getByRole('option', { name: SITE.name, exact: true }).click();
  await machine.getByRole('combobox', { name: /^Asset/ }).click();
  await page.getByRole('option', { name: 'Booster pump (P-1)', exact: true }).click();
  await expect(machine.getByRole('button', { name: /Booster pump/ })).toBeFocused();
  await machine.getByRole('textbox', { name: /^System/ }).fill('plant-control');
  await machine.getByRole('textbox', { name: /^Key of the machine/ }).fill('line-3');
  await fits(page);
  await machine.getByRole('button', { name: 'Connect a machine' }).click();
  await expect(machine).toBeHidden();
  expect(api.sent(connect)).toEqual([{ assetId: LINE.asset.id, sourceSystem: 'plant-control', key: 'line-3' }]);

  await page.goto('/machine-events?review=open');
  await expect(page.getByText(/there was no open alarm for it/)).toBeVisible();
  await fits(page);
  await page.getByRole('button', { name: /^Mark as checked: X-9/ }).focus();
  await page.keyboard.press('Enter');
  const note = page.getByRole('dialog', { name: 'Mark as checked' });
  await note.getByRole('textbox', { name: /^Note/ }).fill('It ran the whole time');
  await fits(page);
  await note.getByRole('button', { name: 'Mark as checked' }).click();
  await expect(note).toBeHidden();
  await expect(page.getByRole('heading', { name: 'No messages found' })).toBeVisible();
  await expect(page.getByRole('heading', { level: 1, name: 'Machine messages' })).toBeFocused();
  expect(api.sent(review)).toEqual([{ version: 2, note: 'It ran the whole time' }]);
});

test('on a phone an alarm leads to its downtime and is ended with a reason', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const end = `POST /orgs/${NORTH.id}/machine-alarms/${STOPPING.id}/end`;
  let openAlarms = [STOPPING, WARNING];
  const api = server().on({
    [`GET ${SIGNALS}`]: () => ({ ...PUMP_SIGNALS, openAlarms, openAlarmCount: openAlarms.length }),
    [end]: () => {
      openAlarms = [WARNING];
      return undefined;
    },
  });
  await open(page, `/assets/${BOOSTER.id}`, api);
  await page.getByRole('button', { name: `Actions for ${BOOSTER.name}` }).click();
  await page.getByRole('menuitem', { name: 'Signals', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1, name: /^Signals/ })).toBeVisible();
  await expect(page.getByRole('table', { name: 'Last values' }).getByText('Uncertain')).toBeVisible();
  await fits(page);
  await page.getByRole('link', { name: 'To the downtime' }).click();
  await expect(page).toHaveURL(new RegExp(`/assets/${BOOSTER.id}/downtime$`));
  await page.goBack();
  await page.getByRole('button', { name: /^End the alarm: F-12/ }).focus();
  await page.keyboard.press('Enter');
  const question = page.getByRole('dialog', { name: 'End the alarm' });
  await expect(question.getByText(/It ends neither the downtime nor the work\./)).toBeVisible();
  await question.getByRole('textbox', { name: /^Reason/ }).fill('The sensor was replaced');
  await fits(page);
  await question.getByRole('button', { name: 'End the alarm' }).click();
  await expect(question).toBeHidden();
  await expect(page.getByRole('button', { name: /^End the alarm: F-12/ })).toBeHidden();
  // The button of the next alarm takes the place of the one that is gone.
  await expect(page.getByRole('button', { name: /^End the alarm: W-3/ })).toBeFocused();
  expect(api.sent(end)).toEqual([{ version: 6, reason: 'The sensor was replaced' }]);
});
