---
doc_id: POL-CURRENCY
title: Unsupported Currency Exception Handling
rule_code: CURRENCY
---

## Scope

Applies when a payment specifies a currency code this instance does not
support clearing for.

## Root causes

This is almost always a client-side configuration error: a template left
over from a different corridor, or a copy-pasted sample file. It is rarely a
sign of anything suspicious.

## Recommended handling

Reject every currency exception. This system has no FX conversion path, so
there is no safe way to release a payment in an unsupported currency - doing
so would clear it at the wrong value. Ask the client to resubmit in a
supported currency.

## Rejection criteria

There is no release path for this rule. Always reject and notify the client
of the supported currency list.
