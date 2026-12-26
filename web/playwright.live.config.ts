import { defineConfig, devices } from '@playwright/test';

// Tests against a running installation. tools/test-deployment.sh starts one and sets these addresses.
export default defineConfig({
  testDir: 'live',
  outputDir: '../artifacts/playwright-live',
  forbidOnly: Boolean(process.env.CI),
  workers: 1,
  // Longer than one wait for the check of a file and one for a message.
  timeout: 120_000,
  reporter: [['list']],
  use: {
    baseURL: process.env.PROTEOFM_URL,
    // The certificate comes from the installation's own authority. The script checks it against that authority.
    ignoreHTTPSErrors: true,
    locale: 'en',
    // No trace or screenshot: they would keep the password.
  },
  projects: [
    { name: 'chromium', use: devices['Desktop Chrome'] },
    { name: 'webkit', use: devices['Desktop Safari'] },
  ],
});
