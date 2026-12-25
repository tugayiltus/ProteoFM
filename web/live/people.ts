import { expect, type APIRequestContext, type Page } from '@playwright/test';
import { mailbox, password } from './installation';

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
