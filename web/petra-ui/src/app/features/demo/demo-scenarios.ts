/**
 * Generates PaymentFile XML client-side for each of PETRA's rule codes, so
 * the demo page never depends on a static sample file. Seeded
 * ExpectedPayments (SeedExpectedPayments migration) are exactly
 * INV-1001/1250.00/EUR and INV-1002/980.50/EUR - matching one of those
 * exactly is what keeps a scenario from also raising an incidental
 * RECON_MISMATCH.
 *
 * DuplicateRule matches EndToEndId + CreditorIban + Amount + Currency
 * against ANY prior payment in the last 7 days across the whole database,
 * not just within the file being uploaded - so a scenario that always used
 * the same fixed creditor IBAN would start colliding with its own earlier
 * runs (or with demo.xml/demo2.xml) as DUPLICATE once enough payments
 * piled up. To avoid that, every creditor IBAN below is generated fresh
 * per run from a seed (Date.now(), passed in from the view model), via the
 * same mod-97 checksum algorithm IbanValidator.IsValidChecksum uses
 * server-side - so it's always a real, valid-or-deliberately-invalid IBAN,
 * never a guess, and never reused across runs.
 */

const DEBTOR_IBAN = 'GB82WEST12345698765432';

function mod97(iban: string): number {
  const rearranged = iban.slice(4) + iban.slice(0, 4);
  let remainder = 0;
  for (const ch of rearranged) {
    const value = ch >= '0' && ch <= '9' ? ch.charCodeAt(0) - 48 : ch.charCodeAt(0) - 55;
    for (const digit of String(value)) {
      remainder = (remainder * 10 + Number(digit)) % 97;
    }
  }
  return remainder;
}

function validIban(countryCode: string, bban: string): string {
  const remainder = mod97(`${countryCode}00${bban}`);
  const checkDigits = String(98 - remainder).padStart(2, '0');
  return `${countryCode}${checkDigits}${bban}`;
}

function invalidIban(countryCode: string, bban: string): string {
  const valid = validIban(countryCode, bban);
  const validCheckDigits = Number(valid.slice(2, 4));
  const wrongCheckDigits = String((validCheckDigits + 1) % 100).padStart(2, '0');
  return `${countryCode}${wrongCheckDigits}${bban}`;
}

// slot keeps every creditor distinct within one run (so composing several
// scenarios into "all exception types" never has two payments accidentally
// share a creditor), while runSeed keeps every run distinct from every
// other run and from the old static sample files.
function creditorBban(runSeed: number, slot: number): string {
  return String(runSeed + slot).padStart(18, '0').slice(-18);
}

export interface DemoPayment {
  endToEndId: string;
  debtorIban: string;
  creditorIban: string;
  amount: string;
  currency: string;
  valueDate: string;
}

export interface DemoScenario {
  id: string;
  label: string;
  expectation: string;
  buildPayments: (runSeed: number) => DemoPayment[];
}

function isoDateOffset(days: number): string {
  return new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);
}

function payment(
  endToEndId: string,
  creditorIban: string,
  amount: string,
  currency: string,
  valueDateOffsetDays: number,
): DemoPayment {
  return {
    endToEndId,
    debtorIban: DEBTOR_IBAN,
    creditorIban,
    amount,
    currency,
    valueDate: isoDateOffset(valueDateOffsetDays),
  };
}

const happyPath = (runSeed: number): DemoPayment[] => [
  payment('INV-1001', validIban('DE', creditorBban(runSeed, 0)), '1250.00', 'EUR', 7),
];

const currencyOnly = (runSeed: number): DemoPayment[] => [
  payment('INV-1001', validIban('DE', creditorBban(runSeed, 1)), '1250.00', 'JPY', 7),
];

const ibanChecksumOnly = (runSeed: number): DemoPayment[] => [
  payment('INV-1002', invalidIban('DE', creditorBban(runSeed, 2)), '980.50', 'EUR', 7),
];

const duplicateOnly = (runSeed: number): DemoPayment[] => {
  const original = payment('INV-1001', validIban('DE', creditorBban(runSeed, 3)), '1250.00', 'EUR', 7);
  return [original, { ...original }];
};

const valueDateOnly = (runSeed: number): DemoPayment[] => [
  payment('INV-1002', validIban('DE', creditorBban(runSeed, 4)), '980.50', 'EUR', -400),
];

const amountLimit = (runSeed: number): DemoPayment[] => [
  // Can't also match a seeded row (both seeded amounts are well under the
  // 10,000 limit), so this always raises RECON_MISMATCH alongside it.
  payment('INV-9001', validIban('DE', creditorBban(runSeed, 5)), '15000.00', 'EUR', 7),
];

const reconMismatchOnly = (runSeed: number): DemoPayment[] => [
  payment('INV-9002', validIban('DE', creditorBban(runSeed, 6)), '500.00', 'EUR', 7),
];

export const DEMO_SCENARIOS: readonly DemoScenario[] = [
  {
    id: 'happy',
    label: 'Happy path',
    expectation: 'Clears with no exception.',
    buildPayments: happyPath,
  },
  {
    id: 'currency',
    label: 'Disallowed currency',
    expectation: 'Raises CURRENCY only.',
    buildPayments: currencyOnly,
  },
  {
    id: 'iban_checksum',
    label: 'Bad IBAN checksum',
    expectation: 'Raises IBAN_CHECKSUM only.',
    buildPayments: ibanChecksumOnly,
  },
  {
    id: 'duplicate',
    label: 'Duplicate payment',
    expectation: 'First payment clears; the second raises DUPLICATE only.',
    buildPayments: duplicateOnly,
  },
  {
    id: 'value_date',
    label: 'Value date out of range',
    expectation: 'Raises VALUE_DATE only.',
    buildPayments: valueDateOnly,
  },
  {
    id: 'amount_limit',
    label: 'Amount over limit',
    expectation: 'Raises AMOUNT_LIMIT and RECON_MISMATCH (unavoidable together - see below).',
    buildPayments: amountLimit,
  },
  {
    id: 'recon_mismatch',
    label: 'Reconciliation mismatch',
    expectation: 'Raises RECON_MISMATCH only.',
    buildPayments: reconMismatchOnly,
  },
  {
    id: 'all',
    label: 'All exception types',
    expectation: 'One file exercising every rule code above.',
    buildPayments: (runSeed: number) => [
      ...currencyOnly(runSeed),
      ...ibanChecksumOnly(runSeed),
      ...duplicateOnly(runSeed),
      ...valueDateOnly(runSeed),
      ...amountLimit(runSeed),
      ...reconMismatchOnly(runSeed),
    ],
  },
];

export function buildPaymentFileXml(
  fileId: string,
  clientId: string,
  payments: readonly DemoPayment[],
): string {
  const paymentsXml = payments
    .map(
      (p) => `  <Payment>
    <EndToEndId>${p.endToEndId}</EndToEndId>
    <DebtorIban>${p.debtorIban}</DebtorIban>
    <CreditorIban>${p.creditorIban}</CreditorIban>
    <Amount currency="${p.currency}">${p.amount}</Amount>
    <ValueDate>${p.valueDate}</ValueDate>
  </Payment>`,
    )
    .join('\n');

  return `<?xml version="1.0" encoding="UTF-8"?>
<PaymentFile xmlns="urn:petra:payments:v1" fileId="${fileId}" clientId="${clientId}">
${paymentsXml}
</PaymentFile>
`;
}
