import { expect, test, type Page } from '@playwright/test';
import { inspectionServer, OPEN } from '../test/inspections';
import { LABEL_CODE, REVOKED_CODE } from '../test/labels';
import {
  FIRST_POINT, HANDOVERS, handoverServer, INCIDENTS, LATER_INCIDENT, OPEN_INCIDENT, patrolServer, PATROLS, POINT_WORK, PRESENT_VISITOR, RAISED_AT,
  RESOLVED_INCIDENT, SECOND_POINT, THIRD_POINT, WAITING_HANDOVER, WAITING_PATROL,
} from '../test/security';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 320, height: 740 };
const PATROL = `/security/patrols/${WAITING_PATROL.id}`;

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

/** Writes the text of a step in its dialog and saves it, with the keyboard only. */
const write = async (page: Page, field: RegExp, text: string) => {
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('textbox', { name: field }).focus();
  await page.keyboard.type(text);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a narrow phone a guard confirms the points with the keyboard while the location is not allowed', async ({ page, context }) => {
  await context.clearPermissions();
  // A page that asked for the position would be caught here.
  await page.addInitScript(() => {
    const refuse = () => { document.documentElement.dataset.askedForLocation = 'yes'; };
    navigator.geolocation.getCurrentPosition = refuse;
    navigator.geolocation.watchPosition = () => { refuse(); return 0; };
  });
  const { routes, handIn } = patrolServer();
  const { routes: work } = inspectionServer({ item: { ...OPEN, id: POINT_WORK, work: null, roundId: WAITING_PATROL.id, isPatrolRound: true } });
  const api = server().on({ ...routes, ...work });
  await open(page, PATROL, api);
  await expect(page.getByRole('heading', { level: 1, name: 'Night patrol' })).toBeVisible();
  await expect(page.getByText('0 of 3 points visited')).toBeVisible();
  await expectUsable(page);

  const code = page.getByRole('textbox', { name: /^Code of the label/ });
  await code.focus();
  await page.keyboard.type(REVOKED_CODE);
  await page.keyboard.press('Enter');
  await expect(page.getByText('This is not the label of this point. Go to the place and scan its label.')).toBeVisible();
  await expect(code).toBeFocused();
  await page.keyboard.press('ControlOrMeta+A');
  await page.keyboard.type(LABEL_CODE);
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(`/inspections/${POINT_WORK}`);
  expect(api.sent(`POST ${PATROLS}/${WAITING_PATROL.id}/checkpoints/${FIRST_POINT.stop.id}/visit`)).toEqual([{ code: REVOKED_CODE }, { code: LABEL_CODE }]);
  expect(await page.evaluate(() => document.documentElement.dataset.askedForLocation)).toBeUndefined();

  // The first point was visited after its time. That it was missed stays.
  handIn(FIRST_POINT.stop.id, RAISED_AT);
  handIn(SECOND_POINT.stop.id);
  await press(page, 'link', 'Back to the round');
  await expect(page).toHaveURL(PATROL);
  await expect(page.getByText('2 of 3 points visited')).toBeVisible();
  await expect(page.getByText('1 point missed')).toBeVisible();
  await press(page, 'button', 'Leave this place out');
  await write(page, /^Reason/, 'The door is locked.');
  await expect(page.getByText('2 points missed')).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(`POST ${PATROLS}/${WAITING_PATROL.id}/checkpoints/${THIRD_POINT.stop.id}/leave-out`)).toEqual([{ reason: 'The door is locked.' }]);
  await expectUsable(page);
});

test('a guard answers and resolves an incident with the keyboard', async ({ page }) => {
  await open(page, '/security/incidents', server());
  await expect(page.getByRole('table', { name: 'Security incidents' })).toBeVisible();
  await press(page, 'link', OPEN_INCIDENT.title);
  await expect(page).toHaveURL(`/security/incidents/${OPEN_INCIDENT.id}`);
  await expect(page.getByText('No response yet', { exact: true })).toBeVisible();
  await expectUsable(page);

  await press(page, 'button', 'Respond');
  await write(page, /^What did you do/, 'The door is closed.');
  await expect(page.getByText('No further notice will be sent.')).toBeVisible();
  await press(page, 'button', 'Resolve');
  await write(page, /^How was it resolved/, 'The lock is new.');
  await expect(page.getByText('Waits for review', { exact: true })).toBeVisible();
  await expectSomethingFocused(page);
  await expectUsable(page);
});

test('a supervisor closes an incident with the keyboard', async ({ page }) => {
  const api = server();
  await open(page, `/security/incidents/${RESOLVED_INCIDENT.id}`, api);
  await press(page, 'button', 'Review');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('radio', { name: /^Accept and close/ }).focus();
  await page.keyboard.press('Space');
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByText('Reviewed and accepted', { exact: true })).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(`POST ${INCIDENTS}/${RESOLVED_INCIDENT.id}/review`)).toEqual([{ version: 4, isAccepted: true, text: null }]);
});

test('no incident is lost when a shift is taken over while a new one comes', async ({ page }) => {
  const { routes, record } = handoverServer();
  const api = server().on(routes);
  await open(page, `/security/handovers/${WAITING_HANDOVER.id}`, api);
  await expect(page.getByRole('link', { name: OPEN_INCIDENT.title })).toBeVisible();
  await expectUsable(page);

  record(LATER_INCIDENT);
  await press(page, 'button', 'Accept the shift with 2 incidents');
  await expect(page.getByText('The open incidents changed meanwhile. Load the list again and look at it once more.')).toBeVisible();
  await expect(page.getByRole('link', { name: LATER_INCIDENT.title })).toBeVisible();
  await expectUsable(page);
  await press(page, 'button', 'Accept the shift with 3 incidents');
  await expect(page.getByRole('button', { name: /^Accept the shift/ })).toBeHidden();
  await expectSomethingFocused(page);
  expect(api.sent(`POST ${HANDOVERS}/${WAITING_HANDOVER.id}/accept`).at(-1))
    .toEqual({ incidentIds: [OPEN_INCIDENT.id, RESOLVED_INCIDENT.id, LATER_INCIDENT.id] });
  await expectUsable(page);
});

test('the gate signs a visitor in and out with the keyboard', async ({ page }) => {
  await open(page, '/security/visitors', server());
  const departure = `Record departure: ${PRESENT_VISITOR.name}`;
  await press(page, 'button', departure);
  await page.getByRole('alertdialog').getByRole('button', { name: departure, exact: true }).press('Enter');
  await expect(page.getByRole('alertdialog')).toBeHidden();
  await expect(page.getByRole('button', { name: /^Record departure: / })).toBeHidden();
  await expectSomethingFocused(page);
  await expectUsable(page);

  await press(page, 'button', 'Sign a visitor in');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole('textbox')).toHaveCount(1);
  await expectUsable(page);
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
});

test('on a narrow phone both reports say their counts', async ({ page }) => {
  await open(page, '/reports/patrols?from=2027-01-04&to=2027-01-17', server());
  await expect(page.getByRole('table', { name: 'Patrol report' }).getByRole('row', { name: /Night patrol/ })).toContainText('75%');
  await expectUsable(page);
  await open(page, '/reports/incidents?from=2027-01-04&to=2027-01-17', server());
  await expect(page.getByRole('table', { name: 'Incident report' }).getByRole('row', { name: /High/ })).toContainText('12 minutes');
  await expectUsable(page);
});
