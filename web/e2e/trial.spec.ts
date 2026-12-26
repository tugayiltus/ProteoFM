import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { AVAILABLE, forAdministrator, READ_ONLY, RUNNING, SAMPLES } from '../test/trial';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const SCREENS = [
  { name: 'a desktop', width: 1280, height: 800 }, { name: 'a phone', width: 360, height: 740 }, { name: 'a narrow screen', width: 320, height: 640 },
];
const ROOT = `/orgs/${NORTH.id}`;
const STATE = `GET ${ROOT}/entitlement`;

const check = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

for (const { name, ...size } of SCREENS) {
  test(`an administrator starts the trial, adds samples and removes them with the keyboard on ${name}`, async ({ page }) => {
    let answer = forAdministrator(AVAILABLE, { canStart: true });
    const kept = [{ kind: 'Facility', id: SITE.id, name: 'Sample site' }];
    const api = server().on({
      [STATE]: () => answer,
      [`POST ${ROOT}/trials`]: () => (answer = forAdministrator(RUNNING, { canAddSamples: true })),
      [`POST ${ROOT}/samples`]: () => {
        answer = forAdministrator(RUNNING, { samples: SAMPLES });
        return SAMPLES;
      },
      [`DELETE ${ROOT}/samples`]: () => {
        answer = forAdministrator(RUNNING, { samples: { ...SAMPLES, records: 1, withRecordedTime: 0 } });
        return { removed: 11, kept };
      },
    });
    await page.setViewportSize(size);
    await open(page, '/trial', api);
    await check(page);

    await page.getByRole('button', { name: 'Start the trial' }).press('Enter');
    await expect(page.getByText(/^The free trial runs until Jan 30, 2027, 2:37.PM \(Europe\/Istanbul\)\.$/)).toBeVisible();
    await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
    await check(page);

    await page.getByRole('button', { name: 'Add samples' }).press('Enter');
    await expect(page.getByText('There are 12 sample records.')).toBeVisible();
    await check(page);

    await page.getByRole('button', { name: 'Remove samples' }).press('Enter');
    const question = page.getByRole('alertdialog');
    await expect(question).toContainText('It affects 2 samples.');
    await check(page);
    await page.keyboard.press('Escape');
    await expect(question).toBeHidden();
    expect(api.sent(`DELETE ${ROOT}/samples`)).toEqual([]);

    await page.getByRole('button', { name: 'Remove samples' }).press('Enter');
    await question.getByRole('button', { name: 'Remove samples' }).press('Enter');
    await expect(page.getByRole('heading', { name: '1 sample has stayed' })).toBeVisible();
    await expect(page.getByRole('link', { name: /Sample site/ })).toBeVisible();
    await check(page);
  });

  test(`after a read-only end a refused change keeps what was typed on ${name}`, async ({ page }) => {
    const api = server().on({ [STATE]: () => READ_ONLY, [`PUT ${ROOT}/settings`]: () => problem(403, 'trial.ended') });
    await page.setViewportSize(size);
    await open(page, '/admin/organization', api);
    await check(page);
    const field = page.getByRole('textbox', { name: /^Name/ });
    await field.fill('North Hospital');
    await page.getByRole('button', { name: 'Save' }).first().press('Enter');
    await expect(page.getByRole('main').getByText('The trial is over. You can still read everything, but not change it.')).toBeVisible();
    await expect(field).toHaveValue('North Hospital');
    await check(page);
  });
}
