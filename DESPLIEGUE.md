# Despliegue de CELD (Render + PostgreSQL)

La aplicación usa **PostgreSQL** en todos los entornos y se publica en **Render** como un contenedor Docker.
El archivo `render.yaml` crea la base de datos y el servicio web en un solo paso.

## 1. Antes de empezar
- El código tiene que estar en GitHub, en la rama `main`, con `Dockerfile` y `render.yaml` en la raíz.
- El CI (`.github/workflows/ci.yml`) debe pasar en `main`: Render solo despliega cuando pasa (`autoDeployTrigger: checksPass`).
- Crea una cuenta en <https://render.com> entrando con GitHub.

## 2. Crear el despliegue (una sola vez)
1. En Render: **New → Blueprint**.
2. Conecta el repositorio `CELD` y elige la rama `main`.
3. Render lee `render.yaml` y muestra dos recursos: la base `celd-db` (PostgreSQL gratuito) y el servicio web `celd`.
4. Te pide el valor de **`Seed__Password`**: es la contraseña de las cuentas de demostración (alice, bob, prof y sam). Escríbela ahí; no se guarda en el repositorio.
5. Pulsa **Apply**. La primera construcción tarda unos minutos.
6. Cuando el servicio diga **Live**, la URL queda en la parte de arriba (algo como `https://celd-xxxx.onrender.com`).

La cadena de conexión no se configura a mano: Render la pasa en `DATABASE_URL` y la aplicación la convierte al formato de Npgsql.
Al arrancar, la aplicación crea el esquema y carga los datos de demostración si la base está vacía.

## 3. Verificar la versión desplegada (AC-15)
1. `https://TU-URL/health` debe responder `{"status":"ok"}` (comprueba la conexión a PostgreSQL).
2. `https://TU-URL/api/version` muestra el **SHA** del commit desplegado. Debe coincidir con el último commit de `main` en GitHub. El SHA corto también aparece en la pantalla de inicio de sesión y en la barra lateral.
3. En una **ventana privada**: inicia sesión con `alice`, solicita un equipo; sal, entra con `sam`, registra la **entrega** y luego la **devolución**.
4. **Persistencia:** en Render, **Manual Deploy → Restart service**. Al volver, el préstamo sigue en el historial: los datos viven en PostgreSQL, no en el contenedor.

## 4. Cómo se entrega una versión nueva
1. Push o merge a `main`.
2. GitHub Actions corre pruebas (también contra PostgreSQL) y construye la imagen Docker.
3. Si todo pasa, Render construye y despliega solo. Si algo falla, no se despliega nada.
4. Render usa `/health` para comprobar que la versión nueva arrancó y se conecta a la base.

## 5. Recuperación (rollback)
- **Rápido:** en Render, pestaña **Events**, busca el despliegue anterior que funcionaba y pulsa **Rollback**.
- **Por código:** `git revert <sha-malo>` y push a `main`; el CI y Render despliegan la versión corregida.
- Después de recuperar, confirma con `/api/version` que el SHA es el esperado.

## 6. Configuración por entorno

| | Desarrollo (tu máquina) | Producción (Render) |
|---|---|---|
| Base de datos | PostgreSQL local (Docker o instalado) | PostgreSQL de Render |
| Conexión | `appsettings.Development.json` | `DATABASE_URL` (la pone Render) |
| Contraseña demo | Opcional (si falta, se genera y se muestra en consola) | `Seed__Password` obligatoria |
| Cookie de sesión | `Secure` solo si la petición es HTTPS | Siempre `Secure` + HSTS |
| Errores | Detalle en consola | Mensaje genérico al usuario, detalle en los logs |

Plantilla de variables: `.env.example`. Nunca subas un `.env` real.

## 7. Correr en tu máquina con PostgreSQL

Primero compila el cliente una vez: `cd client`, `npm ci`, `npm run build`, `cd ..`.

**Opción A, con Docker Desktop:**
```powershell
docker compose up -d db
dotnet run --project src/Celd.Api --Seed:Password="<elige-una-contraseña>"
```
Abre `http://localhost:5000`.

**Opción B, PostgreSQL instalado en Windows:** crea la base y el usuario que usa `appsettings.Development.json`:
```sql
CREATE USER celd WITH PASSWORD 'celd_local_dev';
CREATE DATABASE celd OWNER celd;
```
Luego el mismo `dotnet run`.

**Opción C, usar la base de Render desde tu máquina:** copia la *External Database URL* de `celd-db` en Render y:
```powershell
$env:DATABASE_URL = "postgresql://...external..."
dotnet run --project src/Celd.Api --Seed:Password="<elige-una-contraseña>"
```
Ojo: así trabajas sobre los datos reales del despliegue.

Para **reiniciar los datos de demostración** en local: `docker compose down -v` (borra el volumen) y vuelve a levantar.

## 8. Migraciones de EF Core
El esquema se maneja con migraciones (`src/Celd.Infrastructure/Migrations`). Al arrancar, la aplicación aplica las que falten (`Migrate()`); no hay que hacer nada en Render.

- **Base que ya existía (creada antes con `EnsureCreated`):** la aplicación detecta que tiene las tablas pero no el historial, registra `Inicial` como aplicada y solo aplica las posteriores. En los logs aparece `[migraciones] Base existente adoptada`. Los datos no se tocan ([ADR-008](docs/adr/ADR-008-migraciones-ef.md)).
- **Cambiar el modelo** (entidades o `OnModelCreating`): genera una migración nueva y súbela junto con el cambio. La prueba `El_modelo_no_tiene_cambios_sin_migracion` falla en el CI si se olvida.
```powershell
dotnet tool restore
dotnet ef migrations add NombreDelCambio --project src/Celd.Infrastructure --startup-project src/Celd.Api --output-dir Migrations
```
- El script SQL equivalente (para revisar o aplicar a mano) está en `src/Celd.Infrastructure/Migrations/script-idempotente.sql`.

## 9. Limitaciones del plan gratuito de Render
- La base PostgreSQL gratuita **vence a los 30 días** de crearse (luego hay 14 días para pasarla a un plan pago antes de que se borre). Créala cerca de la entrega o cambia de plan.
- El servicio web se **duerme tras 15 minutos** sin visitas y tarda cerca de **1 minuto** en despertar. Abre la URL unos minutos antes de presentar.
- La base gratuita tiene 1 GB.
