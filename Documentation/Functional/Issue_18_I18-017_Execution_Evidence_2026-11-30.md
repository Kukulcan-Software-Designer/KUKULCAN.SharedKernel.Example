# Issue #18 — I18-017 Execution Evidence

**Date:** 2026-11-30  
**Branch:** `FEATURES/M4-Issue-18-WebAPI-Business`  
**Acceptance case:** I18-017 — Invoice line validation  
**Traceability workbook:** `Issue_18_T16-T17_I18-001-I18-037_Traceability.xlsx`

## Approved scope

I18-017 verifies intrinsic validation of sales invoice lines submitted to `POST /api/example/invoices`:

- At least one line is required.
- `LineNumber` must be positive.
- `Quantity` must be a positive integer; zero, negative and fractional quantities are invalid.
- `UnitPrice` must be positive.
- An invalid request returns HTTP 400 with `application/problem+json` and persists neither the Invoice header nor any InvoiceLine.
- A valid header and line set is accepted with HTTP 201 and persisted as a complete aggregate.

Reference validity, tenant isolation, deleted references, UnitPrice precision, numeric boundaries, duplicate line numbers, snapshots, and persistence-failure rollback remain assigned to their dedicated acceptance cases (including I18-019, I18-020, I18-024, I18-025, I18-028, I18-029, I18-031, I18-034, I18-036 and I18-037 as applicable). They are not credited to I18-017 by this evidence.

## Test evidence

Integration test file:

`Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/InvoiceEndpointIntegrationTests.cs`

The I18-017 focused selection contains six tests per provider:

1. `PostInvoice_WithZeroLineNumber_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines`
2. `PostInvoice_WithNoLines_ReturnsBadRequestAndDoesNotPersistInvoice`
3. `PostInvoice_WithZeroQuantity_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines`
4. `PostInvoice_WithFractionalQuantity_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines`
5. `PostInvoice_WithZeroUnitPrice_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines`
6. `PostInvoice_WithValidHeaderAndLines_CreatesInvoiceAndPersistsCompleteAggregate`

The fractional-quantity test was first added in commit [b5adc6a](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/b5adc6a4904ba15b5404479b6665a2e729dff3ed). Its RED result was reproduced locally on PostgreSQL, SQL Server and MySQL: the endpoint returned HTTP 201 and persisted both the Invoice and InvoiceLine for Quantity = 1.5.

The production correction was applied in commit [d57a360](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/d57a36089438dc7f75b72710c617b6b6c24806d6). `CreateInvoiceAsync` now rejects a Quantity when it is not greater than zero or differs from `decimal.Truncate(Quantity)`. Validation runs before reference lookup and persistence.

## Local provider results after the correction

| Provider | Passed | Failed | Result |
|---|---:|---:|---|
| PostgreSQL | 6 | 0 | GREEN |
| Microsoft SQL Server | 6 | 0 | GREEN |
| MySQL | 6 | 0 | GREEN |
| **Total** | **18** | **0** | **GREEN** |

The test output confirms:
- Fractional Quantity returns HTTP 400 with `application/problem+json`.
- Empty line collections and the other invalid line values are rejected.
- The invalid aggregate leaves no Invoice header or InvoiceLine persisted.
- The valid aggregate continues to return HTTP 201 and persists the header and lines.

MySQL Testcontainers readiness required retries before startup completed; migrations and all six tests then succeeded. This transient readiness output did not affect the test result.

## GitHub Actions

The following workflow results for production commit [d57a360](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/d57a36089438dc7f75b72710c617b6b6c24806d6) were reported complete and GREEN:

- CI #808 — GREEN.
- Code Coverage #648 — GREEN.
- Reference Client #761 — GREEN.

## Conclusion

**I18-017 meets its defined intrinsic invoice-line validation acceptance criteria and is eligible for CUBIERTO in the Issue #18 traceability workbook.**

This conclusion is limited to I18-017; it does not mark the separate reference, precision, boundary, uniqueness, snapshot or rollback cases as covered.
