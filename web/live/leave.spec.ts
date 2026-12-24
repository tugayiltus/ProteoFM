import { expect } from '@playwright/test';
import { sessionFile, test } from './installation';

// Runs last, because it ends the session that the other tests keep.
test('a person changes the organization and signs out', async ({ browser }, { project }) => {
  const context = await browser.newContext({ storageState: sessionFile(project.name) });
  const page = await context.newPage();
  await page.goto('/organizations/select');
  await page.getByRole('button', { name: 'Open Organization south' }).click();
  await expect(page.getByText('You are working in Organization south.')).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/sign-in/);
  await page.goto('/profile');
  await expect(page).toHaveURL(/\/sign-in/);
  await context.close();
});
