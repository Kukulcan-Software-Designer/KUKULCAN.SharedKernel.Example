# Issue #18 — HTTP Test Matrix Addendum

**Version:** 1.4 — approved current-UTC-date rule for Invoice/ProdInvoice creation (I18-035), retaining the deleted/inactive-reference clarification.
**Base document:** `Diseno_Funcional_WebAPI_Example.docx`, consolidated functional design v1.4, including approved decisions D-01–D-15, the Issue #18 scope, the HTTP 404 rule for deleted/inactive references, and the current-UTC-date rule for document creation.
**Branch:** `FEATURES/M4-Issue-18-WebAPI-Business`
**Traceability workbook:** `Issue_18_T16-T17_I18-001-I18-037_Traceability.xlsx`
**Purpose:** Define the HTTP acceptance cases owned by Issue #18 and make their expected observable behavior explicit before implementation.

This addendum complements the consolidated functional design and the Issue #18 traceability workbook. It does not reopen or replace the approved functional decisions. Version 1.4 records D-15, which resolves the previously underspecified I18-035 creation-date rule. T16 and T17 retain their existing identifiers and are included because they are the first implemented acceptance slice for Issue #18. I18-001–I18-037 are the remaining approved cases.

All applicable cases must be exercised through the Web API using `WebApplicationFactory` and a real provider-backed database. Provider parity is required for PostgreSQL, Microsoft SQL Server, and MySQL: the externally observable contract and persisted business result must be equivalent.

## Acceptance cases

| ID | Group | Case / stimulus | Expected result |
|---|---|---|---|
| T16 | Client creation | POST a valid Client payload (`name`, optional `city`, `state`, `postalCode`) with an authenticated tenant context | HTTP 201 Created; response identifies the created Client and returns the submitted values; `Location` is present and `tenantId` is not exposed. The persisted Client has the authenticated `TenantId`, preserves the submitted values, and starts active (`IsDeleted=false`). Verified GREEN on PostgreSQL, Microsoft SQL Server, and MySQL |
| T17 | Provider creation | POST a valid Provider payload (`name`, optional `city`, `state`, `postalCode`) with an authenticated tenant context | HTTP 201 Created; response identifies the created Provider and returns the submitted values; `Location` is present and `tenantId` is not exposed. The persisted Provider has the authenticated `TenantId`, preserves the submitted values, and starts active (`IsDeleted=false`). Verified GREEN on PostgreSQL, Microsoft SQL Server, and MySQL |
| I18-001 | Client creation validation | POST a Client with a missing or blank required field | HTTP 400; no Client is persisted |
| I18-002 | Provider creation validation | POST a Provider with a missing or blank required field | HTTP 400; no Provider is persisted |
| I18-003 | Client / Provider validation | POST Client or Provider data exceeding an approved field-length limit | HTTP 400; no invalid entity is persisted |
| I18-004 | Client / Provider creation | Create valid Client and Provider records under Tenant A | HTTP 201 for each operation; each record is persisted with Tenant A; no record is created for another tenant |
| I18-005 | Client update | PUT a valid update for a Client owned by the authenticated tenant | HTTP 200; editable fields are updated; Id and TenantId remain unchanged |
| I18-006 | Provider update | PUT a valid update for a Provider owned by the authenticated tenant | HTTP 200; editable fields are updated; Id and TenantId remain unchanged |
| I18-007 | Product update | PUT a valid update for a Product owned by the authenticated tenant | HTTP 200; only fields allowed by the approved update contract change; Id and TenantId remain unchanged |
| I18-008 | Warehouse update | PUT a valid update for a Warehouse owned by the authenticated tenant | HTTP 200; only fields allowed by the approved update contract change; Id and TenantId remain unchanged |
| I18-009 | Update not found | PUT an update for a resource identifier that does not exist | HTTP 404; no resource is created and no existing resource changes |
| I18-010 | Tenant isolation on update | PUT a resource that exists but belongs to another tenant | HTTP 404 Not Found (tenant-hiding response); no data or ownership changes |
| I18-011 | Update validation | PUT a payload that violates an approved required-field, length, or domain constraint | HTTP 400; the previously persisted state remains unchanged |

### I18-011 — approved update-field constraints

The following maximum lengths are the acceptance limits for the editable fields. Required fields must not be null, empty, or whitespace-only after trimming; optional fields may be null or empty. Any invalid PUT returns HTTP 400 and leaves the complete persisted record unchanged.

| Entity | Field | Requirement | Maximum length |
|---|---|---|---:|
| Client / Provider | Name | Required | 200 |
| Client / Provider | City | Optional | 120 |
| Client / Provider | State | Optional | 120 |
| Client / Provider | PostalCode | Optional | 32 |
| Product | Code | Required | 64 |
| Product | Name | Required | 200 |
| Product | Description | Optional | 1000 |
| Warehouse | Name | Required | 160 |
| Warehouse | City | Optional | 120 |
| Warehouse | State | Optional | 120 |
| Warehouse | PostalCode | Optional | 32 |

`Warehouse.Name` is limited to 160 characters to match the shared persistence mapping (`ExampleDbContextModelConfiguration`). The boundary acceptance test must accept exactly 160 characters; 161 characters must be rejected. `Product.Code` uniqueness remains a separate HTTP 409 conflict rule, not an I18-011 HTTP 400 length/required-field failure.
| I18-012 | Stock quantity | Submit a valid controlled stock-quantity change for a WarehouseStock owned by the authenticated tenant | HTTP 200; the requested quantity is persisted for the intended stock record only |
| I18-013 | Stock quantity validation | Submit an invalid stock quantity, including a value outside the approved domain constraints | HTTP 400; the original quantity remains unchanged |
| I18-014 | Stock tenant isolation | Attempt to change stock belonging to another tenant | HTTP 404 Not Found (tenant-hiding response); no stock quantity or ownership changes |
| I18-015 | Invoice creation | POST a valid Invoice header with at least one complete valid line | HTTP 201; header and all lines are persisted atomically and associated with the correct tenant |
| I18-016 | ProdInvoice creation | POST a valid ProdInvoice header with at least one complete valid line | HTTP 201; header and all lines are persisted atomically and associated with the correct tenant |
| I18-017 | Invoice line validation | POST an Invoice with at least one line whose LineNumber is not positive, whose Quantity is not a positive integer, or whose UnitPrice is not positive | HTTP 400; neither the Invoice header nor any of its lines is persisted. The dedicated I18-017 tests exercise Quantity = 0 and a fractional Quantity while keeping the document references and remaining line fields valid |
| I18-018 | ProdInvoice line validation | POST a ProdInvoice with at least one line whose LineNumber is not positive, whose Quantity is not a positive integer, or whose UnitPrice is not positive | HTTP 400; neither the ProdInvoice header nor any of its lines is persisted |
| I18-019 | Document references | POST an Invoice with a nonexistent Client or Product ID, or a ProdInvoice with a nonexistent Provider or Product ID; all other referenced entities are valid and belong to the authenticated tenant | HTTP 404 Not Found; no document header or lines are persisted. This case is limited to nonexistent IDs; foreign-tenant references remain in I18-024/I18-034 and deleted master references in I18-025 |
| I18-020 | Transaction rollback | Force a line-persistence failure during Invoice or ProdInvoice creation | HTTP 500 with `application/problem+json` and a sanitized generic ProblemDetails response; the transaction rolls back the document header and every line, with no persistence-stage details exposed |
| I18-021 | Document snapshots | Create a document and then change the referenced master data | The document's stored snapshots continue to reflect the values captured when the document was created |
| I18-022 | Update concurrency | Submit two updates based on the same resource version; let the first succeed and then submit the stale update | First update returns HTTP 200; stale update returns HTTP 409 and does not overwrite the first update |
| I18-023 | Stock concurrency | Submit two stock changes based on the same stock version; let the first succeed and then submit the stale change | First change returns HTTP 200; stale change returns HTTP 409 and does not overwrite the current stock state |
| I18-024 | Tenant isolation on references | Attempt to create or update a document using a reference or tenant context belonging to another tenant | A foreign-tenant resource reference returns HTTP 404 Not Found to preserve tenant hiding; a mismatched tenant context is rejected by the approved authentication/tenant contract. No cross-tenant relationship or partial data is persisted |
| I18-025 | Deleted master references | Attempt to create a new Invoice using a deleted/inactive Client or Product, or a new ProdInvoice using a deleted/inactive Provider or Product | HTTP 404 Not Found, using the same tenant-hiding behavior as nonexistent references (I18-019) and foreign-tenant references (I18-024/I18-034); no document header or lines are persisted. Previously created documents and their line snapshots remain readable and unchanged |
| I18-026 | Integer quantity | Persist and retrieve a valid positive whole-number quantity | The exact integer quantity is preserved; fractional quantities are not part of the InvoiceLine or ProdInvoiceLine contract |
| I18-027 | Decimal price | Persist and retrieve a valid price with supported decimal precision | The exact supported decimal value is preserved; no unintended rounding or truncation occurs |
| I18-028 | Unit-price precision validation | Submit a UnitPrice with more than two fractional digits | HTTP 400; the price is not silently rounded or altered and no invalid data is persisted. Fractional Quantity values are rejected as non-integer line quantities under I18-017 and I18-018 |
| I18-029 | Numeric domain boundaries | Submit quantities and prices at, below, and above the approved bounds, including prohibited signs | Exercise values immediately below, exactly at, and immediately above each approved boundary, plus prohibited signs. Approved boundary values are accepted; prohibited values are rejected consistently without persistence. Do not introduce numeric limits not stated in the approved functional design |
| I18-030 | Line numbering | Create an Invoice or ProdInvoice with positive line numbers | Every line is associated with the correct document and its positive line number is persisted unchanged |
| I18-031 | Line numbering validation | Create a document containing duplicate `(InvoiceId, LineNumber)` pairs within the same document | The whole operation is rejected; no header or partial line set is persisted. The same LineNumber remains valid in a different document |
| I18-032 | Repeated product lines | Create a document containing the same Product on more than one line | Behavior follows the approved repeated-product rule; the test must not impose an additional uniqueness restriction |
| I18-033 | Product reference | Create a document line referencing a Product belonging to the same tenant | The line is persisted with the correct Product relationship and document association |
| I18-034 | Foreign Product reference | Create a document line referencing a Product belonging to another tenant | The request is rejected; no document or partial line set is persisted |
| I18-035 | Issue date validation | POST an Invoice or ProdInvoice with `IssuedAt` whose calendar date, after normalizing the supplied ISO 8601 instant (explicit offset/time zone required) to UTC, is earlier than or later than the current UTC calendar date; also POST each document type with today's UTC date | A past or future UTC calendar date returns HTTP 400 Bad Request; neither the document header nor any lines are persisted. A `IssuedAt` on the current UTC calendar date is accepted when all other validations pass. The rule is identical for Invoice and ProdInvoice and all three providers |
| I18-036 | Header and line snapshots | Create a document with valid header and line data | The approved header and line snapshot fields are persisted with the values present at creation time |
| I18-037 | Complete transaction rollback | Cause a failure after document creation has begun but before all lines complete | The transaction leaves no document header and no lines persisted |

### I18-035 — approved current issue-date rule

For both `POST /api/example/invoices` and `POST /api/example/prod-invoices`, the `issuedAt` value must be an ISO 8601 instant with an explicit UTC offset or time zone. Normalize that instant to UTC before comparing its calendar date with the current UTC calendar date at validation time. Only the current UTC calendar date is accepted: earlier dates and later dates are rejected with HTTP 400 Bad Request. The server's local time zone must never affect the result. The rule is the same for Invoice and ProdInvoice and must behave identically on PostgreSQL, Microsoft SQL Server, and MySQL. A rejected request must leave no document header and no lines persisted.

The I18-035 test set must include, for both document types, a valid `issuedAt` on the current UTC date, a past UTC date, and a future UTC date. At least one request must use a non-zero offset that crosses a UTC calendar-day boundary, proving that validation compares the normalized UTC date rather than the unnormalized date text. The valid-current-date case must persist the aggregate only when all other validations pass.


### I18-025 — deleted/inactive master references (version 1.3 clarification)

The approved HTTP response for a deleted or inactive master reference is **404 Not Found**. The response must preserve the same tenant-hiding behavior as the response for a nonexistent reference (I18-019) or a foreign-tenant reference (I18-024/I18-034). The response must not disclose whether the reference exists but is deleted/inactive, does not exist, or belongs to another tenant.

| Document creation request | Deleted/inactive reference | Expected result | Required persisted-state and history assertions |
|---|---|---|---|
| `POST /api/example/invoices` | `Client` | HTTP 404 Not Found | No `Invoice` header or `InvoiceLine` is persisted; the Client is not modified |
| `POST /api/example/prod-invoices` | `Provider` | HTTP 404 Not Found | No `ProdInvoice` header or `ProdInvoiceLine` is persisted; the Provider is not modified |
| `POST /api/example/invoices` | `Product` on any submitted line | HTTP 404 Not Found | No `Invoice` header or any `InvoiceLine` is persisted; the Product is not modified |
| `POST /api/example/prod-invoices` | `Product` on any submitted line | HTTP 404 Not Found | No `ProdInvoice` header or any `ProdInvoiceLine` is persisted; the Product is not modified |

The rule applies to the complete document aggregate: if any required master reference is deleted/inactive, the request is rejected and no header or line may remain persisted. A response for a deleted/inactive reference must be externally indistinguishable in status and tenant-hiding purpose from the corresponding nonexistent or foreign-tenant reference response. Previously created Invoices and ProdInvoices, including their line snapshots, remain readable and unchanged after a referenced master is deleted/inactivated.

This clarification defines the reference-validation behavior for Issue #18; it does **not** move the Client/Provider soft-delete lifecycle implementation from Issue #19 into Issue #18. The case verifies rejection of new associations only.

### I18-020 — transaction rollback boundary

The focused I18-020 execution forces the relational database to reject an InvoiceLine or ProdInvoiceLine insert after the document aggregate has been submitted for persistence. The request must fail with HTTP 500 and a generic ProblemDetails response using `application/problem+json`; the response must not expose the database constraint name, provider exception, or stack trace. The persisted document header and every line must be absent after the failed request.

This case covers the line-insert failure point for both document endpoints. It does not replace I18-037, which separately covers a failure after document creation has begun but before all lines complete. See `Issue_18_I18-020_Execution_Evidence_2026-11-30.md` for the verified test methods, provider results, regression checks, and workflow evidence.

## Common InvoiceLine and ProdInvoiceLine functional contract

The following rules apply equally to `InvoiceLine` (sales invoices) and `ProdInvoiceLine` (purchase invoices). They are the approved functional contract for creating a document aggregate. A new document must contain at least one line; each submitted line must satisfy the line rules below.

| Field / aspect | Functional rule | Acceptance condition |
|---|---|---|
| Document relationship | Every line belongs to exactly one existing parent document. | `InvoiceId` or `ProdInvoiceId` is assigned by the server to the document being created; a line cannot be persisted independently. |
| Minimum lines | A document exists only when at least one item is included. | `Lines.Count >= 1`; an empty or missing line collection is rejected with HTTP 400 and no document or lines persisted. |
| `LineNumber` | Required and strictly positive. | `LineNumber > 0`. |
| Line-number uniqueness | Unique only within its parent document. | The pair `(InvoiceId, LineNumber)` or `(ProdInvoiceId, LineNumber)` is unique. The same `LineNumber` may be reused in another document. |
| `ProductId` | Required on every line. | A line without a Product reference is invalid. |
| Product tenant | The referenced Product must belong to the authenticated tenant. | Resolve the Product using the server-authenticated `TenantId`; never trust a tenant identifier supplied by the request. Foreign-tenant references are covered by I18-024 and I18-034. |
| Product active state | A deleted/inactive Product cannot be used in a newly created document. | Reject a deleted/inactive Product with HTTP 404 Not Found, indistinguishable from a nonexistent or foreign-tenant reference. Do not persist the document header or any line. This must not delete, rewrite, or invalidate lines in documents created before the Product was deleted; deleted-master behavior is covered by I18-025. |
| `Quantity` | Required, integer, and strictly positive. Fractional quantities are not permitted. | `Quantity > 0` and has no fractional component. Zero, negative, and fractional values are rejected. |
| `UnitPrice` | Required and strictly positive. | `UnitPrice > 0`; zero and negative prices are rejected. |
| `UnitPrice` precision | Decimal precision 18, scale 2. | At most 18 total digits and no more than 2 fractional digits. Values with additional fractional digits are rejected, not silently rounded. |
| Product snapshots | Preserve the Product identity details captured when the document is created. | Persist `ProductCode` and `ProductName` as line snapshots. Later Product changes or deletion do not rewrite historical document lines. |

The line-number rule is scoped to the parent document, not globally to all documents. For example, line 1 may exist in both Invoice A and Invoice B, but Invoice A cannot contain two lines numbered 1. The corresponding relational uniqueness key is therefore the parent document identifier plus `LineNumber` (and `TenantId` as part of the physical key where required by the tenant-scoped EF model).

These rules distinguish intrinsic line validation (I18-017 and I18-018) from reference validation and lifecycle rules. Nonexistent Products are covered by I18-019; foreign-tenant references are covered by I18-024 and I18-034; deleted/inactive master references are covered by I18-025 and return HTTP 404 using the same tenant-hiding behavior. In all three cases, no document header or lines may be persisted. Historical documents and snapshots remain readable and unchanged. UnitPrice precision is covered by I18-028; numeric boundaries are covered by I18-029; and duplicate line numbers are covered by I18-031. A rejection during persistence and aggregate rollback remain covered by I18-020 and I18-037.

## I18-012 — warehouse-stock quantity update HTTP matrix

I18-012 is verified as a provider-independent HTTP contract through the Example Web API and a real provider-backed database. The update uses an absolute destination quantity, not a delta. A successful update requires the current strong ETag in `If-Match`, returns HTTP 200 with the next strong ETag, and changes only the stock quantity. The application-managed `Version` is persisted as an integer, starts at 1, and increases exactly once for each successful update. Every response ETag must be strong and represent that persisted version. Rejected requests must leave the persisted quantity, version, tenant ownership, stock identity, and warehouse/product relationships unchanged. HTTP 400 validation responses must use `application/problem+json` and the ProblemDetails shape defined in section 3.2 of the functional design.

| Test method | HTTP stimulus | Expected HTTP result | Required persisted-state assertion |
|---|---|---|---|
| `PutWarehouseStock_WithValidAbsoluteQuantityAndCurrentVersion_UpdatesOnlyQuantity` | PUT a positive quantity with `If-Match: "1"` | 200; strong ETag `"2"`; response identifies the stock, warehouse, product, and absolute quantity | Persisted Quantity is replaced; Version advances from 1 to 2; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithZeroQuantityAndCurrentVersion_AcceptsZero` | PUT quantity zero with the current ETag | 200; strong ETag `"2"` | Quantity is persisted as zero; Version advances from 1 to 2; all stock identity, tenant, and relationship fields remain unchanged |
| `PutWarehouseStock_WithNegativeQuantity_ReturnsBadRequestAndPreservesQuantity` | PUT a negative quantity | 400 with ProblemDetails | Quantity and Version remain unchanged; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithMoreThanThreeFractionalDigits_ReturnsBadRequestAndPreservesQuantity` | PUT a quantity with more than three fractional digits | 400 with ProblemDetails; no silent rounding | Quantity and Version remain unchanged; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithoutIfMatch_ReturnsPreconditionRequiredAndPreservesQuantity` | PUT without `If-Match` | 428 | Quantity and Version remain unchanged; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithMalformedIfMatch_ReturnsBadRequestAndPreservesQuantity` | PUT with a malformed `If-Match` value | 400 with ProblemDetails | Quantity and Version remain unchanged; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithStaleVersion_ReturnsConflictAndPreservesCurrentQuantity` | PUT with a syntactically valid but stale version | 409 | Quantity and Version remain unchanged; Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_WithUnknownId_ReturnsNotFoundWithoutCreatingStock` | PUT an unknown stock identifier | 404 | No stock is created; existing stock Quantity, Version, Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_BelongingToAnotherTenant_ReturnsNotFoundAndPreservesForeignStock` | Authenticated Tenant A attempts to PUT Tenant B's stock | 404 tenant-hiding response | Foreign stock Quantity, Version, Id, TenantId, WarehouseId, and ProductId remain unchanged |
| `PutWarehouseStock_TwiceWithSameVersion_RejectsSecondUpdateAsConflict` | Submit two sequential PUT requests using the same original ETag | First request 200 with strong ETag `"2"`; second request 409 | First quantity remains persisted and Version is 2; the stale second request does not overwrite quantity or version |
| `GetWarehouseStockById_ReturnsCurrentRepresentationAndStrongVersionEtag` | GET the stock detail by identifier | 200 with current strong ETag `"1"` | Response contains the stock identifier, warehouse/product identifiers, and current quantity; persisted Version is 1 and stock identity, tenant, and relationships are verified |

All rows above are required on PostgreSQL, Microsoft SQL Server, and MySQL. The test fixture must use an isolated tenant and provider-backed database. For every PUT, query the persisted row after the HTTP response and assert Quantity, Version, Id, TenantId, WarehouseId, and ProductId. Successful PUTs must increment Version exactly once; every rejected PUT must preserve it. GET and successful PUT responses must return a strong ETag whose quoted integer matches the persisted Version. HTTP 400 responses must be ProblemDetails with media type `application/problem+json` and non-empty `type` and `title` plus the matching `status`. These tests do not authorize any production implementation by themselves: keep the production code unchanged until the test suite demonstrates RED against the current behavior.

## Common execution and evidence rules

1. **Test-first sequence:** add or extend the HTTP integration test and run it against the current implementation. If it demonstrates a genuine functional defect, record RED and only then make the minimum production change. If it is GREEN immediately, record that the current implementation already satisfies the case; do not manufacture a RED or make an unnecessary production change.
2. **Provider parity:** run every applicable case against PostgreSQL, Microsoft SQL Server, and MySQL. A case is marked `CUBIERTO` in the workbook only after it passes on all three providers and its evidence is recorded.
3. **HTTP contract:** assert the exact expected status code and, for error responses, the required problem-details content type and response shape where defined by the API contract.
4. **Persistence:** for successful writes, verify the resulting database state, tenant ownership, relationships, and immutable identifiers as applicable. For rejected writes, verify that no forbidden or partial state was persisted.
5. **Atomicity:** for document creation and line failures, verify rollback of the entire aggregate, not merely the HTTP response.
6. **Concurrency:** verify that a stale write cannot overwrite a newer committed state and that the conflict response is HTTP 409 on every provider.
7. **No nominal coverage:** a status-code assertion alone is insufficient when the requirement concerns persisted values, tenant isolation, snapshots, relationships, rollback, or concurrency.
8. **Traceability:** record the actual test file and method, the contract effectively asserted (including limitations), the per-provider result, commit, and execution evidence in the Issue #18 Excel workbook. Do not mark a case covered based only on a successful build or aggregate coverage percentage.

## Scope boundaries

Issue #18 covers the Client and Provider creation operations, the approved entity updates, controlled stock quantity changes, and transactional creation of Invoice and ProdInvoice documents with their lines, including validation, tenant isolation, snapshots, rollback, decimal rules, and concurrency.

The following remain outside this Issue #18 implementation scope:

- Client and Provider soft deletion and deleted-record lifecycle behavior assigned to Issue #19.
- Generic PUT or DELETE operations for Invoice and ProdInvoice.
- Independent CRUD endpoints for Invoice or ProdInvoice lines.
- Inventory movement functionality.
- Accounting, posting, payment, or other document workflow not explicitly included in the approved Issue #18 design.

The addendum is an acceptance specification, not authorization to implement every case in one change. Continue in small TDD slices, preserving the approved branch workflow and obtaining explicit authorization before any pull request merge.


## Version history

| Version | Changes |
|---|---|
| 1.4 | Approved clarification D-15 for I18-035: Invoice and ProdInvoice creation accepts only an `IssuedAt` whose UTC calendar date is the current UTC date; past and future dates return HTTP 400 and persist neither header nor lines. Requires an explicit ISO 8601 offset/time zone, UTC normalization, no server-local time-zone dependency, and provider parity. |
| 1.3 | Approved clarification: deleted/inactive Client, Provider, or Product references used in new Invoice/ProdInvoice creation return HTTP 404 with the same tenant-hiding behavior as nonexistent and foreign-tenant references. No document header or lines are persisted; historical documents and snapshots remain readable and unchanged. |
| 1.2 | Approved Issue #18 acceptance matrix and scope baseline, including cases I18-001–I18-037. |
