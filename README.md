# CELD — Mostrador de Préstamo de Equipos del Campus

Sistema web para que los estudiantes reserven equipos del campus (cada unidad identificada por su código de activo) y el personal del mostrador registre la entrega y la devolución. Proyecto de COMP 3402, perfil de arquitectura inicial **C (capas con abstracciones)**, implementado según el **SRS v1.1.1**.

| | |
|---|---|
| **Aplicación desplegada** | <https://celd-aiok.onrender.com> (el SHA desplegado se ve en `/api/version` y en la pantalla de inicio) |
| **Release final** | ver [RELEASE-NOTES.md](RELEASE-NOTES.md) y el tag `v1.0.0` |
| **Trazabilidad** | [docs/RTM.md](docs/RTM.md) |
| **Arquitectura** | [docs/architecture.md](docs/architecture.md) · ADRs en [docs/adr/](docs/adr/) |
| **API** | [docs/api.md](docs/api.md) |
| **Pruebas** | [README-PRUEBAS.md](README-PRUEBAS.md) · aceptación manual: [docs/acceptance-procedure.md](docs/acceptance-procedure.md) |
| **Despliegue y recuperación** | [DESPLIEGUE.md](DESPLIEGUE.md) |
| **Revisiones e IA** | [docs/review-findings-log.md](docs/review-findings-log.md) · [docs/ai-interaction-log.md](docs/ai-interaction-log.md) |

## Stack

- **Cliente:** React 18 + TypeScript, compilado con Vite (`client/`).
- **Servidor:** ASP.NET Core 8 (Minimal APIs) con sesión por cookie.
- **Persistencia:** EF Core 8 con PostgreSQL (Npgsql).
- **CI:** GitHub Actions. **Despliegue:** Render (Docker + PostgreSQL), destino equivalente aprobado por el instructor.

## Arquitectura en una línea

```
client (React) ──HTTP/JSON──▶ Celd.Api ──▶ Celd.Application ──▶ Celd.Domain
                                  │                                 ▲
                                  └──────▶ Celd.Infrastructure ─────┘──▶ PostgreSQL
```

- **Domain:** entidades, estados y transiciones legales (`Reservation.Move`), excepciones y contratos de repositorio. Sin dependencias.
- **Application:** casos de uso (`ReservationService`, `CatalogService`, …), autorización por rol y propiedad, paginación, DTOs.
- **Infrastructure:** EF Core, repositorios, Unit of Work (una transacción por operación), índice único filtrado contra la doble reserva, seed y hashing.
- **Api:** endpoints, cookies, CSRF por origen, límite de intentos, cabeceras de seguridad, traducción de errores y servidor de archivos del cliente.

Detalle, diagramas y evolución desde el perfil C original: [docs/architecture.md](docs/architecture.md).

## Requisitos previos

| Herramienta | Versión |
|---|---|
| .NET SDK | 8.0 o posterior (el CI usa 8.0.404) |
| Node.js | 20 o 22 (el CI usa 22; ver `client/.nvmrc`) |
| PostgreSQL | 14 o posterior. Lo más simple: Docker Desktop |

## Configuración segura

Nada secreto va en el repositorio. La configuración llega por variables de entorno o parámetros:

| Variable | Para qué | Dónde |
|---|---|---|
| `ConnectionStrings__Default` o `DATABASE_URL` | Conexión a PostgreSQL | Desarrollo: `appsettings.Development.json` (base local). Producción: Render la inyecta. |
| `Seed__Password` | Contraseña de las cuentas de demostración | Tú la eliges. **Obligatoria en producción**; en desarrollo, si falta, se genera una y se muestra en la consola. |
| `Security__LoginPermitLimit` | Intentos de login por minuto e IP (por defecto 5) | Opcional |

Plantilla: [.env.example](.env.example). Las credenciales demo se entregan aparte al instructor, nunca en documentos publicados.

## Puesta en marcha local

```powershell
# 1. Base de datos (Docker Desktop). Sin Docker: ver DESPLIEGUE.md, sección 7.
docker compose up -d db

# 2. Cliente React (genera src/Celd.Api/wwwroot)
cd client
npm ci
npm run build
cd ..

# 3. API + cliente en http://localhost:5000
dotnet run --project src/Celd.Api --Seed:Password="<elige-una-contraseña>"
```

Al arrancar con la base vacía se crea el esquema y se cargan los datos de demostración: 84 equipos en 9 categorías, unas 70 reservas en distintos estados y las cuentas `alice` y `bob` (Estudiante), `prof` (Profesor) y `sam` (Personal), todas con la contraseña de `Seed__Password`.

Para trabajar en el cliente con recarga en vivo: deja la API corriendo y, en otra terminal, `cd client && npm run dev` (abre `http://localhost:5173`, que reenvía `/api` a la API).

## Pruebas

```powershell
dotnet test tests/Celd.Tests/Celd.Tests.csproj           # dominio, integración, capas, HTTP, rendimiento
cd client; npx playwright install chromium; $env:E2E_PASSWORD="<la de Seed__Password>"; npx playwright test   # navegador
```

Las pruebas marcadas con PostgreSQL se omiten si no defines `CELD_TEST_POSTGRES`. Detalle y cobertura por requisito: [README-PRUEBAS.md](README-PRUEBAS.md).

## Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| `Couldn't find a project to run` | Estás en la carpeta equivocada. Entra a la que tiene `src`, `tests` y `Celd.slnx`. |
| `Falta la cadena de conexión de PostgreSQL` | No hay base configurada. Levanta `docker compose up -d db` o define `ConnectionStrings__Default`. |
| La página dice "falta compilar el cliente" | Corre `npm ci` y `npm run build` dentro de `client/`. |
| Las cuentas demo no aceptan la contraseña | La contraseña es la de `Seed__Password`. Si la cambias, se actualiza al reiniciar la app. |
| `429 Demasiados intentos` | Límite de 5 intentos de login por minuto. Espera un minuto. |
| El sitio en Render tarda ~1 minuto | El plan gratuito se duerme tras 15 minutos sin uso. |

## Limitaciones conocidas y deuda técnica

Ver [RELEASE-NOTES.md](RELEASE-NOTES.md#limitaciones-conocidas-y-deuda-técnica).
