import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  await page.route('**/api/dashboard**', async (route) => {
    await route.abort('failed');
  });
  await page.goto('/');
});

test('dashboard loads with synthetic-data labelling and demo fallback', async ({ page }) => {
  await expect(page).toHaveTitle(/ProcessLens/);
  await expect(
    page.getByRole('heading', { name: 'Know which tool needs attention.' }),
  ).toBeVisible();
  await expect(page.getByText('Synthetic data', { exact: true })).toBeVisible();
  await expect(page.getByText('Synthetic simulation')).toBeVisible();
  await expect(page.getByText('Demo fallback')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Equipment status' })).toBeVisible();
  await expect(page.getByRole('img', { name: /Critical dimension SPC trend chart/ })).toBeVisible();
  await expect(page.getByText('Average yield')).toBeVisible();
  await expect(page.getByRole('button', { name: /Filter dashboard to DEP-05/ })).toBeVisible();
});

test('equipment and lot filters update the dashboard', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('ETCH-01');
  await expect(page.getByRole('button', { name: /Filter dashboard to ETCH-01/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Filter dashboard to LITHO-03/ })).toHaveCount(0);

  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2401');
  await expect(page.getByText('No alerts match the selected equipment and lot.')).toBeVisible();

  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('all');
  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2403');
  await expect(page.getByRole('button', { name: /Filter dashboard to DEP-05/ })).toBeVisible();
  await expect(page.getByText('Process capability dropped below')).toBeVisible();
});

test('simulation scenario exposes an SPC alert', async ({ page }) => {
  await page.getByRole('button', { name: /Spike/ }).click();

  await expect(page.getByRole('button', { name: /Spike/ })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('heading', { name: 'Alerts requiring review' })).toBeVisible();
  await expect(page.getByText('Western Electric Rule 1')).toBeVisible();
  await expect(page.getByText('Measurement exceeded the upper control limit.')).toBeVisible();
  await expect(page.getByText('critical', { exact: true }).first()).toBeVisible();
});

test('missing-data scenario reports completeness and data-gap alert', async ({ page }) => {
  await page.getByRole('button', { name: /Missing data/ }).click();

  await expect(page.getByText('Data completeness').first()).toBeVisible();
  await expect(page.getByText('79%')).toBeVisible();
  await expect(page.getByText('Five expected measurements are missing')).toBeVisible();
});

test('recipe and shift filters update the dashboard', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Recipe/ }).selectOption('ETCH-OX-42');
  await expect(page.getByRole('button', { name: /Filter dashboard to ETCH-01/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Filter dashboard to LITHO-03/ })).toHaveCount(0);

  await page.getByRole('combobox', { name: /^Recipe/ }).selectOption('all');
  await page.getByRole('combobox', { name: /^Shift/ }).selectOption('night');
  await expect(page.getByRole('button', { name: /Filter dashboard to DEP-05/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Filter dashboard to ETCH-01/ })).toHaveCount(0);
});

test('equipment and lot drill-down panels summarise the selection', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('DEP-05');
  await expect(page.getByRole('heading', { name: /DEP-05 — Deposition Tool 05/ })).toBeVisible();
  await expect(page.getByText('Measurements in view')).toBeVisible();
  await expect(page.getByText('night', { exact: true })).toBeVisible();

  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2403');
  await expect(page.getByRole('heading', { name: 'LOT-2403', exact: true })).toBeVisible();
  await expect(page.getByText('Synthetic power wafer')).toBeVisible();
});

test('audit trail is visible and export buttons download demo data', async ({ page }) => {
  await expect(page.getByRole('heading', { name: 'Audit trail' })).toBeVisible();
  await expect(page.getByText('Demo dataset loaded')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Export CSV', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Export JSON', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Export KNIME CSV', exact: true })).toBeVisible();

  const downloadPromise = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Export CSV', exact: true }).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toBe('processlens-measurements.csv');
});

test('acknowledging an alert in demo fallback updates state and audit trail', async ({ page }) => {
  await page
    .getByRole('button', { name: 'Acknowledge alert Cpk threshold on DEP-05' })
    .click();
  await expect(page.getByText(/Local demo acknowledgement/)).toBeVisible();
  await page.getByLabel(/Operator name/).fill('Test Operator');
  await page.getByLabel(/Comment/).fill('Checked the synthetic trend.');
  await page.getByRole('button', { name: 'Confirm acknowledgement' }).click();

  await expect(page.getByText('by Test Operator')).toBeVisible();
  await expect(page.getByText('Checked the synthetic trend.').first()).toBeVisible();
  await expect(page.getByText('Alert acknowledged (local demo)')).toBeVisible();
  await expect(
    page.getByRole('button', { name: 'Acknowledge alert Cpk threshold on DEP-05' }),
  ).toHaveCount(0);
});

test('sign-in form is available from the header', async ({ page }) => {
  await page.getByRole('button', { name: 'Sign in', exact: true }).first().click();
  await expect(page.getByRole('heading', { name: 'Sign in to ProcessLens' })).toBeVisible();
  await expect(page.getByLabel(/Username/)).toBeVisible();
  await expect(page.getByLabel(/Password/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Continue in demo mode' })).toBeVisible();
});

test('demo-mode login when the API is unreachable, then sign out', async ({ page }) => {
  await page.route('**/api/auth/**', async (route) => {
    await route.abort('failed');
  });
  await page.getByRole('button', { name: 'Sign in', exact: true }).first().click();
  await page.getByLabel(/Username/).fill('someone');
  await page.getByLabel(/Password/).fill('not-a-real-password');
  await page.locator('.login-form').getByRole('button', { name: 'Sign in', exact: true }).click();

  await expect(
    page.getByText(
      'Demo mode: signed in locally as demo-operator (Operator). No server authentication.',
    ),
  ).toBeVisible();
  await expect(page.getByText(/demo-operator · Operator · Demo auth/)).toBeVisible();
  await expect(page.getByText('Synthetic data', { exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByText(/demo-operator · Operator/)).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Sign in', exact: true }).first()).toBeVisible();
});

test('seeded demo Viewer cannot acknowledge alerts', async ({ page }) => {
  await page.evaluate(() => {
    globalThis.localStorage.setItem(
      'processlens.demoUser',
      JSON.stringify({ username: 'viewer1', role: 'Viewer', authEnabled: false }),
    );
  });
  await page.reload();

  await expect(page.getByText(/viewer1 · Viewer · Demo auth/)).toBeVisible();
  const ackButton = page.getByRole('button', {
    name: 'Acknowledge alert Cpk threshold on DEP-05',
  });
  await expect(ackButton).toBeDisabled();
  await expect(ackButton).toHaveAttribute('title', 'Operator role required');
  await expect(page.getByText('Operator role required').first()).toBeVisible();
});

test('API login stores token, sends it to the dashboard, and locks the ack actor', async ({
  page,
}) => {
  const dashboardAuthHeaders: Array<string | undefined> = [];
  await page.unroute('**/api/dashboard**');
  await page.route('**/api/auth/login', async (route) => {
    await route.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({
        accessToken: 'test-token',
        tokenType: 'Bearer',
        expiresAt: '2026-12-14T12:00:00Z',
        username: 'operator1',
        role: 'Operator',
      }),
    });
  });
  await page.route('**/api/auth/me', async (route) => {
    expect(route.request().headers()['authorization']).toBe('Bearer test-token');
    await route.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({ authEnabled: true, username: 'operator1', role: 'Operator' }),
    });
  });
  await page.route('**/api/dashboard**', async (route) => {
    dashboardAuthHeaders.push(route.request().headers()['authorization']);
    await route.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({
        generatedAt: '2026-12-14T11:00:00Z',
        synthetic: true,
        equipment: [],
        measurements: [],
        alerts: [
          {
            id: '11111111-2222-3333-4444-555555555555',
            severity: 'warning',
            equipmentId: 'ETCH-01',
            lotId: 'LOT-2401',
            rule: 'Cpk threshold',
            message: 'Synthetic capability warning.',
            detectedAt: '11:00 UTC',
            acknowledged: false,
            acknowledgedBy: null,
            acknowledgementComment: null,
          },
        ],
        lots: [],
        auditEvents: [],
        controlLimits: {
          centerLine: 100,
          upperControlLimit: 103,
          lowerControlLimit: 97,
          unit: 'nm',
          metric: 'Critical dimension',
        },
      }),
    });
  });
  await page.reload();

  await page.getByRole('button', { name: 'Sign in', exact: true }).first().click();
  await page.getByLabel(/Username/).fill('operator1');
  await page.getByLabel(/Password/).fill('correct-password');
  await page.locator('.login-form').getByRole('button', { name: 'Sign in', exact: true }).click();

  await expect(page.getByText(/operator1 · Operator · Auth enabled/)).toBeVisible();
  await expect
    .poll(() => dashboardAuthHeaders.includes('Bearer test-token'))
    .toBe(true);

  await page
    .getByRole('button', { name: 'Acknowledge alert Cpk threshold on ETCH-01' })
    .click();
  const actorInput = page.getByLabel(/Operator name/);
  await expect(actorInput).toHaveValue('operator1');
  await expect(actorInput).toBeDisabled();
});
