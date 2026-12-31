import { expect, type APIRequestContext, type Browser, type Page } from '@playwright/test';
import { mailbox, password, sessionFile } from './installation';

export interface Row { id: string; version: number }
export interface Rows<T> { items: T[] }

/** Sends a change as the person of this browser and gives the answer back. */
export async function change(request: APIRequestContext, method: 'POST' | 'PUT', address: string, data: unknown) {
  const { token } = await (await request.get('/api/v1/antiforgery')).json() as { token: string };
  return request.fetch(address, { method, data, headers: { 'X-CSRF-TOKEN': token } });
}

export async function made<T>(request: APIRequestContext, method: 'POST' | 'PUT', address: string, data: unknown) {
  const answer = await change(request, method, address, data);
  expect(answer.ok(), `${method} ${address}: ${await answer.text()}`).toBe(true);
  return await answer.json() as T;
}

/** A window of the administrator, who prepares what a test starts from. */
export async function administer(browser: Browser, organization: string) {
  const context = await browser.newContext({ storageState: sessionFile(organization) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}`;
  const read = async <T>(address: string) => await (await request.get(`${base}/${address}`)).json() as T;
  const add = <T = Row>(address: string, data: unknown) => made<T>(request, 'POST', `${base}/${address}`, data);
  const put = (address: string, data: unknown) => made(request, 'PUT', `${base}/${address}`, data);
  const memberOf = async (name: string) => {
    const { items: [member] } = await read<Rows<{ id: string }>>(`members?search=${name}@${organization}.test`);
    return member?.id ?? '';
  };
  return { context, base, read, add, put, memberOf };
}

/** Follows the link of the invitation and makes the account. */
export async function join(page: Page, email: string, name: string) {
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

export async function choose(page: Page, field: RegExp, entry: string) {
  await page.getByRole('combobox', { name: field }).fill(entry);
  await page.getByRole('option', { name: entry }).click();
  // The field takes the focus back one frame later, which would close the list of the next field.
  await expect(page.getByRole('button', { name: new RegExp(`${field.source}.*${entry}`) })).toBeFocused();
}

export async function submit(page: Page, solution: string) {
  await page.getByRole('button', { name: 'Submit for review' }).click();
  const dialog = page.getByRole('dialog', { name: 'Submit for review' });
  await dialog.getByRole('textbox', { name: /^What was done\?/ }).fill(solution);
  await dialog.getByRole('button', { name: 'Submit for review' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText('The work waits for a review.')).toBeVisible();
}

export async function closeWork(page: Page, work: string) {
  await page.goto(`/work-orders/${work}`);
  await page.getByRole('button', { name: 'Close the work' }).click();
  await expect(page.getByRole('button', { name: 'Reopen the work' })).toBeVisible();
}
