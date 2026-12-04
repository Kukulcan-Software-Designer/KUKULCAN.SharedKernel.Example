# Issue #19 — Test Matrix Addendum

**Issue:** [#19 — Enforce soft deletion and historical data retention policies](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/issues/19)  
**Milestone:** M4  
**Repository:** `Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example`  
**Normative source:** `Documentation/Functional/Diseno_Funcional_WebAPI_Example.docx` on `Develop` (Git blob SHA: `b72d85c158c0c1a2cd1c61067c93e2cde5e03763`)  
**Scope:** Soft deletion of `Client` and `Provider`, controlled visibility of deleted records, and preservation of commercial history.  
**Matrix workbook:** `Issue_19_Test_Matrix_Traceability.xlsx`

## 1. Purpose

This addendum defines the acceptance-test scope for Issue #19. The Word functional design remains the normative source. This document and the workbook translate its rules into traceable, executable criteria; neither proves implementation nor test execution.

Issue #19 must complete the API behavior for the existing soft-delete mechanism rather than recreate persistence functionality that is already correct. Any change to Domain or Infrastructure must be justified by a genuine failing test.

## 2. Normative functional rules

1. `Client` and `Provider` are deleted logically through `DELETE /api/example/clients/{id}` and `DELETE /api/example/providers/{id}`. Physical deletion is not permitted.
2. Decision **D-13**: a successful DELETE returns **HTTP 204** and is **idempotent**. Repeating the operation for an already deleted record must not create additional effects.
3. `IsDeleted` and `DeletedOn` are server-controlled. They must not be bindable from public write DTOs. `TenantId` is always taken from the authenticated server context.
4. Ordinary list and detail queries exclude deleted `Client` and `Provider` records. A deleted record requested through the ordinary detail endpoint is hidden using the same not-found behavior as a nonexistent or foreign-tenant resource.
5. Access to deleted `Client` and `Provider` records requires the explicit query parameter `includeDeleted=true` and an authenticated user holding the approved `Administrador` and/or `Manager` role. The parameter alone never grants access. The business requirement is approved; its technical mapping must still be reconciled with D-07 and the current authorization implementation. This addendum does not introduce new role or claim names.
6. Historical `Invoice` and `ProdInvoice` records, their lines, foreign-key relationships and stored snapshots remain queryable after the related `Client` or `Provider` is soft-deleted. Historical reads must not reactivate or modify the master record.
7. A new `Invoice` or `ProdInvoice` cannot be created using a soft-deleted `Client` or `Provider`; the API returns HTTP 404 and persists neither the document header nor its lines.
8. The API does not permit DELETE operations for `Invoice`, `ProdInvoice`, `InvoiceLine` or `ProdInvoiceLine`; requests to those unsupported DELETE operations must return **HTTP 405 Method Not Allowed**. Commercial history must remain intact.
9. The policy must behave equivalently in PostgreSQL, SQL Server and MySQL, including HTTP behavior, persisted state, tenant isolation and referential integrity.

## 3. Acceptance matrix

The workbook contains 24 cases, all initially marked `PENDIENTE`:

| Group | Cases | Coverage |
|---|---|---|
| A–B | I19-001–I19-004 | Client/Provider soft deletion, retained data, HTTP 204 and idempotency |
| C | I19-005–I19-008 | Default exclusion from lists and detail |
| D | I19-009–I19-011 | Tenant isolation and not-found behavior |
| E | I19-012–I19-014 | Authentication and permission-gated access to deleted records |
| F–G | I19-015–I19-016 | Historical sales and purchase reads after soft deletion |
| H | I19-017–I19-018 | Rejection of new transactions using deleted master records |
| I | I19-019–I19-021 | No physical deletion of commercial documents or lines |
| J–K | I19-022–I19-023 | Referential integrity and server-controlled lifecycle fields |
| L | I19-024 | Provider parity |

### 3.1 Reusable evidence from Issue #18

Issue #18's `I18-025` already identifies these relevant methods:

- `GetInvoiceById_ReturnsHeaderAndHistoricalLineSnapshotsEvenWhenClientIsDeleted`
- `GetProdInvoiceById_ReturnsHeaderAndHistoricalSnapshotsWhenProviderIsDeletedAndProductChanges`
- `PostInvoice_I18_025_WithDeletedClientReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines`
- `PostProdInvoice_I18_025_WithDeletedProviderReference_ReturnsNotFoundAndDoesNotPersistProdInvoiceOrLines`

These tests may be reused as evidence only after mapping their actual assertions to I19-015–I19-018. The Issue #18 workbook marks I18-025 as pending under its expanded v1.5 criteria; do not infer full coverage from the existence of the methods or from an aggregate GREEN run. Issue #18 does not cover the Client/Provider DELETE endpoint lifecycle, idempotency, ordinary list/detail exclusion or deleted-record authorization.

## 4. Decisions to close before implementation

The functional design establishes the behavior but leaves two API/security details for Issue #19 to settle explicitly:

### 4.1 Permission for `includeDeleted`

The access condition is approved: the request must explicitly set `includeDeleted=true`, and the authenticated user must hold the `Administrador` and/or `Manager` role. Without both conditions, deleted records must not be returned. This approval establishes the business rule; it does not authorize adding new roles or claims. D-07 prohibits introducing new roles/claims, while the current Auth implementation does not provide a modular `Manager` role. Before implementation, agree how the approved role condition can be represented and enforced without silently changing D-07 or weakening the acceptance criterion. Do not invent claim names or replace the approved role requirement with a different permission.

### 4.2 Exposure of `DeletedOn`

The approved response rule is that `DeletedOn` may contain its stored timestamp only when the request explicitly uses `includeDeleted=true` and the user is authorized under the approved `Administrador` and/or `Manager` role condition. In ordinary queries, or when either condition is absent, `DeletedOn` must not expose a deletion timestamp (it may be omitted or returned as null according to the response DTO convention). `IsDeleted` and `DeletedOn` remain server-controlled and must never be accepted as client-supplied input.

### 4.3 Status for unsupported DELETE routes

The approved contract is **HTTP 405 Method Not Allowed** for DELETE requests against `Invoice`, `ProdInvoice`, `InvoiceLine` and `ProdInvoiceLine`. I19-019–I19-021 must assert 405 and verify that the document headers, lines and historical snapshots remain intact.

## 5. Test implementation and evidence rules

- Use HTTP integration tests through `WebApplicationFactory` and a real relational database through Testcontainers. Unit tests complement but do not replace HTTP integration tests.
- Run each applicable case against PostgreSQL, SQL Server and MySQL.
- Verify persisted state using a fresh `DbContext`, not only the response body or status code.
- For soft delete, verify `IsDeleted`, server-generated `DeletedOn`, unchanged identifiers/tenant/data, and continued existence of the row.
- For authorized `includeDeleted=true` reads, verify that deleted records are returned only for the current tenant and only when the caller satisfies the approved `Administrador` and/or `Manager` role condition. `DeletedOn` must carry its stored value only in this authorized result; it is never writable by the client.
- For historical retention, verify the document header, every line, foreign-key relationships and original snapshots.
- For rejected creation, verify HTTP 404 and the absence of both header and lines.
- A case is `CUBIERTO` only when its complete assertions pass in all three providers and evidence is recorded for local runs, CI, Code Coverage and Reference Client. An aggregate workflow result or coverage percentage alone is insufficient.
- Record test file, method, exact behavior asserted, provider-specific result, commit and execution evidence in the workbook.

## 6. TDD workflow

For each small test slice:

1. Start from the current `Develop` branch state and create a fresh `FEATURES/...` branch for Issue #19.
2. Add the integration test(s) before changing production code.
3. Run the test against the current implementation and record a genuine functional **RED** if one exists.
4. Make the smallest production change needed to satisfy the failing contract. Do not change external shared libraries unless a test proves that it is necessary and the scope is explicitly authorized.
5. Run the focused test, then the relevant suite, against PostgreSQL, SQL Server and MySQL.
6. Record provider-specific evidence and confirm CI, Code Coverage and Reference Client workflows.
7. Review the diff, update the workbook and Addendum if the approved contract changes, and open a PR with English title/description and the appropriate labels/assignee.
8. Merge only after explicit authorization. Confirm post-merge CI GREEN and automatic feature-branch deletion.

If the test is already GREEN before a production change, do not manufacture a RED or make an unnecessary implementation change.

## 7. Scope boundaries

Included: Client/Provider soft delete, idempotency, default visibility, access to deleted records only with explicit `includeDeleted=true` and the approved `Administrador` and/or `Manager` role condition, conditional exposure of `DeletedOn`, tenant isolation, historical Invoice/ProdInvoice reads, rejection of new transactions against deleted masters, HTTP 405 for unsupported DELETE operations on commercial documents and lines, referential integrity and provider parity.

Not included: generic DELETE for Product, Warehouse or WarehouseStock; physical deletion or generic update of commercial documents; independent CRUD for commercial lines; inventory movements; accounting/posting/payment workflows; and implementation of UI-specific behavior in Blazor, Razor Pages, Angular or React. The four clients must consume the stable API contract, while their interface-specific work remains in their own Issues unless the project explicitly expands Issue #19.

## 8. Initial status

- Acceptance cases: **24**
- Initially covered: **0**
- Pending execution/evidence: **24**
- No code, tests, branches, Issues or PRs are changed by preparing these planning artifacts.
