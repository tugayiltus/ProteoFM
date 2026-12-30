import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { NORTH } from '../test/people';
import { LEAKS, offerTwoProcedures, PUMP_ROUND } from '../test/procedures';
import { FILTER_CHANGE, WINDOWS } from '../test/templates';
import { PUMP_CHECK } from '../test/workOrders';
import { BOUND, DIFFERENCE, PUMP_TEMPLATE, READING } from '../test/workProcedure';
import { expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const NARROW = { width: 320, height: 640 };
const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const TEMPLATES = `${ORG}/work-order-templates`;
const SAVED = { id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 };

test.beforeEach(({ page }) => page.setViewportSize(NARROW));

test('on a narrow screen the bound version is read and changed with the keyboard only', async ({ page }) => {
  const api = server().on({ [`GET ${ONE}`]: BOUND, [`GET ${ONE}/procedure`]: READING, [`PUT ${ONE}/procedure`]: SAVED });
  offerTwoProcedures(api);
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Questions of this version' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('1.1 Does the pump leak?')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await page.getByRole('button', { name: 'Change procedure' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Change procedure' });
  await dialog.getByRole('combobox', { name: /^Procedure/ }).focus();
  await searchFor(page, 'PMP');
  // The field first offers every procedure. It takes no key for a choice until the answer to the typed text is there.
  await expect(page.getByRole('option')).toHaveText([/PMP-1 Pump round/]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(dialog.getByRole('combobox', { name: /^Version/ })).toContainText('Version 2 (newest)');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(`PUT ${ONE}/procedure`)).toEqual([{ version: BOUND.version, procedure: { procedureId: PUMP_ROUND.id, number: 2 } }]);
});

test('on a narrow screen a template is compared, and a conflict is shown before the second yes', async ({ page }) => {
  let version = DIFFERENCE.version;
  const api = server().on({
    [`GET ${ONE}`]: { ...PUMP_CHECK, canBindProcedure: true },
    [`GET ${TEMPLATES}`]: { items: [PUMP_TEMPLATE], total: 1 },
    [`GET ${ONE}/template-difference`]: () => ({
      ...DIFFERENCE, version, current: { ...DIFFERENCE.current, ...(version > DIFFERENCE.version && { description: 'Written by somebody else.' }) },
    }),
    [`POST ${ONE}/template`]: (body) => {
      if ((body as { version: number }).version === version && version > DIFFERENCE.version) {
        return SAVED;
      }

      version = DIFFERENCE.version + 1;
      return problem(409, 'version.conflict');
    },
  });
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Apply a template' }).click();
  const dialog = page.getByRole('dialog', { name: 'Apply a template' });
  await dialog.getByRole('combobox', { name: /^Template/ }).click();
  await page.getByRole('option', { name: 'Pump template' }).click();
  await expect(dialog.getByText('Pump round, version 2')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await dialog.getByRole('button', { name: 'Replace and apply' }).click();
  await expect(dialog.getByText('Written by somebody else.')).toBeVisible();
  await expect(dialog.getByText('New since your last look')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Replace and apply' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(`POST ${ONE}/template`)).toHaveLength(2);
});

test('on a narrow screen a template gets a follow-up, and a circle keeps every entry', async ({ page }) => {
  const change = `PUT ${TEMPLATES}/${PUMP_TEMPLATE.id}`;
  const api = server().on({
    [`GET ${TEMPLATES}`]: { items: [PUMP_TEMPLATE, FILTER_CHANGE, WINDOWS], total: 3 },
    [change]: () => problem(409, 'work_order_template.circle', { errors: { followUps: ['work_order_template.circle'] } }),
  });
  await open(page, '/admin/templates', api);
  await page.getByRole('button', { name: 'Actions for Pump template' }).click();
  await page.getByRole('menuitem', { name: 'Edit' }).click();
  const dialog = page.getByRole('dialog', { name: 'Edit Pump template' });
  await dialog.getByRole('button', { name: 'Add follow-up' }).click();
  const second = dialog.getByRole('group', { name: 'Follow-up 2' });
  await second.getByRole('button', { name: /^Question/ }).click();
  await expect(page.getByRole('option', { name: 'Pressure' })).toBeVisible();
  // A question can open one template only.
  await expect(page.getByRole('option', { name: 'Does the pump leak?' })).toHaveCount(0);
  await page.getByRole('option', { name: 'Pressure' }).click();
  await second.getByRole('combobox', { name: /^Template for the follow-up/ }).click();
  await page.getByRole('option', { name: 'Windows' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(second.getByText(/^This template would lead back/).first()).toBeVisible();
  await expect(second.getByRole('button', { name: /^Question/ })).toContainText('Pressure');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  expect(api.sent(change)).toEqual([expect.objectContaining({
    followUps: [{ fieldId: LEAKS, templateId: FILTER_CHANGE.id }, expect.objectContaining({ templateId: WINDOWS.id })],
  })]);
});
