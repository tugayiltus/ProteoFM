import { expect, test } from '@playwright/test';
import { COLD_STORE, MEASUREMENTS, PRESSURE } from '../test/measurements';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ONE = `${MEASUREMENTS}/${PRESSURE.measurement.id}`;
/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };

test('a value outside the limits is entered on a phone with the keyboard, and the alarm and its work appear', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const record = `POST ${ONE}/readings`;
  let details = { ...PRESSURE, limit: COLD_STORE.limit };
  const api = server().on({
    [`GET ${ONE}`]: () => details,
    [record]: () => {
      const present = { value: 12.5, observedAt: '2026-12-26T08:00:00Z' };
      details = {
        ...details, readingWork: null, alarm: COLD_STORE.alarm && { ...COLD_STORE.alarm, ...present, startedAt: present.observedAt },
        measurement: { ...PRESSURE.measurement, present, isOverdue: false, alarmSince: present.observedAt },
      };
      return { readingId: COLD_STORE.alarm?.readingId, isRepeated: false, reviewReason: null, details };
    },
  });
  await open(page, `/measurements/${PRESSURE.measurement.id}`, api);
  await expect(page.getByText('Below 2 bar or above 8 bar')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  const opener = page.getByRole('button', { name: 'Enter a reading' });
  await opener.focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Enter a reading' });
  await dialog.getByRole('spinbutton', { name: /^Reading/ }).fill('12.5');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();

  expect(api.sent(record)).toEqual([{ value: 12.5, unit: 'bar', observedAt: null, workOrderId: null, origin: null, externalId: null }]);
  await expect(page.getByText(/^12\.5 bar, since /)).toBeVisible();
  await expect(page.getByRole('link', { name: '2026-00081' })).toBeVisible();
  await expect(opener).toBeFocused();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
