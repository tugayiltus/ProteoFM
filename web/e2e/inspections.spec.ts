import { expect, test, type Page } from '@playwright/test';
import { answered, DRY, evidence, FAILED, FULL_FORM, INSPECTIONS, inspectionServer, OPEN, signature, SIGNED, TOO_HIGH, withManual } from '../test/inspections';
import { NORTH } from '../test/people';
import { CAUSE, LEAKS, PRESSURE } from '../test/procedures';
import { FIRST_STOP, ROUNDS, roundServer, SECOND_STOP, WAITING_ROUND } from '../test/rounds';
import { PUMP_CHECK } from '../test/workOrders';
import { BOUND } from '../test/workProcedure';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, picture, server } from './app';

const ONE = `${INSPECTIONS}/${OPEN.id}`;
const PAGE = `/inspections/${OPEN.id}`;
const WORK = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, role: 'button' | 'radio' | 'link', name: string, key = 'Enter') => {
  await page.getByRole(role, { name, exact: true }).focus();
  await page.keyboard.press(key);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone the inspection is started from the work, filled in, signed and handed in with the keyboard', async ({ page }) => {
  const { routes, state, details } = inspectionServer();
  const api = server().on({
    ...routes,
    [`GET ${WORK}`]: { ...BOUND, status: 'InProgress', canWork: true, canBindProcedure: false },
    [`GET ${INSPECTIONS}`]: { items: [], total: 0 },
    [`POST ${INSPECTIONS}`]: () => details(),
    [`GET /orgs/${NORTH.id}/files/${evidence(0).id}/thumbnail`]: picture,
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await press(page, 'button', 'Start the inspection');
  await expect(page).toHaveURL(PAGE);
  await expect(page.getByRole('heading', { level: 1, name: 'Pump round' })).toBeVisible();
  await expectUsable(page);

  await press(page, 'radio', 'Yes', 'Space');
  await page.getByRole('textbox', { name: /Where does it leak/ }).focus();
  await page.keyboard.type('At the seal');
  await expect(page.getByRole('group', { name: 'Where does it leak?' }).getByText('Saved', { exact: true })).toBeVisible();
  expect(api.sent(`PUT ${ONE}/answers/${CAUSE}`)).toHaveLength(1);

  // The signature is still missing, and the list leads there.
  await press(page, 'button', 'Hand in the inspection');
  await expect(page.getByText('Complete these questions first.')).toBeVisible();
  await expectUsable(page);
  await page.getByRole('button', { name: /^Signature of the technician/ }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('group', { name: 'Signature of the technician' }).getByRole('button', { name: 'Draw', exact: true })).toBeFocused();
  await press(page, 'button', 'Type the name');
  await page.getByRole('textbox', { name: /^Full name/ }).focus();
  await page.keyboard.type('Can Demir');
  await page.getByRole('textbox', { name: /^Your role/ }).focus();
  await page.keyboard.type('Technician');
  await press(page, 'button', 'Sign');
  await expect(page.getByText('Valid for the present answers')).toBeVisible();
  await expect(page.getByText('The name was typed, not drawn.')).toBeVisible();
  expect(state.pieces.map(({ fieldId, file }) => [fieldId, file?.name, file?.contentType])).toEqual([[SIGNED, 'signature-typed.png', 'image/png']]);
  await expectUsable(page);

  await press(page, 'button', 'Hand in the inspection');
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await dialog.getByRole('button', { name: 'Hand in the inspection' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Handed in', { exact: true })).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  await expect(page.getByRole('heading', { level: 1, name: 'Pump round' })).toBeFocused();
  await expectUsable(page);
});

test('after a lost connection the answer is still there and is saved once', async ({ page }) => {
  const { routes, state } = inspectionServer();
  const api = server().on(routes);
  await open(page, PAGE, api);
  const lostKeys: (string | undefined)[] = [];
  const address = `**/answers/${LEAKS}`;
  await page.route(address, async (route) => {
    lostKeys.push(route.request().headers()['idempotency-key']);
    await route.abort('internetdisconnected');
  });
  await press(page, 'radio', 'Yes', 'Space');
  await expect(page.getByText('1 answer is not saved')).toBeVisible();
  await expect(page.getByRole('radio', { name: 'Yes', exact: true })).toBeChecked();
  await expectUsable(page);
  await press(page, 'link', 'All inspections');
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('button', { name: 'Cancel' }).focus();
  await page.keyboard.press('Enter');
  // The closing dialog gives the focus back to the link. The next key must not land there.
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('link', { name: 'All inspections', exact: true })).toBeFocused();
  await expect(page).toHaveURL(PAGE);

  await page.unroute(address);
  await press(page, 'button', 'Save all again');
  await expect(page.getByText('1 answer is not saved')).toBeHidden();
  expect(state.answers).toHaveLength(1);
  const sent = api.calls.filter(({ route }) => route === `PUT ${ONE}/answers/${LEAKS}`).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(sent).toEqual([lostKeys[0]]);
});

test('on a phone a round goes from checkpoint to checkpoint with the keyboard', async ({ page }) => {
  const { routes, handIn } = roundServer({ inspection: OPEN.id });
  const { routes: inspection } = inspectionServer({ item: { ...OPEN, work: null, roundId: WAITING_ROUND.id } });
  const api = server().on({ ...inspection, ...routes });
  const round = `/inspection-rounds/${WAITING_ROUND.id}`;
  await open(page, round, api);
  await expect(page.getByRole('heading', { level: 1, name: 'Morning round' })).toBeVisible();
  await expect(page.getByText('0 of 2 settled')).toBeVisible();
  // What to do now is on the first screen of a phone.
  await expect(page.getByRole('button', { name: 'Begin the inspection here' })).toBeInViewport();
  await expectUsable(page);
  await press(page, 'button', 'Begin the inspection here');
  await expect(page).toHaveURL(PAGE);

  handIn(FIRST_STOP.id, 100);
  await press(page, 'link', 'Back to the round');
  await expect(page).toHaveURL(round);
  await expect(page.getByText('1 of 2 settled')).toBeVisible();
  await press(page, 'button', 'Go on without an inspection');
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await dialog.getByRole('radio', { name: /^Not applicable/ }).focus();
  await page.keyboard.press('Space');
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('The floor is closed.');
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByText('2 of 2 settled')).toBeVisible();
  await expect(page.getByText('The floor is closed.')).toBeVisible();
  // The buttons have gone with the last checkpoint, and the focus goes to what follows them, not to the top of the page.
  await expect(page.getByRole('link', { name: 'Morning round' })).toBeFocused();
  expect(api.sent(`POST ${ROUNDS}/${WAITING_ROUND.id}/checkpoints/${SECOND_STOP.id}/settle`)).toEqual([
    { outcome: 'NotApplicable', reason: 'The floor is closed.' },
  ]);
  await expectUsable(page);
});

test('a finished inspection shows its result on a phone', async ({ page }) => {
  await open(page, `/inspections/${FAILED.id}`, server());
  await expect(page.getByText('20 of 30')).toBeVisible();
  await expect(page.getByRole('heading', { level: 1, name: 'Pump round' })).toBeVisible();
  await expectUsable(page);
});

test('on a phone the button that hands in stays at the lower edge, and no question shows below it', async ({ page }) => {
  await open(page, PAGE, server().on(inspectionServer().routes));
  const bar = page.getByRole('button', { name: 'Hand in the inspection' }).locator('xpath=..');
  await expect(bar).toBeInViewport();
  const lowerEdge = await bar.evaluate((element) => Math.round(element.getBoundingClientRect().bottom));
  expect(lowerEdge).toBe(NARROW_SCREEN.height);
});

test('on a phone the manual is confirmed, and a value outside the range takes the serial number along', async ({ page }) => {
  const { routes } = inspectionServer({
    definition: withManual(FULL_FORM), answers: [answered(DRY), answered(TOO_HIGH)],
    pieces: [evidence(0, { fieldId: SIGNED, signature: signature(true) })],
  });
  const api = server().on({ ...routes, [`GET /orgs/${NORTH.id}/files/${evidence(0).id}/thumbnail`]: picture });
  await open(page, PAGE, api);
  await press(page, 'button', 'I have looked at it');
  await expect(page.getByText(/^Looked at by Can Demir, /)).toBeVisible();
  await expect(page.getByRole('spinbutton', { name: 'Pressure', exact: true })).toBeFocused();
  await page.getByRole('textbox', { name: /^Serial number of the piece/ }).focus();
  await page.keyboard.insertText('SN-7');
  await page.getByRole('checkbox', { name: /^Needs a service/ }).focus();
  await page.keyboard.press('Space');
  await expectUsable(page);

  await press(page, 'button', 'Hand in the inspection');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Hand in the inspection' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Handed in', { exact: true })).toBeVisible();
  expect(api.sent(`POST ${ONE}/submit`)).toEqual([{ version: 2, followUps: [{ fieldId: PRESSURE, serial: 'SN-7', needsService: true }] }]);
  await expect(page.getByText(/^Looked at by Can Demir, /)).toBeVisible();
  await expectUsable(page);
});
