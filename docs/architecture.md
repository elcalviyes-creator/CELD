# Arquitectura de CELD

## 1. Punto de partida: Perfil C (guía de la semana 1)

El perfil asignado fue **C — capas con abstracciones**: controladores → servicios con interfaces → repositorios genéricos + Unit of Work → EF Core. Riesgo a investigar según la guía: *abstracciones redundantes alrededor de EF Core*.

```mermaid
flowchart TB
  subgraph Original["Perfil C original (propuesta de la guía)"]
    direction TB
    C1[Controllers<br/>Auth · Equipment · Reservations · Lending] --> S1[Services + interfaces<br/>ICatalogService · IReservationService · ILendingService]
    S1 --> P1[ReservationTransitionPolicy]
    S1 --> R1[IRepository genérico<br/>IReservationRepository · IUnitOfWork]
    R1 --> E1[EfRepository · EfUnitOfWork]
    E1 --> D1[(Base relacional<br/>sin definir)]
    UI1[Cliente React<br/>pendiente]
  end
```

## 2. Arquitectura final (release v1.0.0)

```mermaid
flowchart TB
  subgraph Cliente["client/ — React 18 + TypeScript"]
    V[Vistas: Catálogo · Mis préstamos / Cola · Inventario · Resumen] --> A[api.ts: fetch tipado + ApiError]
  end
  A -- "JSON + cookie celd.auth (mismo origen)" --> M
  subgraph Api["Celd.Api — composición y transporte"]
    M[Middleware: cabeceras · CSRF por Origin · errores → JSON · rate limit login] --> EP[Minimal API endpoints]
  end
  EP --> AP
  subgraph App["Celd.Application — casos de uso"]
    AP[CatalogService · ReservationService · InventoryService · AuthService<br/>rol + propiedad + paginación]
  end
  AP --> DO
  AP --> IR
  subgraph Dom["Celd.Domain — sin dependencias"]
    DO[Reservation.Move: transiciones legales + HistoryEvent<br/>BR-RES-003/004/006]
    IR[IItemRepository · IReservationRepository · IUnitOfWork]
  end
  subgraph Inf["Celd.Infrastructure — EF Core"]
    RP[ItemRepository · ReservationRepository] --> CTX[CeldDbContext]
    UOW[EfUnitOfWork: un SaveChanges = una transacción<br/>traduce violación de índice → ConflictException] --> CTX
  end
  IR -. implementado por .-> RP
  IR -. implementado por .-> UOW
  CTX --> PG[(PostgreSQL 16/18<br/>índice único filtrado<br/>ItemId WHERE Status IN Reserved, CheckedOut)]
```

### Qué cambió y por qué

| Cambio | Motivo | Registro |
|---|---|---|
| Base de datos: PostgreSQL en todos los entornos | Persistencia real en el despliegue; concurrencia probada con el mismo motor | ADR-001 |
| Controladores → Minimal API en un solo `Program.cs` | El SRS no exige controladores; menos código de transporte | ADR-002 |
| `ReservationTransitionPolicy` separado → método `Reservation.Move` en el dominio | La regla vive junto al estado que protege y crea su `HistoryEvent` en el mismo paso | ADR-002 |
| `LendingService` fusionado en `ReservationService` | Comparten la misma entidad y Unit of Work; separarlos duplicaba código | ADR-002 |
| Paginación en el repositorio (COUNT + OFFSET/LIMIT) | Las listas crecen; filtrar en memoria no escala (NFR-PERF-001) | ADR-003 |
| Endurecimiento en el pipeline de la API | NFR-SEC-002 en el entorno desplegado | ADR-004 |
| Cliente React + TypeScript servido por la API | SRS 2.2; mismo origen evita CORS y simplifica la cookie | ADR-006 |
| Inventario, resumen y rol Profesor | Extras fuera del alcance, aislados del flujo del SRS | ADR-005 |
| Token antiforgery + claves de cifrado en PostgreSQL | Tercera capa contra CSRF; las sesiones sobreviven reinicios | ADR-007 |
| Migraciones de EF Core con adopción de la base existente | Cambios de esquema versionados sin perder los datos de Render | ADR-008 |

### Separación de responsabilidades

- **Transporte (Api):** convierte HTTP ↔ llamadas a servicios. No contiene reglas de negocio. Ejemplo: el endpoint de entrega solo hace `s.PickupAsync(Me(u), id)`.
- **Decisiones (Application):** quién puede hacer qué (rol y propiedad) y en qué orden. Vuelve a validar el rol aunque la API ya lo filtre (defensa en profundidad).
- **Reglas del estado (Domain):** `Reservation.Move(from, to, actor, now)` rechaza cualquier transición no legal sin cambiar el estado ni el historial.
- **Persistencia y concurrencia (Infrastructure + base):** el índice único filtrado garantiza BR-RES-002 aunque dos peticiones lleguen a la vez; `EfUnitOfWork` guarda estado + historial en una sola transacción y traduce la violación del índice en un 409 controlado.

Las dependencias solo apuntan hacia adentro; lo verifican `LayerContractTests` (Domain no depende de nada, Application solo de Domain).

## 3. Ciclo de vida de una petición: Reservar (UC-002)

```mermaid
sequenceDiagram
  autonumber
  actor E as Estudiante
  participant UI as React (Catalog.tsx)
  participant MW as Celd.Api middleware
  participant EP as POST /api/reservations
  participant S as ReservationService
  participant D as Reservation (dominio)
  participant U as EfUnitOfWork
  participant DB as PostgreSQL
  E->>UI: Clic en "Solicitar"
  UI->>MW: POST /api/reservations {itemId} + cookie
  MW->>MW: Origin = host · cookie válida · rol Student/Faculty
  MW->>EP: petición autenticada
  EP->>S: ReserveAsync(actor de la cookie, itemId)
  S->>DB: ¿existe el equipo? ¿tiene reserva activa?
  alt no existe
    S-->>UI: 404 not_found
  else ya reservado
    S-->>UI: 409 conflict
  else disponible
    S->>D: Reservation.Create(...) + HistoryEvent "Reserved"
    S->>U: SaveChangesAsync()
    U->>DB: BEGIN · INSERT reserva · INSERT historial · COMMIT
    alt otra petición ganó la carrera (índice único)
      DB-->>U: unique_violation
      U-->>UI: 409 conflict (nada queda guardado)
    else éxito
      DB-->>U: OK
      EP-->>UI: 201 {id, status: "Reserved"}
    end
  end
  UI->>EP: GET /api/items (revalidar estado autoritativo)
  UI-->>E: "Solicitud registrada" + equipo "No disponible"
```

## 4. Cómo se agrega un cambio típico (mantenimiento)

Ejemplo: **agregar una fecha de vencimiento a la reserva**.
1. `Celd.Domain/Entities.cs`: propiedad `DueAtUtc` y su regla.
2. `Celd.Infrastructure`: configuración del modelo y una migración (`dotnet ef migrations add Vencimiento`).
3. `Celd.Application/Contracts.cs` y `Services.cs`: exponer el dato en `ReservationDto` y validarlo.
4. `client/src/types.ts` y la vista `Reservations.tsx`: mostrar la columna.
5. Pruebas: dominio (regla), HTTP (contrato) y, si cambia el flujo, Playwright.
El cambio de paginación ya siguió exactamente este camino (ver ADR-003).
