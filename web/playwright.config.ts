import { defineConfig, devices } from '@playwright/test';

const PORT = 4373;
const isCi = Boolean(process.env.CI);

// The app is a production build with the trial pages. The tests answer its requests, so no server or database runs.
export default defineConfig({
  testDir: 'e2e',
  outputDir: '../artifacts/playwright',
  fullyParallel: true,
  forbidOnly: isCi,
  // Four browsers on the four processors of a GitHub machine made a sound test last longer than its limit.
  workers: isCi ? 2 : 4,
  reporter: [['list']],
  // Recording costs about a fifth of the time. To look into a failure here, run its test with --trace on.
  use: { baseURL: `http://localhost:${PORT}`, trace: isCi ? 'retain-on-failure' : 'off', screenshot: 'only-on-failure' },
  projects: [
    { name: 'chromium', use: devices['Desktop Chrome'] },
    { name: 'webkit', use: devices['Desktop Safari'] },
  ],
  webServer: {
    command: 'npx vite build --mode trial --outDir ../artifacts/web-trial --emptyOutDir'
      + ` && npx vite preview --outDir ../artifacts/web-trial --port ${PORT}`,
    url: `http://localhost:${PORT}`,
    // Another program on this port must not be tested by mistake.
    reuseExistingServer: false,
  },
});
