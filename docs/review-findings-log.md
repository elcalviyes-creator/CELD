# Review Findings Log

Registro de hallazgos de las revisiones, qué se decidió y cómo se verificó. Estados: **Corregido** (con evidencia), **Diferido** (deuda técnica registrada), **Rechazado** (con justificación), **Aceptado** (riesgo asumido).

**Fuentes:**
- **D6-Clase:** discusión del Día 6 con el profesor y los otros grupos.
- **Rev-Equipo:** revisión del equipo asistida por IA contra el SRS v1.1.1, el código y el despliegue.
- **CI:** falla detectada por una prueba automática.

## Hallazgos de la discusión del Día 6 en clase

> **Pendiente de completar por el equipo:** anotar aquí lo que el profesor y los compañeros señalaron en la discusión del Día 6, con la decisión tomada para cada punto. No se inventa contenido que no fue dicho.

| ID | Hallazgo | Fuente | Severidad | Decisión | Evidencia |
|---|---|---|---|---|---|
| D6-01 | _[completar]_ | D6-Clase | | | |

## Hallazgos de las revisiones internas

| ID | Hallazgo | Fuente | Severidad | Decisión | Evidencia de cierre |
|---|---|---|---|---|---|
| RF-01 | La cookie de sesión usaba `SameAsRequest` también en producción | Rev-Equipo (Día 6) | Alta | Corregido: `Secure=Always` fuera de Development + HSTS | ADR-004; cabeceras del sitio desplegado |
| RF-02 | Sin límite de intentos de login (fuerza bruta) | Rev-Equipo (Día 6) | Media | Corregido: 5 por minuto e IP → 429 | `RateLimitTests` |
| RF-03 | SQLite en un archivo se perdería en cada despliegue de Render | Rev-Equipo (Día 6) | Alta | Corregido: PostgreSQL | ADR-001; persistencia en Render |
| RF-04 | En PostgreSQL, `LIKE` distingue mayúsculas: buscar "laptop" no encontraba "Laptop" (FR-CAT-002) | Rev-Equipo, probado en PostgreSQL 16 real | Media | Corregido: `ToLower().Contains()` | `En_PostgreSQL_la_busqueda_no_distingue_mayusculas_y_pagina` |
| RF-05 | `bin/`, `obj/` y `celd.db` estaban versionados | Rev-Equipo (Día 6) | Baja | Corregido: `.gitignore`. `celd.db` sigue en el historial del primer commit (contiene hashes, no contraseñas en texto plano) | PR #1 |
| RF-06 | Una contraseña de ejemplo de las cuentas demo estaba publicada en README, DESPLIEGUE.md y docker-compose (SRS 2.3, DoD 9) | Rev-Equipo (Día 7) | Alta | Corregido: se quitó; docker-compose la lee de `.env`. Producción usa otra contraseña (confirmado por el equipo). Se agregó rotación: cambiar `Seed__Password` y reiniciar | `SeedPasswordRotationTests`; búsqueda sin resultados en el repo |
| RF-07 | El cliente no era React + TypeScript (SRS 2.2) | Rev-Equipo (Día 7) | Alta | Corregido: migración a React 18 + TS | ADR-006; job "Cliente React" del CI |
| RF-08 | Un visitante no podía ver el catálogo sin iniciar sesión (AC-01) | Rev-Equipo (Día 7) | Alta | Corregido | Playwright `AC-01: un visitante…` |
| RF-09 | Faltaban en la interfaz: detalle del equipo, filtro por categoría, historial, fecha de creación y filtro por estado (FR-CAT-002/003, FR-RES-002/004/007) | Rev-Equipo (Día 7) | Alta | Corregido | Playwright (historial con 3 eventos); `docs/api.md` |
| RF-10 | En Development, un JSON mal formado respondía 500 en lugar de 400 | Rev-Equipo (Día 7) | Baja | Corregido | `JSON_mal_formado_responde_400_y_no_500` |
| RF-11 | El límite de login era una constante: imposible de probar sin que las pruebas se bloquearan entre sí | Rev-Equipo (Día 7) | Baja | Corregido: configurable (`Security:LoginPermitLimit`) | `RateLimitTests` |
| RF-12 | Un equipo en mantenimiento aparecía "No disponible" pero la API permitía reservarlo | Rev-Equipo (Día 7) | Media | Corregido: el servidor lo rechaza con 409 | `RF12_no_se_puede_reservar_un_equipo_en_mantenimiento` |
| RF-13 | Cualquier error al guardar se reportaba como "El equipo ya tiene una reserva activa", ocultando fallas reales | Rev-Equipo (Día 7) | Media | Corregido: solo las violaciones de unicidad conocidas son 409; lo demás → 500 genérico con log | `RF13_…` (2 pruebas) |
| RF-14 | Un usuario inexistente se rechazaba más rápido (sin calcular hash): permitía adivinar usuarios por tiempo | Rev-Equipo (Día 7) | Baja | Corregido: hash de relleno | `Login_incorrecto_da_mensaje_generico…` |
| RF-15 | La única protección CSRF era `SameSite=Strict` | Rev-Equipo (Día 7) | Media | Corregido: rechazo por `Origin` de otro sitio (defensa en profundidad) | `Una_peticion_desde_otro_sitio_se_rechaza_403` |
| RF-16 | Al cerrar sesión, una cookie copiada seguía siendo válida hasta vencer (FR-AUT-002, AC-02) | Rev-Equipo (Día 7) | Alta | Corregido: revocación de sesión en la base | `AC02_una_cookie_de_sesion_cerrada_no_se_puede_reutilizar` |
| RF-17 | Respuestas de la API con datos personales podían guardarse en caché | Rev-Equipo (Día 7) | Baja | Corregido: `Cache-Control: no-store` | `Las_respuestas_llevan_cabeceras…` |
| RF-18 | No había prueba en navegador del flujo completo (NFR-TEST-002) | Rev-Equipo (Día 7) | Media | Corregido: Playwright en el CI | job "Aceptación en navegador" |
| RF-19 | El rendimiento no se medía en las condiciones de NFR-PERF-001 | Rev-Equipo (Día 7) | Media | Corregido: prueba con ≥50 equipos y ≥100 reservas, límite de 2 s | `AC16_catalogo_y_reservas…` |
| RF-20 | El CI probaba con PostgreSQL 16 y Render creó PostgreSQL 18 | Rev-Equipo (Día 7) | Baja | Corregido: CI y docker-compose en PostgreSQL 18 | `ci.yml` |
| RF-21 | Las pruebas HTTP no existían: solo se probaban los servicios | Rev-Equipo (Día 7) | Media | Corregido: `HttpEndToEndTests` con la app real | CI |
| RF-22 | La protección CSRF no usaba el token antiforgery de ASP.NET Core (antes diferido) | Rev-Equipo (Día 7) + revisión de otra versión del proyecto | Media | Corregido: token en `X-CSRF-TOKEN` para toda operación que cambia estado y para el login ([ADR-007](adr/ADR-007-antiforgery.md)) | `AntiforgeryTests` (4 pruebas) |
| RF-23 | Esquema con `EnsureCreated` en lugar de migraciones (antes diferido como deuda técnica) | Rev-Equipo (Día 7) | Media | Corregido: migraciones `Inicial` y `ProteccionDeClaves`; la base de Render se adopta sin perder datos ([ADR-008](adr/ADR-008-migraciones-ef.md)) | `MigrationTests` (3 pruebas) |
| RF-29 | Las claves de cifrado de cookies vivían dentro del contenedor: cada reinicio de Render cerraba todas las sesiones | Rev-Equipo (al implementar RF-22) | Media | Corregido: claves de Data Protection guardadas en PostgreSQL | `La_sesion_sobrevive_un_reinicio_de_la_aplicacion` |
| RF-28 | En pantallas anchas (5 columnas) el botón **Solicitar** de las tarjetas se veía cortado | Prueba AC-15 con testigo (2026-12-06) | Baja | Corregido: los botones bajan a otra línea si no caben | Revisión visual en 390, 1100, 1366 y 2400 px sin botones cortados |

## Recomendaciones diferidas o rechazadas

| ID | Recomendación | Decisión | Justificación |
|---|---|---|---|
| RF-24 | Bloquear la cuenta tras N intentos fallidos | Rechazado | Permite que un atacante bloquee cuentas ajenas; se limita por IP |
| RF-25 | Quitar el rol Profesor y la pantalla de Inventario (fuera de alcance del SRS) | Rechazado | Decisión del equipo: se mantienen como extras que no alteran reglas obligatorias (ADR-005) |
| RF-26 | Plan gratuito de Render: la base vence a los 30 días y el servicio se duerme | Aceptado | Destino aprobado por el instructor; se documenta y se "despierta" el servicio antes de presentar |
| RF-27 | El límite de login por IP agrupa a usuarios detrás del mismo NAT | Aceptado | Bajo volumen de usuarios; el límite es configurable |
