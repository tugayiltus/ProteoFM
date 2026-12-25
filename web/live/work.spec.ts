import { expect, type APIRequestContext, type Browser, type Page } from '@playwright/test';
import { mailbox, password, picture, sessionFile, test } from './installation';

const NOTE = 'Ask the landlord about the bill';
const MESSAGE = 'Somebody comes today';

/** Sends a change as the person of this browser and gives the answer back. */
async function change(request: APIRequestContext, method: 'POST' | 'PUT', address: string, data: unknown) {
  const { token } = await (await request.get('/api/v1/antiforgery')).json() as { token: string };
  return request.fetch(address, { method, data, headers: { 'X-CSRF-TOKEN': token } });
}

async function made<T>(request: APIRequestContext, method: 'POST' | 'PUT', address: string, data: unknown) {
  const answer = await change(request, method, address, data);
  expect(answer.ok(), `${method} ${address}: ${await answer.text()}`).toBe(true);
  return await answer.json() as T;
}

/** Follows the link of the invitation and makes the account. */
async function join(page: Page, email: string, name: string) {
  let link = '';
  await expect(async () => {
    const found = await page.request.get(`${mailbox}/api/v1/search`, { params: { query: `to:${email}` } });
    const { messages } = await found.json() as { messages: { ID: string }[] };
    const message = await page.request.get(`${mailbox}/api/v1/message/${messages[0]?.ID ?? ''}`);
    const { Text: text } = await message.json() as { Text: string };
    link = /https:\S+\/invitations\/accept#\S+/.exec(text)?.[0] ?? '';
    expect(link).not.toBe('');
  }).toPass({ timeout: 20_000 });
  await page.goto(link);
  await page.getByRole('textbox', { name: /^Your name|^Name/ }).fill(name);
  await page.getByLabel(/^Password/).fill(`${password}-${name}`);
  await page.getByRole('button', { name: 'Create the account' }).click();
  await expect(page).toHaveURL('/');
}

async function choose(page: Page, field: RegExp, entry: string) {
  await page.getByRole('combobox', { name: field }).fill(entry);
  await page.getByRole('option', { name: entry }).click();
  // The field takes the focus back one frame later, which would close the list of the next field.
  await expect(page.getByRole('button', { name: new RegExp(`${field.source}.*${entry}`) })).toBeFocused();
}

/** The administrator prepares a site with a team, a category and three invitations. */
async function prepare(browser: Browser, organization: string) {
  const context = await browser.newContext({ storageState: sessionFile(organization) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}`;
  const site = await made<{ id: string }>(request, 'POST', `${base}/locations`, {
    kind: 'Facility', parentId: null, code: 'HARBOR', name: 'Harbor', timeZone: 'Europe/Istanbul',
  });
  await made(request, 'POST', `${base}/request-categories`, { name: 'Water', priority: 'High' });
  const team = await made<{ id: string; version: number }>(request, 'POST', `${base}/teams`, { facilityId: site.id, name: 'Plumbers' });
  for (const role of ['Requester', 'Planner', 'Technician']) {
    await made(request, 'POST', `${base}/invitations`, {
      email: `${role.toLowerCase()}@${organization}.test`, grants: [{ role, facilityId: site.id }],
    });
  }

  const addToTeam = async (email: string) => {
    const { items } = await (await request.get(`${base}/members`, { params: { search: email } })).json() as { items: { id: string }[] };
    await made(request, 'PUT', `${base}/teams/${team.id}/members`, { version: team.version, memberIds: items.map((member) => member.id) });
  };
  return { base, addToTeam, close: () => context.close() };
}

test('a request with a photo is approved for a team and taken by a member, under one number', async ({ browser, page }, { project }) => {
  test.slow();
  const organization = project.name;
  const setup = await prepare(browser, organization);
  const [planner, technician] = [await (await browser.newContext()).newPage(), await (await browser.newContext()).newPage()];
  await join(page, `requester@${organization}.test`, 'Rana');
  await join(planner, `planner@${organization}.test`, 'Pia');
  await join(technician, `technician@${organization}.test`, 'Tom');
  await setup.addToTeam(`technician@${organization}.test`);
  await setup.close();

  await page.goto('/portal/requests/new');
  await choose(page, /^Place/, 'Harbor');
  await choose(page, /^Category/, 'Water');
  await page.getByRole('textbox', { name: /^Subject/ }).fill('Tap drips');
  await page.getByRole('textbox', { name: /^Description/ }).fill('The tap in the kitchen drips all day.');
  await page.getByRole('button', { name: 'Send the request' }).click();
  await expect(page).toHaveURL(/\/portal\/requests\/[0-9a-f-]{36}$/);
  const id = page.url().split('/').pop() ?? '';
  await page.locator('input[type=file]').setInputFiles({ name: 'tap.png', mimeType: 'image/png', buffer: picture() });
  await page.getByRole('button', { name: 'Upload' }).click();
  await expect(page.getByRole('link', { name: 'tap.png' })).toBeVisible();
  const number = await page.getByText(/^\D*\d{4}-\d+$/).first().innerText();

  await planner.goto('/operations/approvals');
  await planner.getByRole('button', { name: 'Decide on Tap drips' }).click();
  const dialog = planner.getByRole('dialog', { name: 'Tap drips' });
  await expect(dialog.getByRole('link', { name: 'tap.png' })).toBeVisible();
  await dialog.getByRole('textbox', { name: /^Message/ }).fill(MESSAGE);
  await dialog.getByRole('textbox', { name: /^Internal note/ }).fill(NOTE);
  await choose(planner, /^Team/, 'Plumbers');
  await dialog.getByRole('button', { name: 'Approve' }).click();
  await expect(dialog).toBeHidden();
  // The same decision once more changes nothing, and there is still one record.
  const { workType, team } = await (await planner.request.get(`${setup.base}/work-orders/${id}`)).json() as Record<'workType' | 'team', { id: string }>;
  const again = await change(planner.request, 'POST', `${setup.base}/work-orders/${id}/approve`, {
    version: 1, priority: 'High', workTypeId: workType.id, assignment: { assigneeId: null, teamId: team.id, departmentId: null },
    message: null, internalNote: null,
  });
  expect(again.status(), await again.text()).toBe(409);
  const work = await (await planner.request.get(`${setup.base}/work-orders`)).json() as { items: { id: string; number: string }[] };
  expect(work.items).toEqual([expect.objectContaining({ id, number })]);

  await technician.goto(`/work-orders/${id}`);
  await expect(technician.getByText(NOTE)).toBeVisible();
  await technician.getByRole('button', { name: 'Take this work' }).click();
  await expect(technician.getByRole('button', { name: 'Take this work' })).toBeHidden();
  await expect(technician.getByText('Tom').first()).toBeVisible();

  const [answer] = await Promise.all([
    page.waitForResponse((response) => response.url().endsWith(`/requests/mine/${id}`)),
    page.reload(),
  ]);
  await expect(page.getByText(number)).toBeVisible();
  await expect(page.getByText(MESSAGE)).toBeVisible();
  const text = await answer.text();
  expect(text).toContain(MESSAGE);
  for (const secret of [NOTE, 'internalNote', 'Tom', 'Plumbers']) expect(text).not.toContain(secret);
  await expect(page.getByText(NOTE)).toHaveCount(0);
  const inside = await page.request.get(`${setup.base}/work-orders/${id}`);
  expect([403, 404]).toContain(inside.status());
  await planner.context().close();
  await technician.context().close();
});
