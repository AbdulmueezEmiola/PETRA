---
doc_id: POL-IBAN
title: IBAN Checksum Exception Handling
rule_code: IBAN_CHECKSUM
---

## Scope

Applies to any payment where the creditor or debtor IBAN fails the ISO 7064
MOD 97-10 checksum. This is a formatting/data-quality failure, not a fraud
signal on its own.

## Root causes

The two most common root causes are a single transposed digit entered by the
originator, and a stale IBAN on file after the beneficiary switched banks. A
checksum failure on an IBAN that has cleared successfully in the past 90 days
is more likely a transcription error than a changed account.

## Recommended handling

Release the payment once the corrected IBAN is confirmed directly with the
client or beneficiary, never by trusting a correction supplied only in the
payment file's free-text remittance field. If the same end-to-end ID has
failed checksum twice in a row, escalate rather than releasing a second
correction without a callback confirmation.

## Rejection criteria

Reject, rather than release, when the IBAN's country code does not match the
country code on file for that beneficiary, or when no correction can be
confirmed within one business day.
