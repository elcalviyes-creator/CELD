# Cómo correr las pruebas de CELD

## Resumen

| Capa | Dónde | Qué cubre | Motor |
|---|---|---|---|
| Dominio | `ReservationDomainTests` | Transiciones legales e ilegales, historial (BR-RES-003/006) | Ninguno |
| Arquitectura | `LayerContractTests` | Dirección de dependencias entre capas | Ninguno |
| Integración | `ActiveReservationIntegrationTests`, `SecurityAndAtomicityTests`, `PaginationTests`, `ReviewFixTests`, `ConcurrencyTests` | Autorización y propiedad, atomicidad (AC-10), paginación, concurrencia | SQLite |
| Integración fiel al proveedor | `PostgresIntegrationTests` | AC-04 con 6 peticiones simultáneas, búsqueda sin mayúsculas, reserva tras devolución | **PostgreSQL** |
| Migraciones | `MigrationTests.cs` | Modelo sin cambios pendientes, base nueva con todas las migraciones, adopción de una base creada con `EnsureCreated` sin perder datos | **PostgreSQL** (la primera no) |
| HTTP de punta a punta | `HttpEndToEndTests.cs` | App real: flujo completo, 401/403/404/409/429, cabeceras, CSRF por origen y token antiforgery, sesión revocada (AC-02), sesión que sobrevive un reinicio, rendimiento (AC-16), rotación de contraseña | **PostgreSQL** |
| Navegador | `client/e2e/flujo.spec.ts` (Playwright) | AC-01, Reservar → Entregar → Devolver con historial, camino negativo | App real + PostgreSQL |

Las pruebas marcadas con PostgreSQL se **omiten** (no fallan) si no defines `CELD_TEST_POSTGRES`. En el CI siempre corren.

## Correr las pruebas de .NET

Desde la carpeta raíz del repo (la que tiene `Celd.slnx`):

```powershell
# Solo las que no necesitan PostgreSQL
dotnet test tests/Celd.Tests/Celd.Tests.csproj

# Todas, con el PostgreSQL de Docker
docker compose up -d db
$env:CELD_TEST_POSTGRES = "Host=localhost;Port=5432;Username=celd;Password=celd_local_dev;Database=celd"
dotnet test tests/Celd.Tests/Celd.Tests.csproj --logger "console;verbosity=detailed"
```

Cada prueba con PostgreSQL crea su propia base temporal (`celd_test_…`, `celd_http_…`) y la borra al terminar. `celd_local_dev` es la contraseña de la base **local** de Docker, no una credencial de la aplicación.

Opciones útiles:

```powershell
dotnet test tests/Celd.Tests/Celd.Tests.csproj --filter "FullyQualifiedName~HttpEndToEndTests"   # un grupo
dotnet test tests/Celd.Tests/Celd.Tests.csproj --filter "FullyQualifiedName~AC16"                # rendimiento
dotnet test tests/Celd.Tests/Celd.Tests.csproj --list-tests
```

La prueba de rendimiento imprime las condiciones y los tiempos (p50, p95, máximo) con `verbosity=detailed`.

## Correr la prueba de navegador

Necesita la app corriendo con el cliente compilado:

```powershell
cd client
npm ci
npm run build
cd ..
dotnet run --project src/Celd.Api --Seed:Password="<tu-contraseña>" --Security:LoginPermitLimit=50

# en otra terminal
cd client
npx playwright install chromium
$env:E2E_PASSWORD = "<tu-contraseña>"
npx playwright test
npx playwright show-report      # reporte HTML
```

## Integración continua

`.github/workflows/ci.yml` corre en cada pull request y en cada push a `main`:

1. **Cliente React:** `npm ci` + `npm run build` (verificación de tipos de TypeScript incluida).
2. **API:** compila y corre todas las pruebas de .NET contra un servicio **PostgreSQL 18** (la misma versión que producción). Guarda los resultados (`resultados-pruebas-<sha>`).
3. **Aceptación en navegador:** levanta la app real con una contraseña de un solo uso y corre Playwright. Guarda el reporte (`e2e-<sha>`).
4. **Imagen Docker:** construye la imagen que despliega Render.

Si cualquier paso falla, el workflow queda en rojo y Render no despliega (`autoDeployTrigger: checksPass`).

## Problemas comunes

- **`The provided file path does not exist`:** estás en otra carpeta; entra a la que tiene `Celd.slnx`.
- **Pruebas "Skipped":** falta `CELD_TEST_POSTGRES` (es normal sin PostgreSQL).
- **Playwright: `Define E2E_PASSWORD`:** falta la variable con la contraseña de las cuentas demo.
- **Playwright se bloquea con 429:** arranca la app con `--Security:LoginPermitLimit=50`.
