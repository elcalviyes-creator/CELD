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
| 1 | Abrir `/api/version` | `sha` igual al último commit de `main` en GitHub | `6070dcac92da56241fe42efaf5abaa651ba45f08`, entorno Production; igual a `main`. La pantalla de la app muestra "Versión 6070dca" | ✔ |
| 2 | Abrir `/health` | `{"status":"ok"}` | `{"status":"ok"}` | ✔ |
| 3 | Sin iniciar sesión, buscar "laptop" y abrir un detalle | Lista filtrada; detalle con descripción y disponibilidad | Funcionó como se esperaba | ✔ |
| 4 | Iniciar sesión con una contraseña incorrecta | "Credenciales inválidas.", sin entrar (el login ya envía el token antiforgery) | "Credenciales inválidas.", no entró; sin error de token | ✔ |
| 5 | Entrar como `alice`, **Solicitar** un equipo disponible (anotar su código) | Aviso de éxito; el equipo pasa a "No disponible" | "Solicitud registrada: Adaptador USB-C a HDMI (HDM-002)"; reserva #72; HDM-002 "No disponible" | ✔ |
| 6 | En *Mis préstamos*, abrir **Historial** de esa reserva | 1 evento: Reservado, por Alice, con fecha | 1 evento: Reservado por Alice (Estudiante), 22:08 | ✔ |
| 7 | Salir; entrar como `bob` y buscar el mismo equipo | Aparece "No disponible", sin botón Solicitar | HDM-002 "No disponible", sin botón Solicitar | ✔ |
| 8 | Salir; entrar como `sam`, *Préstamos*: **Registrar entrega** y luego **Registrar devolución** | Prestado → Devuelto | #72 pasó a Prestado y luego a Devuelto | ✔ |
| 9 | Abrir el historial | 3 eventos en orden: Reservado, Prestado, Devuelto | Reservado (Alice, 22:08), Prestado (Sam, 22:11), Devuelto (Sam, 22:11) | ✔ |
| 10 | DevTools → Application → Cookies | `celd.auth` y `celd.csrf` con HttpOnly, Secure y SameSite=Strict | Ambas con HttpOnly ✔, Secure ✔, SameSite Strict (Opera GX) | ✔ |
| 11 | **Persistencia y sesión:** en Render, *Manual Deploy → Restart service*; recargar sin volver a entrar | Sigue con la sesión de `sam`; la reserva sigue Devuelto | Render registró reinicios a las 22:20 y 22:22; tras recargar seguía como "Sam (Personal)" y #72 seguía Devuelto con sus 3 eventos | ✔ |

**Ejecutado por:** Elian · **Fecha y hora:** 2026-12-06, 22:05–22:24 (UTC−4) · **SHA verificado:** `6070dcac92da56241fe42efaf5abaa651ba45f08` · **Testigo:** __________

Corrida anterior (2026-12-06, 19:50–20:03, SHA `0799575`): los pasos 1–9 y 11 pasaron; ahí se encontró RF-28 (botón Solicitar cortado, corregido).

## C. Usabilidad (AC-11 / NFR-USAB-001) — manual

| # | Comprobación | Observado | ✔/✘ |
|---|---|---|---|
| 1 | Con solo el teclado (Tab, Enter, Esc): iniciar sesión, buscar, abrir un detalle, solicitar y cerrar el diálogo | Con Tab, Enter y Esc se buscó "laptop", se abrió **Detalles** y se cerró el diálogo con Esc | ✔ |
| 2 | Cada estado se lee como texto (Disponible, Reservado, etc.), no solo por color | Tarjetas con "Disponible"/"No disponible" escrito; historial con "Reservado", "Prestado", "Devuelto" | ✔ |
| 3 | Con la red desconectada, la búsqueda muestra un error con botón **Reintentar** (no resultados inventados) | DevTools → Network → Offline: error con **Reintentar**; al volver la red, Reintentar cargó los resultados | ✔ |
| 4 | Una búsqueda sin resultados muestra el estado vacío | Búsqueda "zzzz": mensaje de que no hay resultados | ✔ |
| 5 | Mientras carga, el catálogo muestra el esqueleto o el texto "Cargando…" | Con la red limitada a "3G" en DevTools se vio el estado de carga | ✔ |
| 6 | En un teléfono (o ventana angosta) la navegación pasa a la barra inferior y todo es usable | En un iPhone real (Safari, red 5G): barra inferior con "Catálogo", buscador y filtro a todo el ancho, tarjetas en 2 columnas sin cortes | ✔ |

**Ejecutado por:** Elian · **Fecha:** 2026-12-06, 22:28–22:35 (UTC−4) · **SHA:** `6070dca` · Navegadores: Opera GX (escritorio) y Safari (iPhone)

## D. Falla deliberada del CI (AC-14)

Ya ejecutado en el PR #2: un commit introdujo a propósito un defecto en una regla obligatoria, el CI falló y el commit siguiente lo corrigió. Los enlaces a las tres corridas (verde → roja → verde) están en [RELEASE-NOTES.md](../RELEASE-NOTES.md#evidencia-de-ci-ac-14).
