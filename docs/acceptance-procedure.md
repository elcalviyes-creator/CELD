# Procedimiento de aceptación de punta a punta

Cubre NFR-TEST-002 (Reservar → Entregar → Devolver y un camino negativo), AC-11 (usabilidad) y AC-15 (verificación del despliegue). La parte automatizada corre en el CI con Playwright (`client/e2e/flujo.spec.ts`). La parte manual debe ejecutarla un miembro del equipo y registrar lo observado: **un guion o un resultado esperado no es evidencia de ejecución** (SRS 7).

## A. Automatizado (cada corrida del CI)

| Prueba | Cubre | Dónde ver el resultado |
|---|---|---|
| `AC-01: un visitante ve y busca el catálogo sin iniciar sesión` | AC-01 | Job "Aceptación en navegador", artefacto `e2e-<sha>` |
| `AC-03/07/08/10: Reservar → Entregar → Devolver con historial` | AC-03, AC-07, AC-08, AC-10 | Mismo job |
| `Camino negativo: contraseña incorrecta y estudiante sin acceso…` | AC-02, NFR-SEC-001 | Mismo job |

## B. Verificación del despliegue (AC-15) — con testigo

**Entorno:** <https://celd-aiok.onrender.com> · **Navegador:** ventana privada · **Credenciales:** las de `Seed__Password`, entregadas aparte (no se escriben aquí).

| # | Paso | Resultado esperado | Observado | ✔/✘ |
|---|---|---|---|---|
| 1 | Abrir `/api/version` | `sha` igual al último commit de `main` en GitHub | `079957515ff6…`, entorno Production; igual a `main` | ✔ |
| 2 | Abrir `/health` | `{"status":"ok"}` | `{"status":"ok"}` | ✔ |
| 3 | Sin iniciar sesión, buscar "laptop" y abrir un detalle | Lista filtrada; detalle con descripción y disponibilidad | Funcionó como se esperaba | ✔ |
| 4 | Iniciar sesión con una contraseña incorrecta | "Credenciales inválidas.", sin entrar | "⚠ Credenciales inválidas.", no entró | ✔ |
| 5 | Entrar como `alice`, **Solicitar** un equipo disponible (anotar su código) | Aviso de éxito; el equipo pasa a "No disponible" | Reserva #70 de BOC-001 creada. Defecto visual: el botón Solicitar se veía cortado en pantallas anchas (RF-28, corregido) | ✔ |
| 6 | En *Mis préstamos*, abrir **Historial** de esa reserva | 1 evento: Reservado, por Alice, con fecha | 1 evento: Reservado por Alice (Estudiante), 6 dic 2026 19:55 | ✔ |
| 7 | Salir; entrar como `bob` y buscar el mismo equipo | Aparece "No disponible", sin botón Solicitar | BOC-001 "No disponible", sin botón Solicitar | ✔ |
| 8 | Salir; entrar como `sam`, *Préstamos*, filtro **Reservado**, **Registrar entrega** | Estado Prestado | #70 pasó a Prestado | ✔ |
| 9 | Filtro **Prestado**, **Registrar devolución** | Estado Devuelto | #70 pasó a Devuelto, sin más acciones disponibles | ✔ |
| 10 | Abrir el historial | 3 eventos en orden: Reservado, Prestado, Devuelto | Reservado (Alice, 19:55), Prestado (Sam, 19:59), Devuelto (Sam, 19:59) | ✔ |
| 11 | **Persistencia:** en Render, *Manual Deploy → Restart service*; volver a entrar como `sam` | La reserva sigue en el historial como Devuelto | Tras reiniciar, #70 sigue Devuelto con sus 3 eventos | ✔ |

**Ejecutado por:** Elian · **Fecha y hora:** 2026-12-06, 19:50–20:03 (hora de Puerto Rico) · **SHA verificado:** `079957515ff6acac554e9436809d552c8bba9e42` · **Testigo:** __________

## C. Usabilidad (AC-11 / NFR-USAB-001) — manual

| # | Comprobación | Observado | ✔/✘ |
|---|---|---|---|
| 1 | Con solo el teclado (Tab, Enter, Esc): iniciar sesión, buscar, abrir un detalle, solicitar y cerrar el diálogo | | |
| 2 | Cada estado se lee como texto (Disponible, Reservado, etc.), no solo por color | | |
| 3 | Con la red desconectada, la búsqueda muestra un error con botón **Reintentar** (no resultados inventados) | | |
| 4 | Una búsqueda sin resultados muestra el estado vacío | | |
| 5 | Mientras carga, el catálogo muestra el esqueleto o el texto "Cargando…" | | |
| 6 | En un teléfono (o ventana angosta) la navegación pasa a la barra inferior y todo es usable | | |

**Ejecutado por:** __________ · **Fecha:** __________ · **SHA:** __________

## D. Falla deliberada del CI (AC-14)

Ya ejecutado en el PR #2: un commit introdujo a propósito un defecto en una regla obligatoria, el CI falló y el commit siguiente lo corrigió. Los enlaces a las tres corridas (verde → roja → verde) están en [RELEASE-NOTES.md](../RELEASE-NOTES.md#evidencia-de-ci-ac-14).
