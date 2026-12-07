# Release notes

## v1.0.0 — Entrega final (Día 7)

**Identificación del release:** tag `v1.0.0` en `main`. El SHA exacto del tag aparece en la página del release en GitHub, en `/api/version` del sitio desplegado y en la pantalla de inicio de la aplicación. Esos tres valores deben coincidir.

**Desplegado en:** <https://celd-aiok.onrender.com> (Render: Docker + PostgreSQL 18; destino equivalente aprobado por el instructor).

### Cambios desde el Día 6 (`cbb747b`)

**Cumplimiento del SRS v1.1.1**
- Cliente nuevo en **React 18 + TypeScript** (SRS 2.2), con el mismo diseño ([ADR-006](docs/adr/ADR-006-cliente-react.md)).
- Catálogo público para visitantes (AC-01), detalle del equipo con 404 controlado (FR-CAT-003) y filtro por categoría (FR-CAT-002).
- Historial cronológico de cada reserva (FR-RES-007), fecha de creación (FR-RES-002) y filtro por estado para el personal (FR-RES-004).
- Estados de carga, vacío y error con texto; después de cada operación se vuelve a consultar al servidor (BR-RES-007).

**Endurecimiento adicional** ([ADR-004](docs/adr/ADR-004-endurecimiento-produccion.md))
- Cerrar sesión revoca la sesión en el servidor: una cookie copiada deja de servir (FR-AUT-002, AC-02).
- CSRF: se rechazan con 403 las peticiones que cambian estado desde otro origen.
- Login con el mismo costo para usuarios inexistentes; límite de intentos configurable.
- **Token antiforgery** en toda operación que cambia estado y en el login ([ADR-007](docs/adr/ADR-007-antiforgery.md)).
- Las claves de cifrado de cookies se guardan en PostgreSQL: reiniciar o redesplegar ya no cierra las sesiones.

**Base de datos**
- **Migraciones de EF Core** (`Inicial`, `ProteccionDeClaves`) en lugar de `EnsureCreated`. La base de Render se adopta al arrancar sin perder datos ([ADR-008](docs/adr/ADR-008-migraciones-ef.md)).
- `Cache-Control: no-store` en la API; JSON mal formado responde 400, no 500.
- Contraseña demo sin publicar en ningún documento; rotación cambiando `Seed__Password`.

**Defectos corregidos** (ver [Review Findings Log](docs/review-findings-log.md))
- RF-12: se podía reservar por API un equipo en mantenimiento.
- RF-13: cualquier error de la base se reportaba como "reserva activa".

**Verificación**
- Pruebas HTTP de punta a punta con la app real y PostgreSQL, prueba de rendimiento según NFR-PERF-001 y aceptación en navegador con Playwright.
- CI con 4 jobs y versiones fijadas (.NET 8.0.404, Node 22, PostgreSQL 18).

**Documentación:** README reescrito, [RTM](docs/RTM.md), [arquitectura](docs/architecture.md), [API](docs/api.md), ADR-002 a ADR-006, [registro de IA](docs/ai-interaction-log.md) y [procedimiento de aceptación](docs/acceptance-procedure.md).

### Evidencia de CI (AC-14)

Falla deliberada demostrada en el PR #2:

| Corrida | Commit | Resultado | Qué muestra |
|---|---|---|---|
| [47713233567](https://github.com/elcalviyes-creator/CELD/actions/runs/47713233567) | `99da20e` | ✔ Éxito | Estado sano antes del defecto |
| [47713277809](https://github.com/elcalviyes-creator/CELD/actions/runs/47713277809) | `a48740d` | ✘ **Falla** | Defecto deliberado en `Reservation.Move` (BR-RES-003). Lo detectan `Transiciones_ilegales_se_rechazan_sin_cambiar_estado_ni_historial` y `Return_sin_pickup_es_ilegal` (2 de 46 fallan). Navegador y Docker se omiten: no se despliega |
| [47713326668](https://github.com/elcalviyes-creator/CELD/actions/runs/47713326668) | `1cde60c` | ✔ Éxito | Defecto corregido: 46 de 46 pruebas de .NET y 3 de 3 en navegador |

### Rendimiento medido (AC-16 / NFR-PERF-001)

Corrida 47713326668, GitHub Actions (Ubuntu), PostgreSQL 18, 584 equipos y 217 reservas, 50 peticiones por caso tras 5 de calentamiento:

| Consulta | p50 | p95 | Máximo | Límite |
|---|---|---|---|---|
| Catálogo (página) | 3.0 ms | 4.3 ms | 31.5 ms | 2 000 ms |
| Catálogo (búsqueda + categoría) | 2.8 ms | 3.3 ms | 9.7 ms | 2 000 ms |
| Reservas del personal | 2.8 ms | 3.0 ms | 6.0 ms | 2 000 ms |
| Mis reservas (estudiante) | 3.0 ms | 3.8 ms | 4.3 ms | 2 000 ms |

Medido dentro del proceso (sin red), no en Render.

### Limitaciones conocidas y deuda técnica

- **Plan gratuito de Render:** la base vence a los 30 días de creada y el servicio tarda cerca de un minuto en despertar.
- **Límite de login por IP:** agrupa a usuarios detrás de la misma red.
- **Extras fuera del SRS** (rol Profesor, Inventario, Resumen): ver ADR-005.
- **Verificación con testigo pendiente:** AC-11, AC-13 en una máquina limpia y AC-15 en producción (ver RTM).
- `celd.db` sigue en el historial del primer commit (hashes, no contraseñas en texto plano).

### Recuperación

Ver [DESPLIEGUE.md](DESPLIEGUE.md#5-recuperación-rollback): *Rollback* en Render o `git revert` + push a `main`. Después, confirmar el SHA en `/api/version`.
