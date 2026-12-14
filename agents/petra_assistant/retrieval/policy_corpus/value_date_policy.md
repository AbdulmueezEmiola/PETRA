---
doc_id: POL-VALUE-DATE
title: Value Date Exception Handling
rule_code: VALUE_DATE
---

## Scope

Applies when a payment's value date falls outside the accepted window
relative to processing date (more than 30 days in the past, or more than
5 business days in the future).

## Root causes

A value date in the past almost always means the client's file was generated
and queued before being submitted, often because of a batch job delay on
their end. A value date far in the future is usually a client testing a
future-dated payment feature that this instance does not support yet.

## Recommended handling

Release payments whose value date is in the past by a small margin (a few
business days) once the current date is substituted, since the client's
intent to pay now is clear. For a future-dated value date, reject and ask the
client to resubmit with today's date, since silently moving a future-dated
payment earlier changes what the client asked for.

## Rejection criteria

Reject outright, without attempting a date substitution, when the value date
is more than 90 days out of range in either direction, since that usually
indicates a malformed file rather than a timing issue.
