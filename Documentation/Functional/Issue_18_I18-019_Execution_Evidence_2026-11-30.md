# Issue #18 — I18-019 Execution Evidence

**Date:** 2026-11-30  
**Branch:** `FEATURES/M4-Issue-18-WebAPI-Business`  
**Case:** I18-019 — Reject document creation when a referenced Client, Provider, or Product ID does not exist.

## Approved case boundary

I18-019 covers nonexistent references only:

- `POST /api/example/invoices`: nonexistent `ClientId` or line `ProductId`.
- `POST /api/example/prod-invoices`: nonexistent `ProviderId` or line `ProductId`.

The other references in each request are valid and belong to the authenticated tenant. The expected behavior is HTTP 404 Not Found, with no document header or lines persisted.

Foreign-tenant references remain assigned to I18-024/I18-034. Deleted or inactive master references remain assigned to I18-025. Transaction rollback after a persistence-stage failure remains assigned to I18-020/I18-037. These behaviors are not claimed as covered by this evidence.

## Integration tests

| Endpoint | Test method | Variants | Assertions |
|---|---|---:|---|
| `POST /api/example/invoices` | `PostInvoice_I18_019_WithNonexistentClientOrProductReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines` | 2 | A nonexistent Client ID or Product ID returns 404; Invoice and InvoiceLine counts remain zero |
| `POST /api/example/prod-invoices` | `PostProdInvoice_I18_019_WithNonexistentProviderOrProductReference_ReturnsNotFoundAndDoesNotPersistProdInvoiceOrLines` | 2 | A nonexistent Provider ID or Product ID returns 404; ProdInvoice and ProdInvoiceLine counts remain zero |

Test files:

- `Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/InvoiceEndpointIntegrationTests.cs`
- `Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/ProdInvoiceEndpointIntegrationTests.cs`

Test commits:

- Sales Invoice tests: [`ed6aa380a9ab34daea94cd59def08d7eb16b9896`](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/ed6aa380a9ab34daea94cd59def08d7eb16b9896)
- Purchase Invoice tests: [`754447ccecd87272b2530ad9d6acd34500750295`](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/commit/754447ccecd87272b2530ad9d6acd34500750295)

## Local provider results

| Provider | Invoice | ProdInvoice | Total |
|---|---:|---:|---:|
| PostgreSQL | 2/2 GREEN | 2/2 GREEN | 4/4 GREEN |
| SQL Server | 2/2 GREEN | 2/2 GREEN | 4/4 GREEN |
| MySQL | 2/2 GREEN | 2/2 GREEN | 4/4 GREEN |
| **Total** | **6/6 GREEN** | **6/6 GREEN** | **12/12 GREEN** |

All four cases passed for each provider. MySQL Testcontainers completed startup and the fixture's EF Core migrations completed successfully before the tests ran.

## GitHub Actions

For commit `754447ccecd87272b2530ad9d6acd34500750295`:

| Workflow | Run | Result |
|---|---:|---|
| CI | #813 | GREEN |
| Code Coverage | #653 | GREEN |
| Reference Client | #766 | GREEN |

The workflow results are recorded from the execution confirmation supplied for this commit.

## RED / production-source assessment

No RED was observed. The new tests were GREEN immediately against the existing endpoint implementation. Inspection of the creation paths showed that Client/Provider and Product references are resolved within the authenticated tenant before the document aggregate is persisted; a missing reference returns 404 before persistence.

No production-source change was necessary or made for I18-019. No artificial failing expectation was introduced. This is a test-only verification case where the existing implementation already satisfied the approved contract.

## Coverage decision

I18-019 is **CUBIERTO**:

- 12/12 local invocations GREEN across PostgreSQL, SQL Server, and MySQL.
- CI #813 GREEN.
- Code Coverage #653 GREEN.
- Reference Client #766 GREEN.
- Non-persistence of both document headers and lines verified on all three providers.
- Scope limited to nonexistent same-tenant IDs; other reference-lifecycle and tenant-isolation cases remain separate.
