import { test, expect } from '@playwright/test';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import sql from 'mssql';

const INGESTION_API = 'http://localhost:5198';
const OPERATIONS_API = 'http://localhost:5219';
const DEV_AUTH_HEADERS = { 'X-Dev-User': 'e2e', 'X-Dev-Role': 'Operator' };
const DEMO_FILE_PATH = path.resolve(__dirname, '../../../contracts/samples/demo.xml');

// Local dev SQL Server only. Password comes from deploy/.env (MSSQL_SA_PASSWORD),
// never committed. Export it before running `npm run e2e`.
const dbConfig: sql.config = {
  server: 'localhost',
  port: 14330,
  database: 'Petra',
  user: 'sa',
  password: requireEnv('MSSQL_SA_PASSWORD'),
  options: { trustServerCertificate: true, encrypt: false },
};

function requireEnv(name: string): string {
  const value = process.env[name];
  if (!value) {
    throw new Error(`Set ${name} (see deploy/.env) to run the e2e suite.`);
  }
  return value;
}

function buildPaymentFile(fileId: string, endToEndIdA: string, endToEndIdB: string) {
  const valueDate = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);

  return readFileSync(DEMO_FILE_PATH, 'utf-8')
    .replace('fileId="F-0001"', `fileId="${fileId}"`)
    .replaceAll('INV-1001', endToEndIdA)
    .replaceAll('INV-1002', endToEndIdB)
    .replaceAll('2026-12-25', valueDate);
}

test('operator can triage an exception from the queue through to its timeline', async ({
  page,
  request,
}) => {
  const runId = Date.now().toString();
  const endToEndIdA = `E2E-${runId}`; // the pair that triggers DUPLICATE
  const endToEndIdB = `E2E-${runId}-B`; // triggers IBAN_CHECKSUM

  const pool = await sql.connect(dbConfig);
  try {
    await test.step('seed matching ExpectedPayments rows so reconciliation passes', async () => {
      await pool
        .request()
        .query(
          `INSERT INTO ExpectedPayments (Id, ClientId, EndToEndId, Amount, Currency) VALUES
             (NEWID(), 'ACME', '${endToEndIdA}', 1250.00, 'EUR'),
             (NEWID(), 'ACME', '${endToEndIdB}', 980.50, 'EUR')`,
        );
    });

    await test.step('upload a payment file through the Ingestion API', async () => {
      const response = await request.post(`${INGESTION_API}/api/files`, {
        headers: { 'Content-Type': 'application/xml' },
        data: buildPaymentFile(`E2E-FILE-${runId}`, endToEndIdA, endToEndIdB),
      });
      expect(response.status()).toBe(202);
    });

    await test.step('wait for the async pipeline to raise both exceptions', async () => {
      await expect
        .poll(
          async () => {
            const res = await request.get(`${OPERATIONS_API}/api/exceptions?pageSize=50`, {
              headers: DEV_AUTH_HEADERS,
            });
            const body = await res.json();
            return body.items.map((i: { endToEndId: string }) => i.endToEndId);
          },
          { timeout: 20_000 },
        )
        .toEqual(expect.arrayContaining([endToEndIdA, endToEndIdB]));
    });

    const rows = page.locator('tbody tr');
    const duplicateRow = rows.filter({ hasText: endToEndIdA }).filter({ hasNotText: endToEndIdB });
    const ibanRow = rows.filter({ hasText: endToEndIdB });

    await test.step('the queue shows the two raised exceptions', async () => {
      await page.goto('/queue');
      await expect(duplicateRow).toBeVisible();
      await expect(duplicateRow).toContainText('DUPLICATE');
      await expect(ibanRow).toBeVisible();
      await expect(ibanRow).toContainText('IBAN_CHECKSUM');
    });

    await test.step('the operator opens the IBAN exception and sees its detail and timeline', async () => {
      await ibanRow.getByRole('link').click();

      await expect(page.getByRole('heading', { level: 1 })).toContainText('IBAN_CHECKSUM');
      await expect(page.locator('.detail__grid')).toContainText(endToEndIdB);

      const timeline = page.locator('.detail__timeline');
      await expect(timeline.getByText('payment.received')).toBeVisible();
      await expect(timeline.getByText('exception.raised')).toBeVisible();
    });
  } finally {
    await pool
      .request()
      .query(
        `DELETE FROM ExpectedPayments WHERE ClientId = 'ACME' AND EndToEndId IN ('${endToEndIdA}', '${endToEndIdB}')`,
      );
    await pool.close();
  }
});
