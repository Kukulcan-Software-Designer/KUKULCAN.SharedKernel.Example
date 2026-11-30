# I18-018 — Evidencia de ejecución (30-11-2026)

## Estado

**I18-018 — CUBIERTO.** La validación intrínseca de las líneas de `ProdInvoice` está acreditada con 10/10 invocaciones GREEN en PostgreSQL, MySQL y SQL Server. La creación válida sigue funcionando y persiste el agregado completo.

## Reglas verificadas

1. **Al menos una línea obligatoria:** tanto `Lines: []` como la ausencia de la propiedad `Lines` se rechazan.
2. **LineNumber positivo:** los valores 0 y -1 se rechazan.
3. **Quantity positiva y entera:** los valores 0, -1 y 10.250m se rechazan.
4. **UnitPrice positivo:** los valores 0 y -1 se rechazan.

Todos los rechazos devuelven HTTP 400 `application/problem+json`, con un error asociado al campo validado, y las pruebas verifican que no se persista ni la cabecera ni ninguna línea. El escenario positivo devuelve HTTP 201 y comprueba la persistencia del agregado completo.

## Tests de integración

Archivo: `Tests/KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests/ProdInvoiceEndpointIntegrationTests.cs`.

| Método | Invocaciones | Resultado esperado |
|---|---:|---|
| `PostProdInvoice_WithFractionalQuantity_ReturnsBadRequestAndDoesNotPersistProdInvoiceOrLines` | 1 | 400; sin persistencia |
| `PostProdInvoice_WithNonPositiveLineValues_ReturnsBadRequestAndDoesNotPersistProdInvoiceOrLines` | 6 | 400; sin persistencia |
| `PostProdInvoice_WithEmptyLines_ReturnsBadRequestAndDoesNotPersistProdInvoiceOrLines` | 1 | 400; sin persistencia |
| `PostProdInvoice_WithoutLines_ReturnsBadRequestAndDoesNotPersistProdInvoiceOrLines` | 1 | 400; sin persistencia |
| `PostProdInvoice_WithValidHeaderAndLines_CreatesProdInvoiceAndPersistsCompleteAggregate` | 1 | 201; agregado persistido |
| **Total por proveedor** | **10** | **10/10 GREEN** |

### Evidencia CI por proveedor

Commit de código final: `d51aa2612045236697196eebb719b67e586eaf0d`.

| Proveedor | Job CI #804 | Job Coverage #644 | Resultado I18-018 |
|---|---|---|---|
| PostgreSQL | [142087059858](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413779/job/142087059858) | [142087059413](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413765/job/142087059413) | 10/10 GREEN |
| MySQL | [142087060010](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413779/job/142087060010) | [142087058681](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413765/job/142087058681) | 10/10 GREEN |
| SQL Server | [142087059218](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413779/job/142087059218) | [142087059450](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413765/job/142087059450) | 10/10 GREEN |

Workflows completos:
- [CI #804 — GREEN](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413779)
- [Code Coverage #644 — GREEN](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413765)
- [Reference Client #757 — GREEN](https://github.com/Kukulcan-Software-Designer/KUKULCAN.SharedKernel.Example/actions/runs/46486413807)

Reference Client verificó correctamente Web API, Razor/Blazor, React y Angular.

## Historial TDD relevante

- `d193ba1a1840aba488a2cf5e311a72ba3c4deab7`: pruebas de validación añadidas; el primer resultado RED confirmó seis fallos funcionales en los tres proveedores.
- `3192f5bb379c41c14a42f3516c54cd52eab60e7a`, `2d09854886e0e1d6fc417787f935f907ee2a2fc1`, `7ad14cfef573e4c02b68e51938c4e86e3ae2b35a` y `d51aa2612045236697196eebb719b67e586eaf0d`: aplicación y ajuste incremental de la validación y de la colección de entrada no nula hasta obtener build y workflows GREEN.
- El test positivo existente conserva el dato válido `Quantity = 10m`; no se ha debilitado ni eliminado.

## Límites de esta cobertura

I18-018 acredita únicamente las reglas intrínsecas de línea indicadas arriba. No acredita ni absorbe otros casos de la matriz: referencias Provider/Product inexistentes o de otro tenant, soft delete, precisión y límites de `decimal(18,2)`, unicidad de `LineNumber`, líneas repetidas, fecha, snapshots ni rollback. Esos escenarios permanecen asignados a sus respectivos casos (incluidos I18-019, I18-020, I18-024 a I18-037) y mantienen su propio estado.

No se han creado PR ni realizado merge.
