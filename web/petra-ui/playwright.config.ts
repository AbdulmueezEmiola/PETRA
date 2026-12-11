import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  retries: 0,
  reporter: 'list',
  use: {
    baseURL: 'http://localhost:4210',
    trace: 'retain-on-failure',
  },
  webServer: {
    // A dedicated port: 4200 is Angular's default and may already be in use
    // by an unrelated project on this machine.
    command: 'npm start -- --port 4210',
    url: 'http://localhost:4210',
    reuseExistingServer: true,
    timeout: 60_000,
  },
});
