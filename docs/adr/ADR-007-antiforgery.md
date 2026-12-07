# ADR-007: Token antiforgery de ASP.NET Core

**Estado:** Aceptado (reemplaza la alternativa descartada en ADR-004)  
**Fecha:** 2026-12-06  
**Hallazgos:** RF-22, RF-29

## Contexto
La protección CSRF era `SameSite=Strict` en la cookie más el rechazo de peticiones con `Origin` de otro sitio (ADR-004). Al comparar con otra versión del proyecto, el equipo decidió sumar el token antiforgery estándar de ASP.NET Core como tercera capa: no depende de que el navegador respete `SameSite` ni envíe `Origin`.

Las claves con que ASP.NET Core cifra la cookie de sesión y el token (Data Protection) vivían dentro del contenedor. En Render cada reinicio o despliegue las regeneraba y cerraba todas las sesiones (RF-29).

## Decisión
- `GET /api/auth/csrf` devuelve un token ligado a la sesión actual (anónima o autenticada) y deja la cookie `celd.csrf` (HttpOnly, SameSite=Strict, Secure en producción).
- Un middleware valida el encabezado `X-CSRF-TOKEN` en todo `POST`/`PUT`/`PATCH`/`DELETE` bajo `/api` cuando hay sesión, y **siempre en el login** (evita el "login CSRF"). Si falla: `403` con `{"error":{"code":"csrf",...}}` en español.
- Una petición anónima a otra ruta no se valida: no puede actuar como nadie y la autorización responde `401` como antes.
- El cliente React pide el token antes de la primera operación, lo descarta al iniciar o cerrar sesión (el token va ligado al usuario) y, si recibe `403 csrf`, pide uno nuevo y reintenta **una sola vez**.
- Las claves de Data Protection se guardan en PostgreSQL (tabla `DataProtectionKeys`, migración `ProteccionDeClaves`).

## Alternativas descartadas
- **`app.UseAntiforgery()` de .NET 8:** solo actúa en endpoints que leen formularios; esta API recibe JSON.
- **Patrón "double submit" con una cookie legible por JavaScript:** el token estándar ya cubre el caso sin exponer la cookie.
- **Claves en un volumen de disco:** el plan gratuito de Render no tiene disco persistente.

## Consecuencias
- (+) Tres capas independientes contra CSRF, cada una con prueba automática (`AntiforgeryTests`, `Una_peticion_desde_otro_sitio…`).
- (+) Las sesiones sobreviven reinicios y despliegues (`La_sesion_sobrevive_un_reinicio_de_la_aplicacion`).
- (−) Una petición extra (`/api/auth/csrf`) antes de la primera operación y después de cada login/logout.
- (−) Cualquier cliente nuevo (otra app, scripts) debe pedir y enviar el token.
- (−) Las claves se guardan sin cifrar en la base (ASP.NET Core lo avisa en los logs con `XmlKeyManager[35]`). Quien pueda leer la base ya tiene acceso a todos los datos; cifrarlas exigiría un certificado o un servicio de claves que el plan gratuito no ofrece.
