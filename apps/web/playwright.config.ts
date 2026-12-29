import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './tests',
  testMatch: '**/*.spec.ts',
  workers: 1,
  timeout: 60_000,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: process.env.MARKETING_BASE_URL ?? 'http://127.0.0.1:5089',
    browserName: 'chromium',
    actionTimeout: 8000,
    launchOptions: { executablePath: process.env.CHROMIUM_EXECUTABLE }
  }
});
