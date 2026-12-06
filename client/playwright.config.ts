import { defineConfig, devices } from '@playwright/test';

// Prueba de aceptación de punta a punta en navegador (NFR-TEST-002 / AC-12).
// Requiere la app corriendo (por defecto http://localhost:5000) y la contraseña de las cuentas demo en E2E_PASSWORD.
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5000',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    locale: 'es',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
