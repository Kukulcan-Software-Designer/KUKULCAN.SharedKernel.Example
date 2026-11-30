# Issue #18 — I18-020 Execution Evidence

**Date:** 2026-11-30  
**Branch:** `FEATURES/M4-Issue-18-WebAPI-Business`  
**Case:** I18-020 — Transaction rollback  
**Validation commit:** [`285fa8f075f7e4aa717e1f6fd934857db209ca5e`](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/285fa8f075f7e4aa717e1f6fd934857db209ca5e)  
**Traceability workbook:** `Issue_18_T16-T17_I18-001-I18-037_Traceability.xlsx`

## Approved case boundary

I18-020 forces a persistence failure while inserting a document line during either:

- `POST /api/example/invoices`
- `POST /api/example/prod-invoices`

The expected result is HTTP 500 with `application/problem+json` and a sanitized generic ProblemDetails response. The database constraint name, provider exception details, and stack trace must not be exposed in the HTTP response. The entire document aggregate must be rolled back: neither its header nor any line may remain persisted.

This evidence is limited to the line-insert failure point. I18-037 remains a separate case for a failure after document creation has begun but before all lines complete. Missing references, foreign-tenant references, and deleted references remain under I18-019, I18-024/I18-034, and I18-025 respectively.

## Integration tests

The failure is forced through a temporary provider-specific database CHECK constraint added by the test helper and removed after the request.

Test helper:

`Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/DocumentLinePersistenceFailureConstraint.cs`

| Endpoint | Test file | Test method |
|---|---|---|
| Invoice | `Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/InvoiceEndpointIntegrationTests.cs` | `PostInvoice_I18_020_WhenLineInsertFails_ReturnsSanitizedProblemAndDoesNotPersistAggregate` |
| ProdInvoice | `Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/ProdInvoiceEndpointIntegrationTests.cs` | `PostProdInvoice_I18_020_WhenLineInsertFails_ReturnsSanitizedProblemAndDoesNotPersistAggregate` |

Each test verifies the controlled HTTP failure, the ProblemDetails content type, the absence of the generated database constraint name from the response, and the absence of the document header and lines after the failed save.

## TDD and production correction

The initial focused tests exposed a genuine HTTP error-contract defect: the forced database failure returned HTTP 500 as `text/plain` and exposed provider/EF exception details and the stack trace. The persisted-state assertions did not report failures, indicating that the aggregate was already being rolled back.

The correction was kept in `Source/WebAPI/KUKULCAN.SharedKernel.Example.WebApi/Program.cs`:

- `AddProblemDetails` supplies generic title/detail text for HTTP 500.
- `UseExceptionHandler` returns the generic ProblemDetails response for unexpected exceptions.
- `BadHttpRequestException` retains its original HTTP status code, preserving malformed-JSON HTTP 400 behavior.

The first global exception-handler change was followed by a regression in the malformed-JSON tests (HTTP 500 instead of HTTP 400). Commit [`285fa8f`](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/285fa8f075f7e4aa717e1f6fd934857db209ca5e) corrected that behavior. No explicit transaction code was added to either document endpoint; the provider-backed tests verify that the existing aggregate save leaves no header or lines after the line insert fails.

## Local provider results

Focused I18-020 tests were run at local HEAD `285fa8f` in Release configuration.

| Provider | Invoice | ProdInvoice | Total |
|---|---:|---:|---:|
| PostgreSQL | 1/1 GREEN | 1/1 GREEN | 2/2 GREEN |
| Microsoft SQL Server | 1/1 GREEN | 1/1 GREEN | 2/2 GREEN |
| MySQL | 1/1 GREEN | 1/1 GREEN | 2/2 GREEN |
| **Total** | **3/3 GREEN** | **3/3 GREEN** | **6/6 GREEN** |

For every provider, the tests completed the forced line-insert failure and passed the HTTP response and non-persistence assertions. MySQL Testcontainers readiness required retries before startup; the container and initial EF Core migrations then completed successfully.

## Local HTTP regression checks

The two malformed-JSON regression tests were run separately in `KUKULCAN.SharedKernel.Example.WebApi.Tests` at the same local HEAD `285fa8f`.

| Test file | Test method | Result |
|---|---|---|
| `AuthenticationEndpointTests.cs` | `PostLogin_WithMalformedJson_ReturnsBadRequest` | GREEN — HTTP 400 |
| `JsonEngineQueryEndpointTests.cs` | `PostJsonEngineQuery_WithMalformedJson_ReturnsBadRequest` | GREEN — HTTP 400 |
| **Total** | **2 tests** | **2/2 GREEN** |

These are Web API regression tests, not database-provider tests; they were run once, separately from the six provider-backed I18-020 invocations.

## GitHub Actions

For validation commit [`285fa8f075f7e4aa717e1f6fd934857db209ca5e`](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/285fa8f075f7e4aa717e1f6fd934857db209ca5e):

| Workflow | Run | Result |
|---|---:|---|
| CI (push) | [#833](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46514489391) | GREEN |
| Code Coverage (push) | [#665](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46514489240) | GREEN |
| Reference Client (push) | [#786](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46514489394) | GREEN |
| CI (pull request) | [#834](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46514500878) | GREEN |
| Reference Client (pull request) | [#787](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46514500697) | GREEN |

## Coverage decision

**I18-020 is CUBIERTO.**

- The Invoice and ProdInvoice line-insert failure tests pass on PostgreSQL, Microsoft SQL Server, and MySQL (6/6).
- The HTTP response is HTTP 500 with `application/problem+json` and sanitized generic ProblemDetails.
- Neither document header nor any document line remains persisted after the forced failure.
- The two malformed-JSON regression checks pass (2/2, HTTP 400).
- CI #833, Code Coverage #665, and Reference Client #786 are GREEN; the pull-request CI #834 and Reference Client #787 runs are also GREEN.

This decision credits only the I18-020 line-persistence rollback boundary. I18-037 and all other independent acceptance cases retain their own coverage status.
