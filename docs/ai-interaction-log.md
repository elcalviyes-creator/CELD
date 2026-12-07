# Registro de desarrollo asistido por IA

El equipo usó un asistente de IA (Claude) para generar y revisar gran parte del código, las pruebas, la documentación y el despliegue. Toda salida de la IA se trató como **propuesta** hasta verificarla con pruebas ejecutadas, contra el SRS o en el sitio desplegado. Este registro resume las interacciones más representativas: qué propuso la IA, cómo se evaluó y qué se decidió.

## Cómo verificamos lo que generó la IA

1. **Compilar y probar en el CI, no confiar en "debería funcionar".** El entorno de la IA no tenía el SDK de .NET, así que nada se consideró correcto hasta que GitHub Actions lo compiló y lo probó.
2. **Contrastar con el SRS.** Se auditó el producto requisito por requisito (RTM); así aparecieron funciones faltantes que el código generado no tenía.
3. **Probar con el motor real.** Las suposiciones sobre la base de datos se verificaron en PostgreSQL, no solo en SQLite.
4. **Pedir evidencia, no afirmaciones.** Cada corrección del Review Findings Log tiene una prueba con nombre.

## Interacciones representativas

### IA-01 · Búsqueda del catálogo al migrar a PostgreSQL
- **Propuesta de la IA:** cambiar el proveedor de SQLite a PostgreSQL manteniendo `EF.Functions.Like` para la búsqueda.
- **Evaluación:** antes de cambiar el código, se probó el comportamiento en un PostgreSQL 16 real: `'Laptop Dell' LIKE '%laptop%'` devuelve **falso**. En SQLite era verdadero, así que las pruebas existentes no lo habrían detectado.
- **Decisión:** usar `ToLower().Contains()`, que se traduce igual en ambos motores, y agregar una prueba contra PostgreSQL (`En_PostgreSQL_la_busqueda_no_distingue_mayusculas_y_pagina`).
- **Lección:** una prueba que pasa en un motor distinto al de producción no prueba el requisito (NFR-REL-001 pide un proveedor fiel).

### IA-02 · Índice único filtrado para la doble reserva
- **Propuesta de la IA:** mantener `HasFilter("\"Status\" IN (0, 1)")` al pasar a PostgreSQL.
- **Evaluación:** se verificó en PostgreSQL 16 con seis inserciones simultáneas: exactamente una tuvo éxito y cinco fallaron por el índice.
- **Decisión:** aceptada; además se agregó `AC04_en_PostgreSQL_…` al CI para que la garantía se vigile en cada cambio.

### IA-03 · El cliente generado no cumplía el SRS
- **Propuesta original de la IA:** un cliente HTML + JavaScript con diseño propio, paginación y animaciones.
- **Evaluación:** al auditar contra el SRS v1.1.1 se encontró que el stack exige React + TypeScript (2.2) y que faltaban el catálogo para visitantes, el detalle del equipo, el historial y los filtros.
- **Decisión humana:** el equipo eligió migrar a React + TS (en vez de declarar la desviación) y mantener el diseño. La IA hizo la migración; una prueba de navegador con Playwright verifica el flujo completo en el CI.
- **Lección:** la IA optimizó lo que se le pidió (diseño, paginación), no lo que exigía el SRS. La auditoría contra requisitos tiene que hacerla el equipo.

### IA-04 · Mapeo de errores de la base de datos
- **Código generado:** `catch (DbUpdateException) { throw new ConflictException("El equipo ya tiene una reserva activa."); }`
- **Evaluación:** en la revisión del Día 7 se notó que cualquier fallo al guardar (código de activo duplicado, clave foránea, caída de conexión) se reportaba como "reserva activa": un mensaje falso que además ocultaba errores reales.
- **Decisión:** traducir solo las violaciones de unicidad conocidas; lo demás llega como 500 genérico y queda en el log. Pruebas `RF13_…`.

### IA-05 · Cierre de sesión que no terminaba la sesión
- **Código generado:** `SignOutAsync()` borra la cookie en el navegador.
- **Evaluación:** FR-AUT-002 pide que una sesión terminada no se pueda seguir usando. La cookie de ASP.NET Core es autocontenida: una copia seguía funcionando hasta vencer.
- **Decisión:** revocar el identificador de sesión en la base al cerrar sesión; prueba `AC02_una_cookie_de_sesion_cerrada_no_se_puede_reutilizar`.

### IA-06 · Contraseña de ejemplo publicada
- **Propuesta de la IA:** documentar los comandos con una contraseña de ejemplo concreta para que fueran fáciles de copiar.
- **Evaluación:** el SRS (2.3) prohíbe publicar credenciales demo en documentación. La IA lo detectó al leer el SRS y preguntó al equipo si esa misma contraseña se había usado en producción (no se había usado).
- **Decisión:** quitarla de todos los documentos, leerla de `.env` en docker-compose y permitir rotarla cambiando `Seed__Password`.

### IA-07 · Afirmaciones sin verificar
- **Situación:** la IA no podía compilar en su entorno y lo dijo explícitamente; marcó el código como "no compilado" hasta que el CI lo confirmara.
- **Ejemplos detectados antes del CI:** una ambigüedad entre dos clases `DependencyInjection` (Application e Infrastructure) en una prueba, y la versión exacta de un paquete NuGet que hubo que comprobar.
- **Decisión:** ninguna prueba se reporta como pasada sin una corrida del CI identificada por su SHA (ver RTM).

### IA-08 · Límite de intentos de login
- **Código generado:** límite fijo de 5 intentos por minuto.
- **Evaluación:** con el valor fijo, las pruebas de punta a punta (que inician sesión varias veces desde la misma IP) se habrían bloqueado entre sí, y la prueba del 429 sería frágil.
- **Decisión:** hacerlo configurable; producción conserva 5 y las pruebas usan su propio valor.

## Decisiones que requirieron juicio humano

| Decisión | Por qué no la podía tomar la IA |
|---|---|
| Migrar el cliente a React o declarar la desviación | Costo y riesgo frente al plazo de entrega; alcance del curso |
| Mantener el rol Profesor y el Inventario | Prioridades del equipo frente al alcance estricto del SRS (ADR-005) |
| Render + PostgreSQL como destino | Requería la aprobación del instructor |
| Diferir migraciones y token antiforgery, y luego implementarlos | Equilibrio entre riesgo de romper el despliegue y beneficio; el equipo los pidió tras comparar con otra versión del proyecto |
| Contenido de la discusión del Día 6 | Solo el equipo sabe qué se dijo en clase |

## Lecciones para proyectos futuros

- Darle a la IA el SRS desde el principio y pedir trazabilidad, no solo funciones.
- Exigir que toda afirmación ("funciona", "es seguro", "pasa") venga con una ejecución verificable.
- Probar contra el mismo motor y la misma versión que producción.
- Revisar con lupa el manejo de errores y de sesiones: ahí la IA produjo código que se veía correcto y no lo era.
