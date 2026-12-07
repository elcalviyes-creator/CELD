# Matriz de Trazabilidad de Requisitos (RTM)

**SRS:** v1.1.1 · **Release verificado:** `v1.0.0` (el SHA exacto y los enlaces a las corridas del CI están en [RELEASE-NOTES.md](../RELEASE-NOTES.md)) · **Entorno de verificación automática:** GitHub Actions, Ubuntu, .NET 8.0.404, Node 22, PostgreSQL 18.

**Resultados:**
- **Pasa (CI):** prueba automática ejecutada en el CI del release.
- **Pasa (inspección):** comprobado leyendo el código o la configuración; no hay prueba automática.
- **Pendiente (testigo):** requiere la ejecución manual del procedimiento [acceptance-procedure.md](acceptance-procedure.md). **No se cuenta como pasado** hasta que el equipo registre lo observado.

Abreviaturas de pruebas:
- **HTTP** = `tests/Celd.Tests/HttpEndToEndTests.cs` (app real + PostgreSQL)
- **E2E** = `client/e2e/flujo.spec.ts` (navegador, Playwright)
- **Dom** = `ReservationDomainTests`
- **Seg** = `SecurityAndAtomicityTests`
- **PG** = `PostgresIntegrationTests`
- **Pag** = `PaginationTests`
- **Fix** = `ReviewFixTests`

## 1. Reglas de negocio (BR)

| ID | Diseño / componente | Implementación | Verificación | Resultado |
|---|---|---|---|---|
| BR-AUT-001 | La identidad sale solo de la cookie validada | `Program.cs` → `Me(ClaimsPrincipal)`; ningún DTO de entrada lleva usuario ni rol | HTTP `Sin_sesion_las_operaciones_protegidas_responden_401`; inspección de `ReserveBody(int ItemId)` | Pasa (CI) |
| BR-AUT-002 | Propiedad verificada en Application; ajena → 404 | `ReservationService.GetAsync/CancelAsync/ListAsync` | Seg `Un_estudiante_no_ve_ni_cancela_las_reservas_de_otro`, `El_listado_de_un_estudiante_solo_incluye_sus_reservas`; HTTP `GetMyReservation_y_la_vista_de_personal…` | Pasa (CI) |
| BR-AUT-003 | Rol Staff en la API **y** en el servicio | `RequireRole(Staff)` en `/pickup` y `/return`; `RequireStaff` en `ReservationService` | Seg `Un_estudiante_no_puede_registrar_una_entrega`; HTTP `Un_estudiante_no_puede_hacer_operaciones_de_personal_403`; E2E camino negativo | Pasa (CI) |
| BR-RES-001 | Solo equipos disponibles (y no en mantenimiento) | `ReserveAsync` + `HasActiveForItemAsync` | `ActiveReservationIntegrationTests`; Fix `RF12_…` | Pasa (CI) |
| BR-RES-002 | Índice único filtrado `ItemId WHERE Status IN (Reserved, CheckedOut)` en la base | `CeldDbContext.OnModelCreating`; `EfUnitOfWork` → 409 | PG `AC04_en_PostgreSQL_solicitudes_simultaneas_solo_una_gana`; `ConcurrencyTests.AC04_…` | Pasa (CI) |
| BR-RES-003 | Transiciones solo en `Reservation.Move` | `Entities.cs` (`Pickup`, `Return`, `Cancel`) | Dom `Transiciones_ilegales_se_rechazan…`, `Return_sin_pickup_es_ilegal`; HTTP flujo completo (retorno repetido → 409) | Pasa (CI) |
| BR-RES-004 | Estado + `HistoryEvent` en un solo `SaveChanges` (una transacción) | `Move` agrega el evento; `EfUnitOfWork.SaveChangesAsync` | Seg `AC10_estado_e_historial_se_guardan_juntos…` | Pasa (CI) |
| BR-RES-005 | Cancelar/devolver libera el equipo; lo pasado no se reactiva | El índice ignora Cancelled/Returned; `Move` exige el estado de origen | PG `En_PostgreSQL_un_equipo_devuelto_se_puede_volver_a_reservar`; E2E (bob vuelve a ver "Solicitar") | Pasa (CI) |
| BR-RES-006 | Una transición rechazada no cambia estado ni historial | `Move` lanza antes de modificar | Dom `Transiciones_ilegales…`; HTTP flujo completo (historial sigue con 3 eventos) | Pasa (CI) |
| BR-RES-007 | El cliente vuelve a consultar al servidor tras cada operación | `Catalog.tsx` / `Reservations.tsx` → `load()` en `finally` | E2E (estado actualizado tras cada acción) | Pasa (CI) |
| BR-RES-008 | No existe endpoint para borrar reservas ni historial; no se borran equipos con historial | `Program.cs` (sin DELETE de reservas); `InventoryService.DeleteAsync` | Inspección | Pasa (inspección) |

## 2. Requisitos funcionales (FR)

| ID | Diseño / componente | Implementación | Verificación | Resultado |
|---|---|---|---|---|
| FR-AUT-001 | Login con cookie; mensaje genérico | `POST /api/auth/login`, `AuthService` | HTTP `Login_incorrecto_da_mensaje_generico…`; E2E camino negativo | Pasa (CI) |
| FR-AUT-002 | Logout revoca la sesión en el servidor | `POST /api/auth/logout`, `SessionRevocationStore`, `OnValidatePrincipal` | HTTP `AC02_una_cookie_de_sesion_cerrada_no_se_puede_reutilizar` | Pasa (CI) |
| FR-AUT-003 | Rol visible y navegación por rol | `App.tsx` (`viewsFor`, `.who`) | E2E (ve "Estudiante"; sin botón Inventario) | Pasa (CI) |
| FR-CAT-001 | Catálogo público con disponibilidad | `GET /api/items`, `Catalog.tsx` | E2E `AC-01…`; HTTP 401 test (catálogo responde 200 sin sesión) | Pasa (CI) |
| FR-CAT-002 | Búsqueda sin mayúsculas + categoría; estado vacío | `ItemRepository.SearchAsync`, `GET /api/categories` | PG `…busqueda_no_distingue_mayusculas…`; E2E (estado vacío) | Pasa (CI) |
| FR-CAT-003 | Detalle y 404 controlado | `GET /api/items/{id}`, `ItemDetailDialog` | HTTP `FR_CAT_003_detalle_del_equipo_y_404_controlado` | Pasa (CI) |
| FR-RES-001 | Reserva del estudiante autenticado, estado Reserved, fecha | `ReserveAsync` | HTTP flujo completo; E2E | Pasa (CI) |
| FR-RES-002 | Mis reservas con estado y fecha | `GET /api/reservations` (filtrado por dueño), `Reservations.tsx` | Seg listado; E2E | Pasa (CI) |
| FR-RES-003 | Cancelar la propia reserva | `CancelAsync` | Dom `Cancelar_desde_Reserved_es_legal`; Seg (no cancela ajenas) | Pasa (CI) |
| FR-RES-004 | Cola del personal con filtro por estado | `ListAsync(status)`, filtro en `Reservations.tsx` | E2E (filtros Reservado/Prestado/Devuelto) | Pasa (CI) |
| FR-RES-005 | Registrar entrega | `PickupAsync` | HTTP flujo; E2E | Pasa (CI) |
| FR-RES-006 | Registrar devolución | `ReturnAsync` | HTTP flujo; E2E | Pasa (CI) |
| FR-RES-007 | Historial cronológico con actor y hora | `GET /api/reservations/{id}`, `ReservationDialog` | HTTP (3 eventos); E2E (orden Reservado, Prestado, Devuelto) | Pasa (CI) |
| FR-ERR-001 | Formato de error único por categoría | Middleware de errores en `Program.cs`; `docs/api.md` | HTTP 400/401/403/404/409/429 | Pasa (CI) |
| FR-ERR-002 | Estados de carga, vacío, éxito y error | `components/States.tsx` | E2E (vacío y éxito); carga y error: procedimiento C | Pasa: vacío y éxito en el CI; carga y error a mano (procedimiento C, pasos 3 y 5) |

## 3. Datos (DR)

| ID | Implementación | Verificación | Resultado |
|---|---|---|---|
| DR-001 | `Item` con Id, `AssetCode` único, nombre, categoría, descripción | Fix `RF13_codigo_de_activo_duplicado…` | Pasa (CI) |
| DR-002 | `User` con Id, nombre, rol y `PasswordHash` (ASP.NET Identity `PasswordHasher`) | Inspección; `SeedPasswordRotationTests` | Pasa (CI) |
| DR-003 | `Reservation` con Id, ItemId, StudentId, Status, CreatedAtUtc | HTTP flujo | Pasa (CI) |
| DR-004 | `HistoryEvent` con ReservationId, Status, ActorId, AtUtc | Seg AC10; HTTP flujo | Pasa (CI) |
| DR-005 | Relaciones en PostgreSQL; persisten al reiniciar | `SeedPasswordRotationTests` (reinicia sobre la misma base); AC-15 paso 11 | Pasa (CI y testigo en producción) |
| DR-006 | Disponibilidad calculada desde el estado persistido (sin columna duplicada) | `WithAvailability` | Pag `Catalogo_calcula_disponibilidad_dentro_de_la_pagina` | Pasa (CI) |

## 4. No funcionales (NFR)

| ID | Implementación | Verificación | Resultado |
|---|---|---|---|
| NFR-SEC-001 | Rol y propiedad en el servidor | Ver BR-AUT-001…003 | Pasa (CI) |
| NFR-SEC-002 | Cookie Secure + HttpOnly + SameSite=Strict; CSRF por Origin + token antiforgery; claves de cifrado en PostgreSQL; sin secretos | HTTP `Una_peticion_desde_otro_sitio…`, `Las_respuestas_llevan_cabeceras…`, `AntiforgeryTests`, `La_sesion_sobrevive_un_reinicio…`; inspección de `Set-Cookie` en Render | Pasa (CI) y en producción (procedimiento B, paso 10) |
| NFR-REL-001 | Índice filtrado en PostgreSQL | PG `AC04_en_PostgreSQL…` | Pasa (CI) |
| NFR-REL-002 | Una transacción por operación; persistencia | Seg AC10; DR-005 | Pasa (CI) |
| NFR-USAB-001 | Botones y etiquetas reales, `<dialog>`, texto en estados | E2E usa teclado para el login; procedimiento C | Pasa (CI y manual, procedimiento C) |
| NFR-PERF-001 | Paginación en la base | `PerformanceTests.AC16_…` (≥50 equipos, ≥100 reservas, < 2 s) | Pasa (CI): p95 ≤ 11 ms en CI (ver RELEASE-NOTES) |
| NFR-TEST-001 | Pruebas de transiciones, autorización e integración con persistencia real | Toda la suite; resultados como artefacto `resultados-pruebas-<sha>` | Pasa (CI) |
| NFR-TEST-002 | Prueba de navegador automatizada + procedimiento manual | E2E; procedimiento B | Pasa (CI) |
| NFR-TRC-001 | Este documento | — | Pasa (inspección) |
| NFR-DOC-001 | README, api.md, architecture.md, ADR-001…008, DESPLIEGUE.md, limitaciones | Seguir el README en una máquina limpia (AC-13) | Pasa (inspección); máquina limpia **Pendiente (testigo)** |
| NFR-CI-001 | `ci.yml`: PR + push a main, versiones fijadas, build de cliente y servidor, pruebas, falla visible | Corridas verde → roja → verde (RELEASE-NOTES) | Pasa (CI) |
| NFR-DEP-001 | Render + PostgreSQL (equivalente aprobado), SHA visible, rollback documentado | `/api/version`, `/health`; procedimiento B | Pasa (testigo, 2026-12-06) |

## 5. Criterios de aceptación (AC)

| AC | Evidencia | Resultado |
|---|---|---|
| AC-01 | E2E `AC-01: un visitante…` | Pasa (CI) |
| AC-02 | E2E camino negativo; HTTP `Login_incorrecto…`, `AC02_una_cookie_de_sesion_cerrada…` | Pasa (CI) |
| AC-03 | E2E flujo (reserva y "No disponible" para otro); HTTP flujo | Pasa (CI) |
| AC-04 | PG `AC04_en_PostgreSQL_solicitudes_simultaneas_solo_una_gana` (6 peticiones simultáneas) | Pasa (CI) |
| AC-05 | Seg `Un_estudiante_no_ve_ni_cancela…`; HTTP `GetMyReservation_y_la_vista_de_personal…` | Pasa (CI) |
| AC-06 | Dom `Cancelar_desde_Reserved_es_legal`; PG reserva tras devolución | Pasa (CI) |
| AC-07 | E2E flujo (entrega); HTTP 403 a estudiante | Pasa (CI) |
| AC-08 | E2E (bob puede volver a reservar); PG | Pasa (CI) |
| AC-09 | Dom transiciones ilegales; HTTP retorno repetido → 409 sin historial nuevo | Pasa (CI) |
| AC-10 | Seg `AC10_…` (fallo forzado no deja nada a medias); E2E historial | Pasa (CI) |
| AC-11 | Procedimiento C ejecutado el 2026-12-06 sobre `6070dca` (escritorio y iPhone) | Pasa (manual) |
| AC-12 | Este RTM + artefactos del CI por SHA | Pasa (CI) |
| AC-13 | El CI construye y prueba desde un checkout limpio en cada corrida; falta un revisor humano siguiendo el README | Parcial: **Pendiente (testigo)** |
| AC-14 | Corridas verde → roja (falla deliberada) → verde en el PR #2 | Pasa (CI) |
| AC-15 | `/api/version` = SHA de `main`; `/health` ok; procedimiento B ejecutado el 2026-12-06 sobre `6070dca` (versión final del código), incluidas cookies Secure y la sesión que sobrevive al reinicio | Pasa (testigo pendiente de nombre) |
| AC-16 | `PerformanceTests.AC16_…`: condiciones y tiempos impresos en el log del CI | Pasa (CI) |

## 6. Extras fuera del SRS (no cuentan como requisitos)

Rol Profesor, Inventario, Resumen y estado de mantenimiento: ver [ADR-005](adr/ADR-005-extras-fuera-de-alcance.md).
