# Contrato de la API

Base: mismo origen que el cliente (`/api`). JSON en UTF-8. Autenticación por cookie de sesión `celd.auth` (HttpOnly, `SameSite=Strict`, `Secure` en producción).

## Errores (FR-ERR-001)

Todas las fallas controladas usan la misma forma y nunca incluyen detalles internos:

```json
{ "error": { "code": "conflict", "message": "Transición inválida: Devuelto → Devuelto." } }
```

| HTTP | `code` | Cuándo |
|---|---|---|
| 400 | `validation`, `bad_request` | Datos inválidos o JSON mal formado |
| 401 | `unauthorized` | Sin sesión, sesión terminada o credenciales inválidas (mensaje genérico) |
| 403 | `forbidden`, `forbidden_origin` | Rol insuficiente, o petición que cambia estado desde otro sitio |
| 404 | `not_found` | El recurso no existe **o pertenece a otro estudiante** (no se revela) |
| 409 | `conflict` | Equipo no disponible, segunda reserva activa o transición no legal / obsoleta |
| 429 | `too_many_requests` | Más de 5 intentos de login por minuto por IP |
| 500 | `server_error` | Error inesperado (el detalle solo queda en los logs del servidor) |

## Paginación

Las listas aceptan `page` (desde 1) y `pageSize` (1–50, por defecto 10) y responden:

```json
{ "items": [ ... ], "page": 2, "pageSize": 12, "totalCount": 84, "totalPages": 7 }
```

## Endpoints

| Método y ruta | Quién | Operación (guía semana 1) | Requisitos | Respuesta |
|---|---|---|---|---|
| `GET /api/auth/csrf` | Cualquiera | — | NFR-SEC-002 | `{token}` + cookie `celd.csrf`. Enviar el token en `X-CSRF-TOKEN` en todo POST/PUT/PATCH/DELETE con sesión y en el login; pedir uno nuevo tras login/logout. Sin token válido: `403 {"error":{"code":"csrf"}}` |
| `POST /api/auth/login` `{username, password}` | Cualquiera | O01 SignIn | FR-AUT-001 | `{displayName, role}` + cookie |
| `POST /api/auth/logout` | Con sesión | O02 SignOut | FR-AUT-002 | 204 |
| `GET /api/me` | Con sesión | — | FR-AUT-003 | `{displayName, role}` |
| `GET /api/items?search=&category=&page=&pageSize=` | Público | O03 SearchEquipment | FR-CAT-001/002 | Página de `{id, assetCode, name, category, available}` |
| `GET /api/items/{id}` | Público | O04 GetEquipmentDetails | FR-CAT-003 | `{…, description, available}` o 404 |
| `GET /api/categories` | Público | — | FR-CAT-002 | `["Accesorio", "Audio", …]` |
| `POST /api/reservations` `{itemId}` | Estudiante / Profesor | O05 ReserveEquipment | FR-RES-001, BR-RES-001/002 | 201 `{id, status}` · 404 · 409 |
| `GET /api/reservations?status=&page=&pageSize=` | Estudiante: solo las suyas · Personal: todas | O06 / O09 | FR-RES-002/004 | Página de `{id, item, assetCode, student, status, createdAtUtc}` |
| `GET /api/reservations/{id}` | Dueño o Personal | O07 / O10 | FR-RES-007, BR-AUT-002 | `{…, history: [{status, atUtc, actor}]}` · 404 si es ajena |
| `POST /api/reservations/{id}/cancel` | Estudiante dueño | O08 CancelReservation | FR-RES-003 | 200 · 404 · 409 |
| `POST /api/reservations/{id}/pickup` | Personal | O11 RecordPickup | FR-RES-005, BR-AUT-003 | 200 · 403 · 409 |
| `POST /api/reservations/{id}/return` | Personal | O12 RecordReturn | FR-RES-006 | 200 · 403 · 409 |
| `GET/POST/PUT/DELETE /api/inventory…` | Personal | Extra (ADR-005) | — | Administración de equipos |
| `GET /api/dashboard` | Personal | Extra (ADR-005) | — | Conteos del resumen |
| `GET /health` | Público | Operación | NFR-DEP-001 | `{status:"ok"}` si hay conexión a la base |
| `GET /api/version` | Público | Operación | NFR-DEP-001 | `{sha, entorno}` |

`status` puede ser `Reserved`, `CheckedOut`, `Returned` o `Cancelled`. Las fechas van en UTC (ISO 8601).

La identidad y el rol **siempre** salen de la cookie validada por el servidor; el cuerpo de la petición nunca los incluye (BR-AUT-001).
