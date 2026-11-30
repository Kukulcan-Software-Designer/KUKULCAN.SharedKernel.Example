# I18-018 — Evidencia de ejecución (30-11-2026)

## Alcance acreditado

Caso: **I18-018 — validación de líneas de factura de proveedor (ProdInvoice)**.

Se dispone de evidencia para estos dos escenarios concretos:

1. `PostProdInvoice_WithFractionalQuantity_ReturnsBadRequestAndDoesNotPersistProdInvoiceOrLines`: una cantidad fraccionaria `10.250m` es rechazada con HTTP 400 y el test verifica que no se persisten la cabecera ni las líneas.
2. `PostProdInvoice_WithValidHeaderAndLines_CreatesProdInvoiceAndPersistsCompleteAggregate`: la cantidad válida `10m` permite crear el documento con HTTP 201; el test verifica la respuesta y la persistencia del agregado completo.

El escenario positivo ya existente se ajustó en tres referencias de cantidad, exclusivamente de `10.250m` a `10m`, para que el dato de prueba cumpliera el contrato de cantidad entera.

## Ejecución local por proveedor

Salida consolidada comunicada por el ejecutor: `~/Descargas/salida.txt`.

| Proveedor | Test de cantidad fraccionaria | Test de creación válida | Total |
|---|---:|---:|---:|
| PostgreSQL (`PostgresSql`) | PASS — HTTP 400 | PASS — HTTP 201 | 2/2 |
| MySQL (`MySql`) | PASS — HTTP 400 | PASS — HTTP 201 | 2/2 |
| SQL Server (`SqlServer`) | PASS — HTTP 400 | PASS — HTTP 201 | 2/2 |
| **Total** | **3/3** | **3/3** | **6/6** |

Códigos de salida comunicados: PostgreSQL 0, MySQL 0 y SQL Server 0. En MySQL hubo reintentos iniciales de disponibilidad del contenedor; Testcontainers consiguió iniciar la base de datos, aplicar las migraciones y completar ambas pruebas correctamente.

## Commits y GitHub Actions

### Commit `ef647ff107b06da2e488a7aa291438266bfd2d45`

Cambio de producción: rechazo de cantidades de línea no positivas o fraccionarias en la creación de ProdInvoice.

| Action | Ejecución | Resultado |
|---|---:|---|
| CI | #796 | RED |
| Code Coverage | #637 | RED |
| Reference Client | #749 | GREEN |

### Commit `0db14ad6a86435ef8981dd8843ae769682eb21b4`

Cambio del test positivo: cantidad `10.250m` sustituida por `10m` en el payload y en sus dos aserciones.

| Action | Ejecución | Resultado |
|---|---:|---|
| CI | #797 | GREEN |
| Code Coverage | #637 | GREEN |
| Reference Client | #750 | GREEN |

## Límites de esta evidencia

**I18-018 permanece PENDIENTE y no debe contabilizarse como CUBIERTO.** La evidencia anterior acredita únicamente el rechazo de una cantidad fraccionaria y la persistencia de una creación válida con cantidad entera.

No se consideran demostradas por estas dos pruebas las siguientes reglas o escenarios, que requieren pruebas específicas:

- Cantidad cero o negativa.
- Ausencia de líneas.
- `LineNumber` no positivo y unicidad de `LineNumber` dentro del documento.
- `UnitPrice` no positivo y precisión decimal / límites de `decimal(18,2)`.
- Existencia, pertenencia al tenant y estado de borrado lógico del Product.
- Integridad de snapshots ante cambios posteriores del Product.
- Rollback atómico ante fallos de creación.

No se modifica el estado de otros casos de la matriz ni el contador agregado de cobertura de Issue #18 con esta evidencia.
