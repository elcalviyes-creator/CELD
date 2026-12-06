# ADR-003: Paginación en el servidor

**Estado:** Aceptada · **Fecha:** 2026-12-01

## Contexto
El catálogo, la cola de préstamos y el inventario devolvían todas las filas y el inventario calculaba la disponibilidad con una consulta por equipo (N+1). NFR-PERF-001 pide respuestas en menos de 2 s con al menos 50 equipos y 100 reservas.

## Decisión
- `page` (desde 1) y `pageSize` (1–50, por defecto 10), normalizados en `Paging.Normalize` (Application).
- El repositorio hace `COUNT` y `OFFSET/LIMIT` en la base, con orden estable (`ThenBy(Id)`) para no repetir ni omitir filas entre páginas.
- La disponibilidad se calcula dentro de la misma consulta (subconsulta `EXISTS`).
- Respuesta: `{ items, page, pageSize, totalCount, totalPages }`.

## Consecuencias
- (+) Medido en CI: p95 ≤ 11 ms con 584 equipos y 217 reservas (`PerformanceTests`).
- (−) Cambio de contrato: los endpoints de listas ya no devuelven un arreglo plano.
- (−) Recorrió las cuatro capas, que es el costo típico del Perfil C.
