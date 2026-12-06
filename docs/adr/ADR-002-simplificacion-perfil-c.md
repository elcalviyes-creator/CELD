# ADR-002: Simplificar el Perfil C donde las abstracciones no aportaban

**Estado:** Aceptada · **Fecha:** implementado antes del Día 6; registrado el 2026-12-06

## Contexto
La guía de la semana 1 proponía para el Perfil C controladores, servicios con interfaces (`ICatalogService`, `IReservationService`, `ILendingService`), una `ReservationTransitionPolicy` separada y repositorios genéricos con Unit of Work. Su riesgo declarado: *abstracciones redundantes alrededor de EF Core*.

## Decisión
- **Se mantienen** las capas Domain / Application / Infrastructure / Api, los contratos de repositorio en el dominio y `IUnitOfWork`: son los que permiten probar la aplicación sin la API y aislar EF Core.
- **Se simplifica:**
  - Minimal API en `Program.cs` en lugar de controladores (el SRS no los exige).
  - Servicios concretos sin interfaz propia: ninguna prueba ni consumidor necesitaba sustituirlos.
  - `LendingService` fusionado en `ReservationService`: entrega y devolución operan sobre la misma entidad y el mismo Unit of Work.
  - La política de transición es el método `Reservation.Move` del dominio, que valida y crea el `HistoryEvent` en el mismo paso.
- Los repositorios exponen operaciones con significado (`HasActiveForItemAsync`, `ListPagedAsync`) en vez de un `IQueryable` genérico.

## Consecuencias
- (+) Menos archivos por cambio; la regla de transición no puede separarse de su historial.
- (+) `LayerContractTests` siguen garantizando la dirección de las dependencias.
- (−) Una operación nueva de consulta exige tocar interfaz e implementación del repositorio (ver la paginación, ADR-003).
- (−) La garantía de "una reserva activa" vive en la base (índice filtrado), no solo en el código: hay que probarla con un motor real.
