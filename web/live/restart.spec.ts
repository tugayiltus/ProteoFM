import { expect } from '@playwright/test';
import { expectLogo, sessionFile, test } from './installation';

test('the session, the profile and the logo survive a restart', async ({ browser }, { project }) => {
  const context = await browser.newContext({ storageState: sessionFile(project.name) });
  const page = await context.newPage();
  await page.goto('/profile');
  await expect(page.getByRole('textbox', { name: /^Name/ })).toHaveValue(`Ada ${project.name}`);
  await expectLogo(page);
  await context.close();
});
