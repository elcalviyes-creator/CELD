# ADR-004: Endurecimiento para producción

**Estado:** Aceptada · **Fecha:** 2026-12-02, ampliada 2026-12-06 tras la revisión del Día 6

## Contexto
NFR-SEC-002 exige cookies seguras en el despliegue, protección CSRF en operaciones con cookie y no exponer secretos. La plataforma (Render) termina TLS y reenvía por HTTP.

## Decisión
| Medida | Implementación | Verificación |
|---|---|---|
| Cookie de sesión | `HttpOnly`, `SameSite=Strict`, `Secure=Always` fuera de Development, 8 h deslizantes | Cabecera `Set-Cookie` en producción |
| HTTPS real detrás del proxy | `UseForwardedHeaders` + HSTS en producción | `strict-transport-security` en el sitio desplegado |
| CSRF (defensa en profundidad) | `SameSite=Strict` + rechazo 403 de POST/PUT/DELETE con `Origin` de otro sitio | `Una_peticion_desde_otro_sitio_se_rechaza_403` |
| Fuerza bruta | 5 intentos de login por minuto por IP (configurable) → 429 | `Demasiados_intentos_de_login_responden_429` |
| Enumeración de cuentas | Mismo mensaje y mismo costo de hash para usuario inexistente | `Login_incorrecto_da_mensaje_generico…` |
| Cabeceras | CSP, `X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy`, `Cache-Control: no-store` en la API | `Las_respuestas_llevan_cabeceras…` |
| Errores | Mensaje genérico 500; detalle solo en logs; JSON mal formado → 400 | `JSON_mal_formado_responde_400_y_no_500` |
| Secretos | Conexión y contraseña demo por variables de entorno; producción exige `Seed__Password`; rotación al reiniciar | `Cambiar_Seed_Password_y_reiniciar…` |
| Contenedor | Imagen multi-etapa, usuario sin privilegios | `Dockerfile` |

## Alternativas descartadas
- **Token antiforgery de ASP.NET Core:** más robusto ante navegadores antiguos, pero exige coordinar un token en cada petición del cliente. Con `SameSite=Strict`, mismo origen y verificación de `Origin`, el riesgo residual es bajo. Se difirió en este ADR y luego se implementó: ver [ADR-007](ADR-007-antiforgery.md).
- **Bloqueo de cuenta tras N intentos:** permite que un atacante bloquee cuentas ajenas (denegación de servicio). Se prefirió limitar por IP.

## Consecuencias
- (+) Cada medida tiene una prueba automática que la vigila.
- (−) El límite por IP agrupa a usuarios detrás de la misma red (NAT del campus).
