# ADR-005: Funciones extra fuera del alcance del SRS

**Estado:** Aceptada (decisión del equipo) · **Fecha:** 2026-12-06

## Contexto
El SRS v1.1.1 define tres actores (Visitante, Estudiante, Personal) y deja fuera del alcance la administración de inventario. El producto incluye además:
- un rol **Profesor** (`prof`) que puede reservar como un estudiante;
- la pantalla **Inventario** (alta, edición y baja de equipos) y el **Resumen** con conteos, solo para el personal;
- el estado **en mantenimiento** de un equipo.

## Decisión
Se mantienen como extras, sin cambiar ninguna regla obligatoria:
- El Profesor sigue todas las reglas del Estudiante (BR-AUT-002, BR-RES-001…008). No obtiene permisos de personal.
- El inventario no puede borrar equipos con historial (BR-RES-008) ni reservas.
- Un equipo en mantenimiento se muestra "No disponible" **y el servidor también rechaza reservarlo** (corregido en la revisión del Día 7, RF-12).
- No se presentan como requisitos cumplidos del SRS: el RTM los lista aparte.

## Consecuencias
- (+) El flujo del SRS queda intacto y probado; los extras son demostrables.
- (−) Más superficie que mantener y probar.
- (−) Si el instructor exige el alcance exacto, retirar el rol y la pantalla implica un cambio acotado en `Roles`, `Program.cs` (grupo `/api/inventory`) y `client/src/views/Inventory.tsx`.
