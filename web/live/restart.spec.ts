import { expect } from '@playwright/test';
import { sessionFile, test } from './installation';

test('the session and the profile survive a restart', async ({ browser }, { project }) => {
  const context = await browser.newContext({ storageState: sessionFile(project.name) });
  const page = await context.newPage();
  await page.goto('/profile');
  await expect(page.getByRole('textbox', { name: /^Name/ })).toHaveValue(`Ada ${project.name}`);
  await context.close();
});
