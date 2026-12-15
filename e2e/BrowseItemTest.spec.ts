import { test, expect } from '@playwright/test';

test('browse catalog pages and view product details', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByRole('heading', { name: 'Ready for a new adventure?' })).toBeVisible();
  await page.getByRole('link', { name: 'Adventurer GPS Watch' }).click();
  await expect(page.getByRole('heading', { name: 'Adventurer GPS Watch' })).toBeVisible();

  await page.goto('/');
  await page.getByRole('link', { name: '2', exact: true }).click();
  await expect(page).toHaveURL(/\?page=2$/);
  await expect(page.locator('.catalog-product')).toHaveCount(9);
});

test('sorting covers the whole catalog and stays on across pages', async ({ page }) => {
  const prices = async () => (await page.locator('.catalog-product .price').allTextContents())
    .map(text => Number(text.replace(/[$,]/g, '')));
  const ascending = (values: number[]) => [...values].sort((a, b) => a - b);

  await page.goto('/?page=2');
  await page.locator('[data-catalog-sort-trigger]').click();
  await page.getByRole('option', { name: 'Price: Low to High' }).click();

  await expect(page).not.toHaveURL(/page=/);
  await expect(page.locator('[data-catalog-sort-value]')).toHaveText('Price: Low to High');
  await expect(page.locator('.catalog-product')).toHaveCount(9);
  const firstPage = await prices();

  await page.getByRole('link', { name: '2', exact: true }).click();
  await expect(page).toHaveURL(/\?page=2$/);
  await expect(page.locator('.page-number.active-page')).toHaveText('2');
  await expect(page.locator('[data-catalog-sort-value]')).toHaveText('Price: Low to High');
  const bothPages = [...firstPage, ...await prices()];

  expect(bothPages).toHaveLength(18);
  expect(bothPages).toEqual(ascending(bothPages));
});