import { expect, test, type Page } from '@playwright/test';

const PASSWORD = process.env.E2E_PASSWORD ?? '';

async function login(page: Page, user: string, password = PASSWORD) {
  await page.getByRole('button', { name: 'Iniciar sesión' }).first().click();
  await page.getByLabel('Usuario').fill(user);
  await page.getByLabel('Contraseña').fill(password);
  await page.getByLabel('Contraseña').press('Enter');   // operable con teclado (NFR-USAB-001)
}

async function logout(page: Page) {
  await page.getByRole('button', { name: 'Salir' }).click();
  await expect(page.getByText('Visitante')).toBeVisible();
}

test.beforeAll(() => { if (!PASSWORD) throw new Error('Define E2E_PASSWORD con la contraseña de las cuentas demo.'); });

test('AC-01: un visitante ve y busca el catálogo sin iniciar sesión', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Catálogo de equipos' })).toBeVisible();
  await expect(page.locator('.eq').first()).toBeVisible();
  await page.getByLabel('Buscar por nombre').fill('laptop');
  await expect(page.locator('.eq').first()).toContainText(/laptop/i);
  await page.getByLabel('Buscar por nombre').fill('zzz-no-existe');
  await expect(page.getByText('No hay equipos que coincidan')).toBeVisible();
});

test('AC-03/07/08/10: Reservar → Entregar → Devolver con historial, en el navegador', async ({ page }) => {
  await page.goto('/');

  // Estudiante reserva el primer equipo disponible
  await login(page, 'alice');
  await expect(page.getByText('Estudiante', { exact: true })).toBeVisible();
  await page.getByLabel('Por página').selectOption('48');
  const solicitar = page.getByRole('button', { name: /^Solicitar / }).first();
  const etiqueta = (await solicitar.getAttribute('aria-label'))!;          // "Solicitar <nombre> <código>"
  const codigo = etiqueta.split(' ').pop()!;
  await solicitar.click();
  await expect(page.getByRole('status').filter({ hasText: 'Solicitud registrada' })).toBeVisible();
  await page.getByRole('button', { name: 'Mis préstamos' }).click();
  const fila = page.locator('tbody tr', { hasText: codigo }).first();
  await expect(fila).toContainText('Reservado');
  await logout(page);

  // Personal registra la entrega y la devolución
  await login(page, 'sam');
  await page.getByRole('button', { name: 'Préstamos' }).click();
  await page.getByLabel('Estado').selectOption('Reserved');
  const enCola = page.locator('tbody tr', { hasText: codigo }).first();
  await enCola.getByRole('button', { name: /Registrar entrega/ }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Entrega registrada' })).toBeVisible();

  await page.getByLabel('Estado').selectOption('CheckedOut');
  const prestado = page.locator('tbody tr', { hasText: codigo }).first();
  await prestado.getByRole('button', { name: /Registrar devolución/ }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Devolución registrada' })).toBeVisible();

  // Historial cronológico con los tres eventos
  await page.getByLabel('Estado').selectOption('Returned');
  await page.locator('tbody tr', { hasText: codigo }).first().getByRole('button', { name: /Ver historial/ }).click();
  const historial = page.locator('dialog .timeline li');
  await expect(historial).toHaveCount(3);
  await expect(historial.nth(0)).toContainText('Reservado');
  await expect(historial.nth(1)).toContainText('Prestado');
  await expect(historial.nth(2)).toContainText('Devuelto');
  await page.keyboard.press('Escape');
  await logout(page);

  // El equipo vuelve a estar disponible para otro estudiante (AC-08)
  await login(page, 'bob');
  await page.getByLabel('Por página').selectOption('48');
  await expect(page.getByRole('button', { name: new RegExp(`Solicitar .* ${codigo}$`) }).first()).toBeVisible();
});

test('Camino negativo: contraseña incorrecta y estudiante sin acceso a funciones de personal', async ({ page }) => {
  await page.goto('/');
  await login(page, 'alice', 'contraseña-incorrecta');
  await expect(page.getByRole('alert')).toContainText('Credenciales inválidas');
  await page.getByLabel('Contraseña').fill(PASSWORD);
  await page.getByLabel('Contraseña').press('Enter');
  await expect(page.getByText('Estudiante', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Inventario' })).toHaveCount(0);

  // Aunque se llame directo a la API, el servidor lo rechaza (la UI no es la frontera de seguridad)
  const status = await page.evaluate(async () => (await fetch('/api/inventory')).status);
  expect(status).toBe(403);
});
