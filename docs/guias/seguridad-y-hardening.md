# Endurecimiento de seguridad

## Cabeceras HTTP y CSP

Web y API comparten un middleware que configura X-Content-Type-Options, X-Frame-Options, Referrer-Policy y Permissions-Policy, limita la caché de HTML dinámico, sesiones y respuestas de API, y elimina la cabecera Server de Kestrel. HSTS fuera de desarrollo. La API utiliza CSP restrictiva; Scalar/OpenAPI de diagnóstico se exceptúan únicamente en Development.

Web aplica un nonce aleatorio de 256 bits al import map SSR. Los scripts externos se limitan al propio origen; no se permite unsafe-inline para scripts ni atributos de evento. Se permite wasm-unsafe-eval para WebAssembly y unsafe-inline exclusivamente en estilos, necesario para Blazor/MudBlazor. WebSocket se limita al origen efectivo. Se bloquea el framing incluso en modo de observación. Las funciones de cámara, micrófono, geolocalización y Payment Request quedan deshabilitadas hasta que exista una necesidad documentada.

`Security:CspMode`: Enforce en Production; ReportOnly en Development y Staging por defecto. ReportOnly no bloquea salvo el anti-framing permanente: revisar consola y Network del navegador antes de pasar Staging a Enforce. Validar inicio de sesión, reconexión SignalR, apariencia, offline, descargas PDF/XLSX y operaciones completas. CSP no sustituye validación de entradas ni autorización por tenant. No hay colector de reportes CSP todavía.

## Proxy y HTTPS

Configurar `Security:TrustedProxies:0` (o variable `Security__TrustedProxies__0`) con la IP real del proxy de confianza, añadir índices para otras IPs explícitas. Solo X-Forwarded-For y X-Forwarded-Proto, un salto; sin configuración se ignoran estos encabezados. El proxy debe sanear los encabezados entrantes y aplicar TLS, HSTS y límites de tráfico adecuados. Configurar AllowedHosts con los dominios reales, no comodines en producción. No habilitar el acceso directo a la API desde Internet salvo necesidad justificada. Validar la topología antes de desplegar; no se crea infraestructura ni se cambian secretos con esta entrega.

## Controles de CI

- NuGet Audit incluye dependencias transitivas y convierte avisos altos/críticos y fallos de consulta del audit en errores de compilación. YamlDotNet se fija a 18.1.2 para corregir GHSA-r5w3-c3gf-w53h.
- Dependabot revisa NuGet, Docker y GitHub Actions semanalmente; no fusiona automáticamente.
- CodeQL analiza C# sin compilación. Consultar alertas en Security / Code scanning; la mera ejecución no certifica ausencia de vulnerabilidades.
- Trivy analiza las imágenes API y Web; informa vulnerabilidades altas/críticas y falla ante aquellas con corrección disponible. Revisar también las no corregibles.
- OWASP ZAP: ejecución manual del workflow Security mediante workflow_dispatch; baseline pasivo sobre la web anónima en un contenedor desechable local. No prueba usuarios autenticados, aislamiento multiempresa o un entorno desplegado. No usar escaneo activo contra producción.
- Pruebas HTTP automatizadas de CSP, nonce y cabeceras; no sustituyen una prueba de navegador.

Antes de publicar, exigir en la protección de develop los checks CI y Trivy y revisar CodeQL. Ejecutar validación autenticada de seguridad en un entorno de pruebas, revisar dependencias y resultados, comprobar proxy/HTTPS, MFA para operador SaaS, rate limiting distribuido si se usan múltiples réplicas, privilegios PostgreSQL y estrategia RLS, rotación y gestión de secretos, backup/restauración, y auditoría de permisos. Estos últimos son pendientes de validación/implementación según infraestructura y no se declaran cerrados aquí.

Referencias: [CSP en Blazor](https://learn.microsoft.com/aspnet/core/blazor/security/content-security-policy), [NuGet Audit](https://learn.microsoft.com/nuget/concepts/auditing-packages), [OWASP ZAP](https://www.zaproxy.org/docs/docker/baseline-scan/), [GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h).
