import { expect } from '@playwright/test';
import { administrator, expectLogo, mailbox, password, picture, sessionFile, signIn, test } from './installation';

test('a person resets the password by mail, signs in and changes the profile and the logo', async ({ page, request }, { project }) => {
  const organization = project.name;
  const newPassword = `${password}-${organization}`;
  await request.delete(`${mailbox}/api/v1/messages`);

  await page.goto('/forgot-password');
  await page.getByRole('textbox', { name: 'Organization' }).fill(organization);
  await page.getByRole('textbox', { name: 'Email address' }).fill(administrator(organization));
  await page.getByRole('button', { name: 'Send the link' }).click();
  await expect(page.getByText('If this account exists')).toBeVisible();

  let link = '';
  await expect(async () => {
    const message = await request.get(`${mailbox}/api/v1/message/latest`);
    expect(message.ok()).toBe(true);
    const { Text: text } = await message.json() as { Text: string };
    link = /https:\S+\/reset-password#\S+/.exec(text)?.[0] ?? '';
    expect(link).not.toBe('');
  }).toPass({ timeout: 20_000 });

  await page.goto(link);
  await page.getByLabel(/^New password/).fill(newPassword);
  await page.getByRole('button', { name: 'Save the new password' }).click();
  await expect(page.getByText('Your new password is saved.')).toBeVisible();

  await signIn(page, organization, newPassword);
  await page.getByRole('textbox', { name: /^Name/ }).fill(`Ada ${organization}`);
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('Your changes are saved.')).toBeVisible();

  await page.goto('/admin/organization');
  await page.locator('input[type=file]').setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: picture() });
  await page.getByRole('button', { name: 'Upload' }).click();
  await expect(page.getByText('The file is saved.')).toBeVisible();
  await expectLogo(page);
  await page.context().storageState({ path: sessionFile(organization) });
});
