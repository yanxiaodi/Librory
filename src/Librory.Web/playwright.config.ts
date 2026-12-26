import { defineConfig, devices } from '@playwright/test'

const apiUrl = 'http://localhost:5178'
const webUrl = 'http://localhost:5180'

// Runs the web app against the real API. Set LIBRORY_DATABASE_URL to an empty PostgreSQL database first.
export default defineConfig({
  testDir: './e2e',
  forbidOnly: Boolean(process.env.CI),
  reporter: 'list',
  use: {
    ...devices['Pixel 7'],
    baseURL: webUrl,
    trace: 'retain-on-failure',
  },
  webServer: [
    {
      command: 'dotnet run --project ../Librory.Api --launch-profile http',
      url: `${apiUrl}/health`,
      timeout: 180_000,
      reuseExistingServer: !process.env.CI,
    },
    {
      command: 'npm run dev',
      url: webUrl,
      env: { LIBRORY_API_URL: apiUrl },
      reuseExistingServer: !process.env.CI,
    },
  ],
})
