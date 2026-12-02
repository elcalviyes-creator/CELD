# Cómo correr las pruebas de CELD

## Requisitos
- .NET SDK 8 o superior (`dotnet --version` para comprobarlo).
- Conexión a internet la primera vez, para que `dotnet` descargue los paquetes (xUnit, EF Core, SQLite, Npgsql).

No hace falta tener la aplicación corriendo: la mayoría de las pruebas usan su propia base SQLite en memoria.

Las pruebas de `PostgresIntegrationTests.cs` corren contra **PostgreSQL real** solo si defines `CELD_TEST_POSTGRES`; si no, aparecen como omitidas. Con el PostgreSQL de Docker:

```powershell
docker compose up -d db
$env:CELD_TEST_POSTGRES = "Host=localhost;Port=5432;Username=celd;Password=celd_local_dev;Database=celd"
dotnet test tests/Celd.Tests/Celd.Tests.csproj
```

Cada ejecución crea una base temporal `celd_test_...` y la borra al terminar.

## Correr todas las pruebas
Desde la carpeta `celd-layered` (donde está `Celd.slnx`), en PowerShell:

```powershell
dotnet test
```

Al final debe aparecer algo como `Correctas! - Con error: 0`. Si algo falla, `dotnet test` muestra el nombre de la prueba y el mensaje.

## Opciones útiles

Ver el nombre de cada prueba mientras corre:

```powershell
dotnet test --logger "console;verbosity=detailed"
```

Correr solo las pruebas de paginación:

```powershell
dotnet test --filter "FullyQualifiedName~PaginationTests"
```

Correr una prueba concreta:

```powershell
dotnet test --filter "FullyQualifiedName~Catalogo_pagina_sin_repetir_ni_omitir_equipos"
```

Listar las pruebas sin ejecutarlas:

```powershell
dotnet test --list-tests
```

Correr de nuevo desde cero (si algo quedó a medias):

```powershell
dotnet clean
dotnet test
```

## Qué cubre cada archivo (`tests/Celd.Tests`)

| Archivo | Qué comprueba |
|---|---|
| `PaginationTests.cs` | Paginación: páginas completas sin repetir ni omitir equipos, total con filtro de búsqueda, disponibilidad dentro de la página, inventario y préstamos paginados (dueño y orden), y límites de `page` y `pageSize`. |
| `SecurityAndIntegrityTests.cs` | Seguridad: un estudiante no ve el inventario, no registra entregas, no ve ni cancela reservas ajenas; el personal no solicita equipos. AC-10: estado e historial se guardan juntos y un fallo no deja nada a medias. AC-04: seis solicitudes simultáneas del mismo equipo, solo una gana. |
| `PostgresIntegrationTests.cs` | Contra PostgreSQL: AC-04 (6 solicitudes simultáneas, solo una gana), volver a reservar tras una devolución con historial completo, búsqueda sin distinguir mayúsculas. Siempre corren: conversión de `DATABASE_URL` de Render y error claro si falta la conexión. |
| `ReservationDomainTests.cs` | Reglas del dominio: flujo Reservado → Prestado → Devuelto con historial, cancelación y rechazo de transiciones ilegales. |
| `ActiveReservationIntegrationTests.cs` | Un equipo no puede tener dos reservas activas a la vez; al liberarlo se puede reservar de nuevo. |
| `LayerContractTests.cs` | Arquitectura por capas: Domain no depende de nada, Application solo de Domain e Infrastructure implementa los contratos del dominio. |

## Problemas comunes

- **`The provided file path does not exist`**: estás en la carpeta equivocada. Entra a `celd-layered` (el zip trae una carpeta adentro de otra).
- **Error al restaurar paquetes (NuGet)**: revisa tu conexión a internet y vuelve a correr `dotnet test`.
- **La app está corriendo y `dotnet test` se queja de archivos bloqueados**: detén la app con `Ctrl+C` y vuelve a probar.

## Integración continua
El archivo `.github/workflows/ci.yml` levanta un PostgreSQL 16, restaura, compila y corre `dotnet test` (incluidas las pruebas contra PostgreSQL) en cada push a `main` y en cada pull request. Después construye la imagen Docker que se despliega. Si algo falla, el workflow falla, el cambio queda bloqueado y Render no despliega (`autoDeployTrigger: checksPass`).
