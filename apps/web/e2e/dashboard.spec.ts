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
    page.getByRole('heading', { name: 'See process drift before it becomes scrap.' }),
  ).toBeVisible();
  await expect(page.getByText('Synthetic data', { exact: true })).toBeVisible();
  await expect(page.getByText('Synthetic simulation')).toBeVisible();
  await expect(page.getByText('Demo fallback')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Equipment status' })).toBeVisible();
  await expect(page.getByRole('img', { name: /Critical dimension SPC trend chart/ })).toBeVisible();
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
