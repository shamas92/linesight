import { expect, test } from '@playwright/test';

async function pauseLive(page: import('@playwright/test').Page) {
  const toggle = page.getByRole('button', { name: 'Live updates' });
  if ((await toggle.getAttribute('aria-pressed')) === 'true') {
    await toggle.click();
  }
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
}

test.beforeEach(async ({ page }) => {
  await page.route('**/api/dashboard**', async (route) => {
    await route.abort('failed');
  });
  await page.goto('/');
  // Keep counts steady for the existing tests; live behaviour has its own tests.
  await pauseLive(page);
});

test('dashboard loads with synthetic-data labelling and demo fallback', async ({ page }) => {
  await expect(page).toHaveTitle(/LineSight/);
  await expect(
    page.getByRole('heading', { name: 'See which tool needs attention.' }),
  ).toBeVisible();
  await expect(page.getByText('Demo data', { exact: true })).toBeVisible();
  await expect(page.getByText('All data here is made up')).toBeVisible();
  await expect(page.getByText('Demo mode')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Tool status' })).toBeVisible();
  await expect(page.getByRole('group', { name: /Measurement SPC trend chart/ })).toBeVisible();
  await expect(page.getByText('Yield', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: /Show DEP-05/ })).toBeVisible();
});

test('equipment and lot filters update the dashboard', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('ETCH-01');
  await expect(page.getByRole('button', { name: /Show ETCH-01/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Show LITHO-03/ })).toHaveCount(0);

  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2401');
  await expect(page.getByText('No alerts for this tool and lot.')).toBeVisible();

  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('all');
  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2403');
  await expect(page.getByRole('button', { name: /Show DEP-05/ })).toBeVisible();
  await expect(page.getByText('Quality dropped below').first()).toBeVisible();
});

test('simulation scenario exposes an SPC alert', async ({ page }) => {
  await page.getByRole('button', { name: /Spike/ }).click();

  await expect(page.getByRole('button', { name: /Spike/ })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('heading', { name: 'Alerts to review' })).toBeVisible();
  await expect(page.getByRole('cell', { name: 'Western Electric Rule 1', exact: true })).toBeVisible();
  await expect(page.getByText('A measurement went above the safe limit.').first()).toBeVisible();
  await expect(page.getByText('critical', { exact: true }).first()).toBeVisible();
});

test('missing-data scenario reports completeness and data-gap alert', async ({ page }) => {
  await page.getByRole('button', { name: /Missing data/ }).click();

  await expect(page.getByText('Data complete').first()).toBeVisible();
  await expect(page.getByText('79%')).toBeVisible();
  await expect(page.getByText('Five measurements are missing').first()).toBeVisible();
});

test('recipe and shift filters update the dashboard', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Recipe/ }).selectOption('ETCH-OX-42');
  await expect(page.getByRole('button', { name: /Show ETCH-01/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Show LITHO-03/ })).toHaveCount(0);

  await page.getByRole('combobox', { name: /^Recipe/ }).selectOption('all');
  await page.getByRole('combobox', { name: /^Shift/ }).selectOption('night');
  await expect(page.getByRole('button', { name: /Show DEP-05/ })).toBeVisible();
  await expect(page.getByRole('button', { name: /Show ETCH-01/ })).toHaveCount(0);
});

test('equipment and lot drill-down panels summarise the selection', async ({ page }) => {
  await page.getByRole('combobox', { name: /^Equipment/ }).selectOption('DEP-05');
  await expect(page.getByRole('heading', { name: /DEP-05 — Deposition Tool 05/ })).toBeVisible();
  await expect(page.getByText('Measurements shown')).toBeVisible();
  await expect(page.getByText('night', { exact: true })).toBeVisible();

  await page.getByRole('combobox', { name: /^Lot/ }).selectOption('LOT-2403');
  await expect(page.getByRole('heading', { name: 'LOT-2403', exact: true })).toBeVisible();
  await expect(page.getByText('Power wafer')).toBeVisible();
});

test('audit trail is visible and export buttons download demo data', async ({ page }) => {
  await expect(page.getByRole('heading', { name: 'History' })).toBeVisible();
  await expect(page.getByText('Demo data loaded')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Download CSV', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Download JSON', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Download KNIME CSV', exact: true })).toBeVisible();

  const downloadPromise = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Download CSV', exact: true }).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toBe('linesight-measurements.csv');
});

test('acknowledging an alert in demo fallback updates state and audit trail', async ({ page }) => {
  await page
    .getByRole('button', { name: 'Mark alert Cpk threshold on DEP-05 as seen' })
    .click();
  await expect(page.getByText(/Demo only/)).toBeVisible();
  await page.getByLabel(/Your name/).fill('Test Operator');
  await page.getByLabel(/Note/).fill('Checked the synthetic trend.');
  await page.getByRole('button', { name: 'Mark as seen', exact: true }).click();

  await expect(page.getByText('by Test Operator')).toBeVisible();
  await expect(page.getByText('Checked the synthetic trend.').first()).toBeVisible();
  await expect(page.getByText('Alert marked as seen (demo)')).toBeVisible();
  await expect(
    page.getByRole('button', { name: 'Mark alert Cpk threshold on DEP-05 as seen' }),
  ).toHaveCount(0);
});

test('sign-in form is available from the header', async ({ page }) => {
  await page.getByRole('button', { name: 'Sign in', exact: true }).first().click();
  await expect(page.getByRole('heading', { name: 'Sign in', exact: true })).toBeVisible();
  await expect(page.getByLabel(/Username/)).toBeVisible();
  await expect(page.getByLabel(/Password/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Use demo mode' })).toBeVisible();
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
      'You are in demo mode as demo-operator. No real sign-in was used.',
    ),
  ).toBeVisible();
  await expect(page.getByText(/demo-operator · Operator · Demo auth/)).toBeVisible();
  await expect(page.getByText('Demo data', { exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByText(/demo-operator · Operator/)).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Sign in', exact: true }).first()).toBeVisible();
});

test('seeded demo Viewer cannot acknowledge alerts', async ({ page }) => {
  await page.evaluate(() => {
    globalThis.localStorage.setItem(
      'linesight.demoUser',
      JSON.stringify({ username: 'viewer1', role: 'Viewer', authEnabled: false }),
    );
  });
  await page.reload();

  await expect(page.getByText(/viewer1 · Viewer · Demo auth/)).toBeVisible();
  const ackButton = page.getByRole('button', {
    name: 'Mark alert Cpk threshold on DEP-05 as seen',
  });
  await expect(ackButton).toBeDisabled();
  await expect(ackButton).toHaveAttribute('title', 'Operators only');
  await expect(page.getByText('Operators only').first()).toBeVisible();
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
    .getByRole('button', { name: 'Mark alert Cpk threshold on ETCH-01 as seen' })
    .click();
  const actorInput = page.getByLabel(/Your name/);
  await expect(actorInput).toHaveValue('operator1');
  await expect(actorInput).toBeDisabled();
});


test('live updates add new demo points and can be paused', async ({ page }) => {
  const toggle = page.getByRole('button', { name: 'Live updates' });
  await expect(toggle).toHaveText(/Paused/);
  const summary = page.locator('.chart-summary');
  const before = await summary.textContent();

  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-pressed', 'true');
  await expect(toggle).toHaveText(/Live/);
  await expect(page.getByText(/Updated (just now|\d+s ago)/)).toBeVisible();

  // A new point arrives within a few seconds and the summary changes.
  await expect
    .poll(async () => summary.textContent(), { timeout: 10_000 })
    .not.toBe(before);

  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
  await expect(page.getByText('Updates paused')).toBeVisible();
});

test('alert detail view opens, shows nearby values and closes with Escape', async ({ page }) => {
  const details = page.getByRole('button', {
    name: 'Details for alert Cpk threshold on DEP-05',
  });
  await details.click();

  const dialog = page.getByRole('dialog', { name: 'Alert details' });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText('Quality dropped below the review limit.')).toBeVisible();
  await expect(dialog.getByText('Measurements near this alert')).toBeVisible();
  await expect(dialog.getByText(/Safe range 98\.0–102\.0 nm/)).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Mark as seen' })).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Close' })).toBeFocused();

  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(details).toBeFocused();
});

test('alert detail can mark the alert as seen', async ({ page }) => {
  await page
    .getByRole('button', { name: 'Details for alert Cpk threshold on DEP-05' })
    .click();
  await page
    .getByRole('dialog', { name: 'Alert details' })
    .getByRole('button', { name: 'Mark as seen' })
    .click();

  await expect(page.getByText(/Demo only/)).toBeVisible();
  await page.getByLabel(/Your name/).fill('Detail Operator');
  await page.getByRole('button', { name: 'Mark as seen', exact: true }).click();
  await expect(page.getByText('by Detail Operator')).toBeVisible();
});

test('chart tools: range buttons, tooltip and alert legend', async ({ page }) => {
  await expect(page.getByText('Alert', { exact: true })).toBeVisible();
  await expect(page.locator('.chart-summary')).toContainText('Showing 96 points');

  await page.getByRole('button', { name: 'Last 30', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Last 30', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await expect(page.locator('.chart-summary')).toContainText('Showing 30 points');

  await page.getByRole('button', { name: 'All', exact: true }).click();
  await expect(page.locator('.chart-summary')).toContainText('Showing 96 points');

  // Keyboard: focus the last point, tooltip shows its value, arrows move.
  const points = page.locator('.measurement-point');
  await points.last().focus();
  await expect(page.locator('.chart-tooltip')).toBeVisible();
  await expect(page.locator('.chart-tooltip')).toContainText('nm');
  await page.keyboard.press('ArrowLeft');
  await expect(page.locator('.chart-tooltip')).toBeVisible();
});

test('page has share meta and favicon', async ({ page }) => {
  await expect(page.locator('meta[property="og:image"]')).toHaveAttribute(
    'content',
    '/og-image.png',
  );
  await expect(page.locator('meta[name="twitter:card"]')).toHaveAttribute(
    'content',
    'summary_large_image',
  );
  await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', '/favicon.svg');
  await expect(page.locator('meta[name="theme-color"]')).toHaveAttribute('content', '#f7f7f4');
});

test('live mode quietly polls the API dashboard', async ({ page }) => {
  let dashboardCalls = 0;
  await page.unroute('**/api/dashboard**');
  await page.route('**/api/dashboard**', async (route) => {
    dashboardCalls += 1;
    await route.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({
        generatedAt: new Date().toISOString(),
        synthetic: true,
        equipment: [],
        measurements: [],
        alerts: [],
        lots: [],
        auditEvents: [],
        controlLimits: {
          centerLine: 100,
          upperControlLimit: 102,
          lowerControlLimit: 98,
          unit: 'nm',
          metric: 'Measurement',
        },
      }),
    });
  });
  await page.reload();
  await expect(page.getByText('Live data', { exact: true })).toBeVisible();
  // Live is on by default after reload; a second call arrives by polling.
  await expect.poll(() => dashboardCalls, { timeout: 12_000 }).toBeGreaterThan(1);
});

test('real data mode shows SECOM with attribution', async ({ page }) => {
  await page.getByRole('button', { name: 'Real data (SECOM factory data)' }).click();
  await expect(page.getByText('Real factory data: SECOM')).toBeVisible();
  await expect(page.getByText('1,567', { exact: true })).toBeVisible();
  await expect(page.getByText(/10\.24432\/C54305/)).toBeVisible();
  await expect(page.getByText('Real data · UCI SECOM')).toBeVisible();
  await page.getByRole('button', { name: 'Demo data (live simulation)' }).click();
  await expect(page.getByText('Alerts to review')).toBeVisible();
});
