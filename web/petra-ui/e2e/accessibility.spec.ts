import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';

const OPERATIONS_API = 'http://localhost:5219';
const DEV_AUTH_HEADERS = { 'X-Dev-User': 'e2e', 'X-Dev-Role': 'Operator' };

async function firstExceptionId(request: import('@playwright/test').APIRequestContext) {
  const res = await request.get(`${OPERATIONS_API}/api/exceptions?pageSize=1`, {
    headers: DEV_AUTH_HEADERS,
  });
  const body = await res.json();
  if (body.items.length === 0) {
    throw new Error(
      'No exceptions in the queue to test the detail page against. Run the operator-path test first.',
    );
  }
  return body.items[0].exceptionId as string;
}

test.describe('accessibility', () => {
  test('queue page has no axe violations', async ({ page }) => {
    await page.goto('/queue');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    const results = await new AxeBuilder({ page }).analyze();
    expect(results.violations).toEqual([]);
  });

  test('detail page has no axe violations', async ({ page, request }) => {
    const id = await firstExceptionId(request);
    await page.goto(`/exceptions/${id}`);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    const results = await new AxeBuilder({ page }).analyze();
    expect(results.violations).toEqual([]);
  });
});

test.describe('responsive', () => {
  const viewports = [
    { name: 'mobile', width: 375, height: 667 },
    { name: 'tablet', width: 768, height: 1024 },
    { name: 'desktop', width: 1280, height: 800 },
  ];

  for (const viewport of viewports) {
    test(`queue page has no page-level horizontal overflow at ${viewport.name}`, async ({
      page,
    }) => {
      await page.setViewportSize({ width: viewport.width, height: viewport.height });
      await page.goto('/queue');
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

      const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
      expect(scrollWidth).toBeLessThanOrEqual(viewport.width);
    });

    test(`detail page has no page-level horizontal overflow at ${viewport.name}`, async ({
      page,
      request,
    }) => {
      const id = await firstExceptionId(request);
      await page.setViewportSize({ width: viewport.width, height: viewport.height });
      await page.goto(`/exceptions/${id}`);
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

      const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
      expect(scrollWidth).toBeLessThanOrEqual(viewport.width);
    });
  }
});
