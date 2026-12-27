import { expect, type Browser } from '@playwright/test';
import { CHECKED, picture, sessionFile, test } from './installation';
import { join, made } from './people';

const TEXT = 'The lift is stuck between two floors.';
const ANSWER = 'I am on my way.';
const MISSED = 'Bring the long ladder.';
const CLOSED = 'You do not take part in this conversation';

/** The administrator prepares a facility with a department and invites two people. */
async function prepare(browser: Browser, organization: string) {
  const context = await browser.newContext({ storageState: sessionFile(organization) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}`;
  const facility = await made<{ id: string }>(request, 'POST', `${base}/locations`, {
    kind: 'Facility', parentId: null, code: 'TOWER', name: 'Tower', timeZone: 'Europe/Istanbul',
  });
  const department = await made<{ id: string; version: number }>(request, 'POST', `${base}/departments`, { code: 'LIFTS', name: 'Lifts' });
  for (const name of ['mia', 'noah']) {
    await made(request, 'POST', `${base}/invitations`, {
      email: `${name}@${organization}.test`, grants: [{ role: 'Technician', facilityId: facility.id }],
    });
  }

  const member = async (name: string) => {
    const { items } = await (await request.get(`${base}/members`, { params: { search: `${name}@${organization}.test` } })).json() as {
      items: { id: string; version: number }[];
    };
    const [found] = items;
    if (!found) throw new Error(`${name} is no member`);
    return found;
  };
  let { version } = department;
  const setDepartment = async (...names: string[]) => {
    const memberIds = (await Promise.all(names.map(member))).map(({ id: person }) => person);
    ({ version } = await made<{ version: number }>(request, 'PUT', `${base}/departments/${department.id}/members`, { version, memberIds }));
  };
  const deactivate = async (name: string) => {
    const { id: person, version: known } = await member(name);
    await made(request, 'POST', `${base}/members/${person}/deactivate`, { version: known });
  };
  return { setDepartment, deactivate, close: () => context.close() };
}

test('two people write to each other, and nothing stays on the screen of somebody who has left', async ({ browser, page: mia }, { project }) => {
  test.slow();
  const organization = project.name;
  const setup = await prepare(browser, organization);
  const window = await browser.newContext();
  const noah = await window.newPage();
  await join(mia, `mia@${organization}.test`, 'Mia');
  await join(noah, `noah@${organization}.test`, 'Noah');
  await setup.setDepartment('mia', 'noah');

  // Noah looks at another page. His navigation learns of the message without a reload.
  await noah.goto('/profile');
  await expect(noah.getByRole('heading', { level: 1 })).toBeVisible();
  await mia.goto('/messages');
  await mia.getByRole('button', { name: 'New conversation' }).click();
  const dialog = mia.getByRole('dialog', { name: 'New conversation' });
  await dialog.getByRole('button', { name: /Noah/ }).click();
  await dialog.getByRole('button', { name: 'Open the conversation' }).click();
  await expect(mia).toHaveURL(/\/messages\/[0-9a-f-]{36}$/);
  const direct = mia.url();
  await expect(mia.getByText('Online', { exact: true })).toBeVisible(CHECKED);

  await mia.getByRole('button', { name: 'Add files or a recording' }).click();
  await mia.locator('input[type=file]').setInputFiles({ name: 'lift.png', mimeType: 'image/png', buffer: picture() });
  await mia.getByRole('button', { name: 'Upload' }).click();
  await expect(mia.getByRole('button', { name: '1 file added' })).toBeVisible();
  await mia.getByRole('textbox', { name: 'Message' }).fill(TEXT);
  await mia.getByRole('button', { name: 'Send' }).click();
  await expect(mia.getByText('Sent', { exact: true })).toBeVisible();

  await expect(noah.getByRole('navigation', { name: 'Main navigation' }).getByText('1 unread')).toBeVisible(CHECKED);
  await noah.goto('/messages');
  await noah.getByRole('link', { name: /Mia/ }).click();
  const thread = noah.getByRole('group', { name: 'Conversation: Mia' });
  await expect(thread.getByText(TEXT)).toBeVisible();
  // The picture opens after its check, without a reload.
  await expect(thread.getByRole('link', { name: 'lift.png' })).toBeVisible(CHECKED);
  await expect(noah.getByRole('navigation', { name: 'Main navigation' }).getByText('1 unread')).toBeHidden();
  await noah.getByRole('textbox', { name: 'Message' }).fill(ANSWER);
  await noah.getByRole('button', { name: 'Send' }).click();
  await expect(mia.getByRole('group', { name: 'Conversation: Noah' }).getByText(ANSWER)).toBeVisible(CHECKED);

  // The department has a conversation of its own. Whoever leaves it loses the open page at once.
  for (const person of [mia, noah]) {
    await person.goto('/messages');
    await person.getByRole('button', { name: 'New conversation' }).click();
    const choice = person.getByRole('dialog', { name: 'New conversation' });
    // This list has no search, so it is a button and takes no text.
    const field = choice.getByRole('combobox', { name: /^Department/ });
    await field.click();
    await person.getByRole('option', { name: 'Lifts' }).click();
    await expect(field).toHaveText(/Lifts/);
    await choice.getByRole('button', { name: 'Open the conversation' }).click();
    await expect(person.getByRole('heading', { level: 1, name: 'Lifts' })).toBeVisible();
  }
  await mia.getByRole('textbox', { name: 'Message' }).fill(MISSED);
  await mia.getByRole('button', { name: 'Send' }).click();
  await expect(noah.getByRole('group').getByText(MISSED)).toBeVisible(CHECKED);
  await setup.setDepartment('mia');
  await expect(noah.getByRole('heading', { name: CLOSED })).toBeVisible(CHECKED);
  await expect(noah.getByText(MISSED)).toHaveCount(0);

  // The end of the membership closes everything else.
  await noah.goto(direct);
  await expect(noah.getByText(TEXT)).toBeVisible();
  await setup.deactivate('noah');
  await expect(noah.getByText(TEXT)).toHaveCount(0, CHECKED);
  await expect(noah.getByText(ANSWER)).toHaveCount(0);
  await window.close();
  await setup.close();
});
