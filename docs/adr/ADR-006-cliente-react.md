# ADR-006: Cliente React + TypeScript servido por la API

**Estado:** Aceptada · **Fecha:** 2026-12-06

## Contexto
El SRS (2.2) exige un cliente React + TypeScript. Hasta el Día 6 el cliente era un HTML con JavaScript sin framework, lo que era una desviación del stack común. En la auditoría contra el SRS también aparecieron funciones de interfaz que faltaban: catálogo público para visitantes (AC-01), detalle del equipo (FR-CAT-003), filtro por categoría (FR-CAT-002), historial (FR-RES-007), fecha de creación y filtro por estado (FR-RES-002/004).

## Decisión
- `client/` con Vite + React 18 + TypeScript estricto. `npm run build` verifica tipos y genera `src/Celd.Api/wwwroot`.
- La API sirve el cliente en el **mismo origen**: sin CORS, la cookie `SameSite=Strict` funciona sin excepciones y la verificación de `Origin` es simple.
- El cliente nunca es fuente de verdad: después de cada operación (éxito, error o falta de respuesta) vuelve a consultar el estado (BR-RES-007, E7.1/E8.1).
- Accesibilidad: botones y etiquetas reales, `<dialog>` nativo, estados con texto (no solo color), enlace para saltar al contenido.
- Prueba de aceptación en navegador con Playwright en el CI (NFR-TEST-002).

## Consecuencias
- (+) Cumple el stack del SRS y agrega las funciones de interfaz faltantes.
- (+) El diseño Frutiger Aero se conservó (mismo CSS).
- (−) Un paso más para correr localmente (`npm ci && npm run build`) y Node.js como requisito.
- (−) `wwwroot` ya no se versiona: se genera en el build (Docker y CI lo hacen solos).
