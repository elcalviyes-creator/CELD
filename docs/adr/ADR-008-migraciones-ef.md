# ADR-008: Migraciones de EF Core y adopción de la base existente

**Estado:** Aceptado  
**Fecha:** 2026-12-06  
**Hallazgo:** RF-23

## Contexto
El esquema se creaba con `EnsureCreated`, que no modifica una base existente: cuando se agregó `RevokedSessions` hubo que crearla con SQL a mano. La base de Render ya tiene datos de la demostración y fue creada así, sin la tabla `__EFMigrationsHistory`.

## Decisión
- Dos migraciones generadas con `dotnet ef` 8.0.11: `Inicial` (el esquema que ya existía, incluida `RevokedSessions`) y `ProteccionDeClaves` (tabla `DataProtectionKeys`, ADR-007).
- Al arrancar, `PrepareSchema` revisa si la base tiene la tabla `Items` pero ningún historial de migraciones. En ese caso la **adopta**: se asegura de que exista `RevokedSessions`, crea `__EFMigrationsHistory` y registra `Inicial` como aplicada. Después siempre llama a `Migrate()`, que aplica solo lo que falte.
- Se compararon el SQL de `Inicial` y el esquema de Render antes de decidir (mismas tablas, índices únicos y el índice filtrado `IX_Reservations_ItemId`).
- La prueba `El_modelo_no_tiene_cambios_sin_migracion` falla si alguien cambia el modelo sin generar la migración.

## Alternativas descartadas
- **Recrear la base de Render:** se perdían los datos y las reservas de la demostración.
- **Seguir con `EnsureCreated` y SQL a mano:** cada tabla nueva requería código especial y no había historial de cambios.

## Consecuencias
- (+) Cambios futuros del esquema sin tocar la base a mano y con historial versionado.
- (+) El despliegue no requiere pasos manuales en Render.
- (−) La adopción supone que una base sin historial tiene exactamente el esquema de `Inicial`. Es cierto para las bases creadas por versiones anteriores de CELD, no para una base ajena.
- (−) Cambiar el modelo ahora exige el SDK de .NET con `dotnet-ef` para generar la migración.
