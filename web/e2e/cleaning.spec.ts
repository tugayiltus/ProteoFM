import { expect, test, type Page } from '@playwright/test';
import { CLEANING_REPORT, CLEANING_ROUNDS, cleaningServer, FIRST_PLACE, MORNING_CLEANING, PLACE_WORK, SECOND_PLACE, THIRD_PLACE, WAITING_CLEANING } from '../test/cleaning';
import { inspectionServer, OPEN } from '../test/inspections';
import { LABEL_CODE, REVOKED_CODE } from '../test/labels';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 320, height: 740 };
const PAGE = `/cleaning/rounds/${WAITING_CLEANING.id}`;
const ONE = `POST ${CLEANING_ROUNDS}/${WAITING_CLEANING.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, role: 'button' | 'link', name: string) => {
  await page.getByRole(role, { name, exact: true }).focus();
  await page.keyboard.press('Enter');
};

/** Whoever works with the keyboard goes on where the last step ended, not at the top of the browser window. */
const expectSomethingFocused = (page: Page) => (
  expect.poll(() => page.evaluate(() => document.activeElement !== null && document.activeElement !== document.body)).toBe(true)
);

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a narrow phone a cleaner goes from place to place with the keyboard and types the codes', async ({ page }) => {
  const { routes, handIn } = cleaningServer({ canCheck: false });
  const { routes: work } = inspectionServer({ item: { ...OPEN, id: PLACE_WORK, work: null, roundId: WAITING_CLEANING.id, isCleaningRound: true } });
  const api = server().on({ ...routes, ...work });
  await open(page, PAGE, api);
  await expect(page.getByRole('heading', { level: 1, name: 'Laboratory cleaning' })).toBeVisible();
  await expect(page.getByText('0 of 3 places cleaned')).toBeVisible();
  await expectUsable(page);

  // The label of another place does not begin this one.
  const code = page.getByRole('textbox', { name: /^Code of the label/ });
  await code.focus();
  await page.keyboard.type(REVOKED_CODE);
  await page.keyboard.press('Enter');
  await expect(page.getByText('This is not the label of this place. Go to the place and scan its label.')).toBeVisible();
  await expect(code).toBeFocused();
  await expectUsable(page);
  await page.keyboard.press('ControlOrMeta+A');
  await page.keyboard.type(LABEL_CODE);
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(`/inspections/${PLACE_WORK}`);
  expect(api.sent(`${ONE}/checkpoints/${FIRST_PLACE.stop.id}/confirm`)).toEqual([{ code: REVOKED_CODE }, { code: LABEL_CODE }]);

  handIn(FIRST_PLACE.stop.id);
  handIn(SECOND_PLACE.stop.id);
  await press(page, 'link', 'Back to the round');
  await expect(page).toHaveURL(PAGE);
  await expect(page.getByRole('heading', { level: 1, name: 'Laboratory cleaning' })).toBeVisible();
  await expect(page.getByText('2 of 3 places cleaned')).toBeVisible();
  await press(page, 'button', 'Leave this place out');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('The floor is closed.');
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByText('This round is not complete: 2 of 3 places were cleaned.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Make-up round for the places that were left out' })).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(`${ONE}/checkpoints/${THIRD_PLACE.stop.id}/leave-out`)).toEqual([{ reason: 'The floor is closed.' }]);
  await expectUsable(page);
});

test('a supervisor sends a place back with the keyboard', async ({ page }) => {
  const { routes, handIn } = cleaningServer();
  [FIRST_PLACE, SECOND_PLACE, THIRD_PLACE].forEach(({ stop }) => handIn(stop.id));
  const api = server().on(routes);
  await open(page, PAGE, api);
  await expect(page.getByText('Waits for the check')).toBeVisible();
  await press(page, 'button', 'Check the round');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('radio', { name: /^Clean again/ }).focus();
  await page.keyboard.press('Space');
  await dialog.getByRole('checkbox', { name: /^2\. / }).focus();
  await page.keyboard.press('Space');
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('The floor is sticky.');
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('link', { name: 'Round for the places to clean again' })).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(`${ONE}/check`)).toEqual([
    { verdict: 'CleanAgain', reason: 'The floor is sticky.', checkpointIds: [SECOND_PLACE.stop.id] },
  ]);
  await expectUsable(page);
});

test('a planner comes from the rounds to the form of a program', async ({ page }) => {
  await open(page, '/cleaning/rounds', server());
  await expect(page.getByRole('table', { name: 'Cleaning rounds' })).toBeVisible();
  await press(page, 'link', 'Cleaning programs');
  await expect(page).toHaveURL('/cleaning/programs');
  // The address changes before the page does, and the rounds have links with the same name.
  await expect(page.getByRole('table', { name: 'Cleaning programs' })).toBeVisible();
  await press(page, 'link', 'Laboratory cleaning');
  await expect(page).toHaveURL(`/cleaning/programs/${MORNING_CLEANING.id}`);
  await press(page, 'link', 'Change the program');
  await expect(page).toHaveURL(`/cleaning/programs/${MORNING_CLEANING.id}/edit`);
  await expect(page.getByRole('list', { name: 'Places' }).getByRole('listitem')).toHaveCount(3);
  await expectUsable(page);
});

test('on a narrow phone the report says its counts, and explains days in the wrong order', async ({ page }) => {
  const api = server();
  await open(page, '/reports/cleaning?from=2027-01-04&to=2027-01-17', api);
  const table = page.getByRole('table', { name: 'Cleaning report' });
  await expect(table.getByRole('row', { name: /Evening/ })).toContainText('12');
  expect(api.asked(`GET ${CLEANING_REPORT}`)).toEqual(['from=2027-01-04&to=2027-01-17']);
  await expectUsable(page);

  const last = page.getByLabel(/^Last day/).first();
  await last.fill('2027-01-01');
  await page.keyboard.press('Tab');
  await expect(page).toHaveURL('/reports/cleaning?from=2027-01-04&to=2027-01-01');
  await expect(last).toHaveAccessibleDescription(/The last day is before the first day\./);
  await expect(table).toBeHidden();
  await expectUsable(page);
});
