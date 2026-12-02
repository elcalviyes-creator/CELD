# Cómo correr las pruebas de CELD

## Requisitos
- .NET SDK 8 o superior (`dotnet --version` para comprobarlo).
- Conexión a internet la primera vez, para que `dotnet` descargue los paquetes (xUnit, EF Core, SQLite).

No hace falta tener la aplicación corriendo ni borrar `celd.db`: las pruebas usan su propia base de datos SQLite en memoria.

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
| `ReservationDomainTests.cs` | Reglas del dominio: flujo Reservado → Prestado → Devuelto con historial, cancelación y rechazo de transiciones ilegales. |
| `ActiveReservationIntegrationTests.cs` | Un equipo no puede tener dos reservas activas a la vez; al liberarlo se puede reservar de nuevo. |
| `LayerContractTests.cs` | Arquitectura por capas: Domain no depende de nada, Application solo de Domain e Infrastructure implementa los contratos del dominio. |

## Problemas comunes

- **`The provided file path does not exist`**: estás en la carpeta equivocada. Entra a `celd-layered` (el zip trae una carpeta adentro de otra).
- **Error al restaurar paquetes (NuGet)**: revisa tu conexión a internet y vuelve a correr `dotnet test`.
- **La app está corriendo y `dotnet test` se queja de archivos bloqueados**: detén la app con `Ctrl+C` y vuelve a probar.
