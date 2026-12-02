# ADR-001: PostgreSQL como base de datos en todos los entornos

**Estado:** Aceptada  
**Fecha:** 2026-12-02

## Contexto
La primera versión usaba SQLite en un archivo local. Para desplegar, el contenedor de Render no tiene disco persistente en el plan gratuito: un archivo SQLite se perdería en cada reinicio o despliegue, y no se puede compartir entre instancias. La guía del curso además pide pruebas de integración con una base relacional y evidencia de persistencia en el despliegue (AC-15).

## Decisión
- Usar **PostgreSQL** (proveedor `Npgsql.EntityFrameworkCore.PostgreSQL`) en desarrollo y producción.
- La cadena de conexión llega por `ConnectionStrings__Default` o `DATABASE_URL`; nunca está en el código.
- Mantener la regla "una reserva activa por equipo" como **índice único filtrado** en la base. Se verificó en PostgreSQL 16 que el filtro `"Status" IN (0, 1)` rechaza la segunda reserva activa y que, con 6 inserciones simultáneas, solo una tiene éxito.
- La búsqueda usa `ToLower().Contains(...)` porque `LIKE` en PostgreSQL distingue mayúsculas.
- Las pruebas rápidas siguen en SQLite en memoria; las críticas (AC-04, búsqueda, reserva tras devolución) también corren contra PostgreSQL real en el CI.

## Consecuencias
- (+) Los datos sobreviven reinicios y despliegues.
- (+) La concurrencia se prueba contra el mismo motor que producción.
- (−) Para correr la app en local hace falta un PostgreSQL (Docker, instalación o la base de Render).
- (−) Dos motores en las pruebas: una diferencia entre SQLite y PostgreSQL podría pasar desapercibida en las pruebas que solo corren en SQLite. Se mitiga con la clase `PostgresIntegrationTests`.
- Gracias al Perfil C, el cambio quedó contenido en Infrastructure (proveedor y cadena de conexión) y Api (configuración); Domain y Application no cambiaron.
