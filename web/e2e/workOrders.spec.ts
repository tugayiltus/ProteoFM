import { expect, test } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { problem } from '../test/fakeApi';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { INSPECTION } from '../test/workCatalog';
import { CAN, DRIP, ECE, JOB, PUMP_CHECK, workItem } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const LIST = `GET /orgs/${NORTH.id}/work-orders`;
const CREATE = `POST /orgs/${NORTH.id}/work-orders`;
const CANCEL = `POST /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/cancel`;
const ASSIGN = `PUT /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/assignment`;
const ASSIGNEES = `GET /orgs/${NORTH.id}/work-orders/assignees`;
const CLAIM = `POST /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/claim`;

test('on a phone an asset gets new work', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [CREATE]: () => Response.json({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 1 }, { status: 201 }) });
  await open(page, `/assets/${BOOSTER.id}`, api);
  await page.getByRole('link', { name: 'New work order' }).click();

  await page.getByRole('textbox', { name: /^Subject/ }).fill(PUMP_CHECK.title);
  await page.getByRole('textbox', { name: /^Description/ }).fill(PUMP_CHECK.description);
  await page.getByRole('combobox', { name: /^Work type/ }).click();
  await page.getByRole('option', { name: 'Inspection' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Create the work order' }).click();

  await expect(page).toHaveURL(`/work-orders/${PUMP_CHECK.id}`);
  expect(api.sent(CREATE)).toEqual([expect.objectContaining({
    facilityId: SITE.id, locationId: null, assetId: BOOSTER.id, workTypeId: INSPECTION.id, title: PUMP_CHECK.title,
  })]);
});

test('on a phone work is cancelled with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [CANCEL]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Cancelled', version: 5 }) });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await page.getByRole('button', { name: 'More actions' }).press('Enter');
  await page.getByRole('menuitem', { name: 'Cancel the work order' }).press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Cancel the work order' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('Not needed');
  await dialog.getByRole('button', { name: 'Cancel the work order' }).focus();
  await page.keyboard.press('Enter');

  await expect(dialog).toBeHidden();
  expect(api.sent(CANCEL)).toEqual([{ version: PUMP_CHECK.version, reason: 'Not needed' }]);
});

test('on a phone work is given to a technician with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({
    [ASSIGN]: () => ({ ...PUMP_CHECK, assignee: ECE, status: 'Assigned', version: 5 }),
    [ASSIGNEES]: (_body, _path, query) => {
      const items = [CAN, ECE].filter((person) => person.name.includes(query?.get('search') ?? ''));
      return { items, total: items.length };
    },
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await page.getByRole('button', { name: 'Assign the work' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Assign the work' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('combobox', { name: /^Person/ }).focus();
  await searchFor(page, 'Ece');
  await expect(page.getByRole('option')).toHaveText([new RegExp(ECE.name)]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  // The chosen person takes the focus one frame later. Before that, it would take it back from the next button.
  await expect(dialog.getByRole('button', { name: new RegExp(`^Person.*${ECE.name}`) })).toBeFocused();
  await dialog.getByRole('button', { name: 'Assign the work' }).focus();
  await page.keyboard.press('Enter');

  await expect(dialog).toBeHidden();
  expect(api.sent(ASSIGN)).toHaveLength(1);
});

test('on a phone a technician takes work out of the queue', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const own = { ...PUMP_CHECK, canEdit: false, canCancel: false, canAssign: false, canClaim: true };
  const api = server().on({
    [`GET /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`]: () => own,
    [CLAIM]: () => problem(409, 'work_order.wrong_status'),
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Take this work' }).click();
  await expect(page.getByText('This work is no longer waiting in the queue.')).toBeVisible();
  expect(api.sent(CLAIM)).toEqual([{ version: PUMP_CHECK.version }]);
});

test('on a phone several records go to a technician, and the refused one says why', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const assign = `POST /orgs/${NORTH.id}/work-orders/bulk/assign`;
  const api = server().on({
    [assign]: () => [{ id: PUMP_CHECK.id, isDone: true, code: null }, { id: DRIP.id, isDone: false, code: 'work_order.wrong_status' }],
  });
  await open(page, '/work-orders', api);
  await page.getByRole('checkbox', { name: `Select ${PUMP_CHECK.title}` }).focus();
  await page.keyboard.press('Space');
  await page.getByRole('checkbox', { name: `Select ${DRIP.title}` }).check();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Assign the work' }).click();
  const dialog = page.getByRole('dialog', { name: 'Assign the work' });
  await dialog.getByRole('combobox', { name: /^Person/ }).fill('Ece');
  await page.getByRole('option', { name: ECE.name }).click();
  await dialog.getByRole('button', { name: 'Assign the work' }).click();

  await expect(dialog).toBeHidden();
  await expect(page.getByRole('list', { name: '1 record was not changed.' }).getByText(DRIP.title)).toBeVisible();
  await expect(page.getByRole('checkbox', { name: `Select ${DRIP.title}` })).toBeChecked();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  expect(api.sent(assign)).toHaveLength(1);
});

test('on a screen of 320 px all filters of the work open with the keyboard only and fit', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server();
  await open(page, '/work-orders', api);
  await page.getByRole('button', { name: 'Filters', exact: true }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('combobox', { name: /^Priority/ }).click();
  await page.getByRole('option', { name: 'High', exact: true }).click();
  await expect(page).toHaveURL('/work-orders?priority=High');
  await expect(page.getByRole('button', { name: 'Filters (1)' })).toBeVisible();
  await page.getByRole('button', { name: 'More filters' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('button', { name: /^Work type/ })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});

test('on a screen of 320 px work moves on the board with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const one = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
  const start = `POST ${one}/start`;
  let job: typeof JOB = { ...JOB, status: 'Assigned' };
  const api = server().on({
    [LIST]: (_body, _path, query) => {
      const items = query?.get('stage') === (job.status === 'Assigned' ? 'New' : 'Started') ? [workItem(job)] : [];
      return { items, total: items.length };
    },
    [`GET ${one}`]: () => job,
    [`GET ${one}/time-entries`]: () => ({ items: [], total: 0 }),
    [start]: () => {
      job = { ...JOB, version: JOB.version + 1 };
      return job;
    },
  });
  await open(page, '/work-orders', api);
  await page.getByRole('radio', { name: 'List' }).focus();
  await page.keyboard.press('ArrowRight');
  await expect(page).toHaveURL('/work-orders?view=board');
  const move = page.getByRole('region', { name: 'New', exact: true }).getByRole('button', { name: `Move ${JOB.title}` });
  await expect(move).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await move.focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Move the work' });
  await dialog.getByRole('button', { name: 'Start the work' }).focus();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.keyboard.press('Enter');
  await expect(dialog.getByText('Your changes are saved.')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('region', { name: 'Started', exact: true }).getByRole('button', { name: `Move ${JOB.title}` })).toBeFocused();
  expect(api.sent(start)).toHaveLength(1);
});

test('on a screen of 320 px a filter is kept under a name with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const filters = `/orgs/${NORTH.id}/saved-filters`;
  const id = '0199b3a0-0000-7000-8000-00000000f102';
  let kept: object[] = [];
  const api = server().on({
    [`GET ${filters}`]: () => ({ items: kept, total: kept.length }),
    [`POST ${filters}`]: (body) => {
      const created = { ...body as object, id, version: 1 };
      kept = [created];
      return Response.json(created, { status: 201 });
    },
  });
  await open(page, '/work-orders?priority=High', api);
  await page.getByRole('button', { name: 'Save this filter' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Save this filter' });
  await dialog.getByRole('textbox', { name: /^Name of the filter/ }).focus();
  await page.keyboard.type('Urgent');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page).toHaveURL(`/work-orders?priority=High&saved=${id}`);
  await expect(page.getByRole('button', { name: /^Saved filter/ })).toContainText('Urgent');
  expect(api.sent(`POST ${filters}`)).toEqual([{ name: 'Urgent', filter: { priority: 'High' } }]);
});
