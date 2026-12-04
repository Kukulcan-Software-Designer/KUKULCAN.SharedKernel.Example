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
5. Access to deleted `Client` and `Provider` records requires the explicit query parameter `includeDeleted=true` and the server-side permission `Example.Business.ReadDeleted`. That permission is granted if and only if the authenticated, session-ready user holds at least one of these approved business roles: `Administrador`, `Gerencia` or `Manager`. The parameter alone never grants access. Authorization remains tenant-scoped and is evaluated on the server. This contract does not introduce roles or JWT claims. The existing authorization model must resolve the approved role membership and permission without treating the current JWT claim `role=Admin` as equivalent to the business role `Administrador` unless that mapping is explicitly established by the existing model.
6. `DeletedOn` is an internal persistence/lifecycle field only. It must never be exposed in any public API response, including an authorized `includeDeleted=true` response. Historical `Invoice` and `ProdInvoice` records, their lines, foreign-key relationships and stored snapshots remain queryable after the related `Client` or `Provider` is soft-deleted. Historical reads must not reactivate or modify the master record.
7. A new `Invoice` or `ProdInvoice` cannot be created using a soft-deleted `Client` or `Provider`; the API returns HTTP 404 and persists neither the document header nor its lines.
8. The API does not permit DELETE operations for `Invoice`, `ProdInvoice`, `InvoiceLine` or `ProdInvoiceLine`. Requests to unsupported DELETE routes may return **HTTP 404 Not Found** or **HTTP 405 Method Not Allowed**, according to route/method handling. In either case, no commercial data may be deleted or modified and all historical records and snapshots must remain intact.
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

## 4. Formally approved decisions

The three decisions below were formally approved for Issue #19 and are binding acceptance contracts. They are no longer pending decisions.

### 4.1 Explicit permission for `includeDeleted`

The explicit permission is **`Example.Business.ReadDeleted`**. It is granted if and only if the authenticated, session-ready user holds at least one of the following business roles: **`Administrador`**, **`Gerencia`** or **`Manager`**. A request to read deleted `Client` or `Provider` records must also explicitly include `includeDeleted=true`. Both the query condition and the authorization condition are mandatory; the parameter alone never grants access.

The permission is evaluated server-side and remains constrained to the authenticated tenant. The role/permission decision must use the existing authorization model and must not introduce new roles or JWT claims, in accordance with D-07. In particular, do not assume that the current JWT claim value `Admin` is equivalent to the business role `Administrador`; any such mapping must already be explicitly defined by the authorization model. The current Example/Auth implementation emits `role=Admin` for its bootstrap administrator but does not provide a modular `Gerencia`/`Manager` role catalog or business-permission registry. This planning update does not modify Auth, add claims, or claim that those authorization capabilities are already implemented; the implementation must enforce the approved contract without violating D-07.

### 4.2 `DeletedOn` is internal-only

`DeletedOn` is exclusively an internal persistence and lifecycle field. It must never be included in any public API response, regardless of whether `includeDeleted=true` was supplied or the caller is authorized. It must not be exposed in list DTOs, detail DTOs, error payloads or other public response contracts. The server continues to maintain the stored timestamp internally. `IsDeleted` and `DeletedOn` remain server-controlled and must never be accepted as client-supplied write input.

### 4.3 Status for unsupported commercial DELETE routes

DELETE operations for `Invoice`, `ProdInvoice`, `InvoiceLine` and `ProdInvoiceLine` are unsupported. The corresponding unsupported routes may respond with **HTTP 404 Not Found** or **HTTP 405 Method Not Allowed**, depending on how routing and method handling reject the request. The acceptance contract allows either status; tests must accept only these two statuses and must verify that headers, lines, relationships and historical snapshots remain completely unchanged. A successful response or any deletion/modification of commercial history is forbidden.

## 5. Test implementation and evidence rules

- Use HTTP integration tests through `WebApplicationFactory` and a real relational database through Testcontainers. Unit tests complement but do not replace HTTP integration tests.
- Run each applicable case against PostgreSQL, SQL Server and MySQL.
- Verify persisted state using a fresh `DbContext`, not only the response body or status code.
- For soft delete, verify `IsDeleted`, server-generated `DeletedOn`, unchanged identifiers/tenant/data, and continued existence of the row.
- For authorized `includeDeleted=true` reads, verify that deleted records are returned only for the current tenant and only when the caller has `Example.Business.ReadDeleted`, granted if and only if the authenticated user holds at least one of `Administrador`, `Gerencia` or `Manager`. The permission is evaluated server-side under the existing authorization model and D-07; do not add roles or JWT claims or assume `role=Admin` is equivalent to `Administrador`. `DeletedOn` must never appear in any public response, including authorized results; it remains internal and is never writable by the client.
- For historical retention, verify the document header, every line, foreign-key relationships and original snapshots.
- For rejected creation, verify HTTP 404 and the absence of both header and lines.
- For unsupported DELETE routes on commercial documents/lines, accept HTTP 404 or HTTP 405 only, and verify that no header, line, relationship or historical snapshot changes.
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

Included: Client/Provider soft delete, idempotency, default visibility, access to deleted records only with explicit `includeDeleted=true` and `Example.Business.ReadDeleted` (granted if and only if the authenticated user holds `Administrador`, `Gerencia` or `Manager`), internal-only `DeletedOn` with no public response exposure, tenant isolation, historical Invoice/ProdInvoice reads, rejection of new transactions against deleted masters, HTTP 404 or HTTP 405 for unsupported DELETE operations on commercial documents and lines, referential integrity and provider parity.

Not included: generic DELETE for Product, Warehouse or WarehouseStock; physical deletion or generic update of commercial documents; independent CRUD for commercial lines; inventory movements; accounting/posting/payment workflows; and implementation of UI-specific behavior in Blazor, Razor Pages, Angular or React. The four clients must consume the stable API contract, while their interface-specific work remains in their own Issues unless the project explicitly expands Issue #19.

## 8. Initial status

- Acceptance cases: **24**
- Initially covered: **0**
- Pending execution/evidence: **24**
- No code, tests, branches, Issues or PRs are changed by preparing these planning artifacts.
