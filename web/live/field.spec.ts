import { expect, type Browser, type Page } from '@playwright/test';
import { CHECKED, picture, sessionFile, test } from './installation';
import { change, join, made } from './people';

const TITLE = 'Pump is loud';
const REASON = 'Show the new bearing as well';
const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const MINUTES_OF_A_DAY = 1440;

interface Work {
  status: string;
  version: number;
  solution: string | null;
  sla: { startedAt: string; respondedAt: string | null; pausedAt: string | null; endedAt: string | null } | null;
}

/** The administrator prepares a site with a team, targets that count day and night, and work that needs a photo and a code. */
async function prepare(browser: Browser, organization: string) {
  const context = await browser.newContext({ storageState: sessionFile(organization) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}`;
  const add = <T = { id: string; version: number }>(address: string, data: unknown) => made<T>(request, 'POST', `${base}/${address}`, data);
  const facility = await add('locations', { kind: 'Facility', parentId: null, code: 'DOCK', name: 'Dock', timeZone: 'Europe/Istanbul' });
  const team = await add('teams', { facilityId: facility.id, name: 'Mechanics' });
  const category = await add('request-categories', { name: 'Pumps', priority: 'High', requiresPhoto: true, requiresClosureCode: true });
  const workType = await add('work-types', { name: 'Pump repair' });
  await add('closure-codes', { name: 'Part replaced' });

  const calendar = await add<{ id: string; seriesId: string; version: number }>('sla/calendars', {
    name: 'Day and night', timeZone: 'Europe/Istanbul', holidays: [], seriesId: null,
    hours: DAYS.map((day) => ({ day, fromMinute: 0, toMinute: MINUTES_OF_A_DAY })),
  });
  await add(`sla/calendars/${calendar.id}/publish`, { version: calendar.version });
  const policy = await add('sla/policies', {
    facilityId: facility.id, calendarSeriesId: calendar.seriesId, pausingReasons: ['Parts'],
    targets: [{ priority: 'High', responseMinutes: 60, resolutionMinutes: 240 }],
  });
  await add(`sla/policies/${policy.id}/publish`, { version: policy.version });

  const grant = (role: string) => ({ role, facilityId: facility.id });
  // Mert could review work, but not the work that Mert has done.
  const people = { mert: ['Technician', 'Planner'], tess: ['Technician'], pelin: ['Planner'] };
  for (const [name, roles] of Object.entries(people)) {
    await add('invitations', { email: `${name}@${organization}.test`, grants: roles.map(grant) });
  }

  const makeWork = async () => {
    const memberIds: string[] = [];
    for (const name of ['mert', 'tess']) {
      const { items } = await (await request.get(`${base}/members`, { params: { search: `${name}@${organization}.test` } })).json() as { items: { id: string }[] };
      memberIds.push(...items.map((member) => member.id));
    }
    await made(request, 'PUT', `${base}/teams/${team.id}/members`, { version: team.version, memberIds });
    return add('work-orders', {
      facilityId: facility.id, locationId: null, assetId: null, categoryId: category.id, workTypeId: workType.id, priority: 'High',
      title: TITLE, description: 'It hums since Monday.', dueAt: null, estimateMinutes: null, remindAt: null,
      assignment: { assigneeId: null, teamId: team.id, departmentId: null },
    });
  };
  return { base, makeWork, close: () => context.close() };
}

async function addPhoto(page: Page, name: string) {
  await page.locator('input[type=file]').setInputFiles({ name, mimeType: 'image/png', buffer: picture() });
  await page.getByRole('button', { name: 'Upload' }).click();
  await expect(page.getByRole('link', { name })).toBeVisible(CHECKED);
}

async function submit(page: Page, solution: string) {
  await page.getByRole('button', { name: 'Submit for review' }).click();
  const dialog = page.getByRole('dialog', { name: 'Submit for review' });
  await dialog.getByRole('textbox', { name: /^What was done\?/ }).fill(solution);
  await dialog.getByRole('button', { name: /^Closure code/ }).click();
  await page.getByRole('option', { name: 'Part replaced' }).click();
  await dialog.getByRole('button', { name: 'Submit for review' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText('The work waits for a review.')).toBeVisible();
}

/** Returns or reopens the work with a reason. */
async function sendBack(page: Page, step: 'Return the work' | 'Reopen the work') {
  await page.getByRole('button', { name: step }).click();
  const dialog = page.getByRole('dialog', { name: step });
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill(REASON);
  await dialog.getByRole('button', { name: step }).click();
  await expect(dialog).toBeHidden();
}

/** The worker writes notifications a moment after the change. */
const expectNotified = (page: Page, text: string) => expect(async () => {
  await page.goto('/notifications');
  await expect(page.getByText(text).first()).toBeVisible({ timeout: 2_000 });
}).toPass({ timeout: 30_000 });

test('work is taken once, done with proof, reviewed by somebody else and opened again', async ({ browser, page: mert }, { project }) => {
  test.slow();
  const organization = project.name;
  const setup = await prepare(browser, organization);
  const [tess, pelin] = [await (await browser.newContext()).newPage(), await (await browser.newContext()).newPage()];
  await join(mert, `mert@${organization}.test`, 'Mert');
  await join(tess, `tess@${organization}.test`, 'Tess');
  await join(pelin, `pelin@${organization}.test`, 'Pelin');
  const { id, version } = await setup.makeWork();
  await setup.close();
  const address = `${setup.base}/work-orders/${id}`;
  const read = async () => await (await pelin.request.get(address)).json() as Work;

  // Both technicians see the open work. Only the first one gets it.
  await tess.goto(`/work-orders/${id}`);
  await expect(tess.getByRole('button', { name: 'Take this work' })).toBeVisible();
  await mert.goto(`/work-orders/${id}`);
  await mert.getByRole('button', { name: 'Take this work' }).click();
  await expect(mert.getByRole('button', { name: 'Take this work' })).toBeHidden();
  const late = await change(tess.request, 'POST', `${address}/claim`, { version });
  expect([403, 404, 409], await late.text()).toContain(late.status());

  await mert.goto(`/field/my-jobs/${id}`);
  await mert.getByRole('button', { name: 'Mark as seen' }).click();
  await expect(mert.getByRole('button', { name: 'Mark as seen' })).toBeHidden();
  await mert.getByRole('button', { name: 'Start the work' }).click();
  await mert.getByRole('button', { name: 'Pause the work' }).click();
  const pause = mert.getByRole('dialog', { name: 'Pause the work' });
  await pause.getByRole('combobox', { name: /^Reason/ }).click();
  await mert.getByRole('option', { name: 'Waiting for parts' }).click();
  await pause.getByRole('button', { name: 'Pause the work' }).click();
  await expect(mert.getByRole('button', { name: 'Continue the work' })).toBeVisible();
  expect((await read()).sla?.pausedAt).not.toBeNull();
  await mert.getByRole('button', { name: 'Continue the work' }).click();
  await expect(mert.getByRole('button', { name: 'Pause the work' })).toBeVisible();
  expect((await read()).sla?.pausedAt).toBeNull();

  // Without a photo the server refuses, and with one the work goes to the review.
  const { version: current } = await read();
  const bare = await change(mert.request, 'POST', `${address}/submit`, { version: current, solution: 'New bearing', closureCodeId: null });
  expect(bare.status()).toBe(422);
  expect(await bare.text()).toContain('work_order.photo_required');
  await addPhoto(mert, 'before.png');
  await submit(mert, 'New bearing');

  // Mert is a planner too, but cannot close the work that Mert has done.
  await mert.goto(`/work-orders/${id}`);
  await expect(mert.getByRole('heading', { level: 1, name: TITLE })).toBeVisible();
  await expect(mert.getByRole('button', { name: 'Close the work' })).toHaveCount(0);
  const own = await change(mert.request, 'POST', `${address}/close`, { version: (await read()).version });
  expect(own.status(), await own.text()).toBe(403);

  await expectNotified(pelin, 'Work waits for your review');
  await pelin.goto(`/work-orders/${id}`);
  await expect(pelin.getByRole('link', { name: 'before.png' })).toBeVisible();
  await sendBack(pelin, 'Return the work');

  await expectNotified(mert, 'Your work was returned');
  await mert.goto(`/field/my-jobs/${id}`);
  await expect(mert.getByText(REASON)).toBeVisible();
  await expect(mert.getByRole('link', { name: 'before.png' })).toBeVisible();
  await mert.getByRole('button', { name: 'Continue the work' }).click();
  await addPhoto(mert, 'after.png');
  await submit(mert, 'New bearing and new oil');

  await pelin.goto(`/work-orders/${id}`);
  for (const photo of ['before.png', 'after.png']) await expect(pelin.getByRole('link', { name: photo })).toBeVisible();
  await pelin.getByRole('button', { name: 'Close the work' }).click();
  await expect(pelin.getByRole('button', { name: 'Reopen the work' })).toBeVisible();
  const closed = await read();
  expect(closed).toMatchObject({ status: 'Closed', solution: 'New bearing and new oil' });
  expect(closed.sla?.respondedAt).not.toBeNull();
  expect(closed.sla?.endedAt).not.toBeNull();

  // Opening it again starts a period of its own. tools/test-deployment.sh looks at the first one in the database.
  await sendBack(pelin, 'Reopen the work');
  await expect.poll(async () => (await read()).sla?.endedAt).toBeNull();
  const reopened = await read();
  expect(Date.parse(reopened.sla?.startedAt ?? '')).toBeGreaterThanOrEqual(Date.parse(closed.sla?.endedAt ?? ''));
  await expectNotified(mert, 'Work was opened again');
  await tess.context().close();
  await pelin.context().close();
});
