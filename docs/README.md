# Documentación de ClickGest

[Volver al README del repositorio](../README.md)

## Especificación y seguimiento

- [Especificación maestra de ClickGest](CLICKGEST_PROMPT_MAESTRO.md) — alcance comercial, arquitectura, reglas multiempresa, roadmap y checklist vivo.
- [Diagnóstico y matriz de brechas](fases/fase-00-01/00-diagnostico.md) — punto de partida histórico.
- [Backlog Fase 00/01](fases/fase-00-01/01-backlog.md) — seguimiento de prioridades.
- [Integridad y seguridad](fases/fase-00-01/02-integridad-seguridad.md) — informe técnico del bloque 1.
- [Revisión de cierre](fases/fase-00-01/03-revision-cierre.md) — criterios de cierre técnico.
- [Validación operativa del propietario](fases/fase-00-01/04-validacion-operativa.md) — pruebas y comprobaciones pendientes de aceptación.

## Fase 02 — MVP comercial

- [Alcance y objetivos](fases/fase-02/00-alcance-y-objetivos.md)
- [Backlog priorizado](fases/fase-02/01-backlog.md)
- [Modelo de datos](fases/fase-02/02-modelo-de-datos.md)
- [Permisos operativos](fases/fase-02/03-permisos-operativos.md)
- [Estrategia offline](fases/fase-02/04-estrategia-offline.md)
- [Criterios de aceptación](fases/fase-02/05-criterios-de-aceptacion.md)

## Guías técnicas

- [Endurecimiento de seguridad](guias/seguridad-y-hardening.md)
- [Configuración centralizada](guias/configuracion-centralizada.md)
- [Apariencia y estrategia offline](guias/apariencia-y-offline.md)
- [Navegación del ERP](guias/navegacion-erp.md)
- [Registro progresivo](guias/registro-progresivo.md)
- [Instaladores nativos y parámetros de publicación](guias/instaladores-nativos.md)

- [Mantenimiento de dependencias NuGet y Dependabot](guias/mantenimiento-dependencias.md)

## Base de datos

- [Migraciones PostgreSQL](base-de-datos/migraciones.md)
- [Scripts SQL del proyecto](../ClickGest.Infrastructure/Scripts/Postgres)

## Decisiones de arquitectura (ADR)

- [0001 — Stack](adr/0001-stack.md)
- [0002 — Identidad, autenticación y sesión](adr/0002-identity.md)
- [0003 — Multi-tenancy y aislamiento](adr/0003-tenancy.md)
- [0004 — Ejecutor de migraciones](adr/0004-migraciones.md)
- [0005 — Consolidación incremental del dominio](adr/0005-domain-consolidation.md)
- [0006 — Organización de Application por funcionalidad](adr/0006-application-feature-organization.md)
- [0007 — Actualización a .NET 11](adr/0007-dotnet-11.md)

## Convenciones

- El README raíz presenta el proyecto y explica cómo ejecutarlo. La especificación maestra es la referencia de producto.
- `fases/` agrupa entregas, diagnósticos y validaciones por fase; conservar su estado histórico y no declarar aceptaciones sin evidencia.
- `guias/` contiene instrucciones funcionales o técnicas vigentes; `base-de-datos/` contiene documentación de PostgreSQL, no los scripts ejecutables.
- `adr/` conserva decisiones numeradas, sin reescribir decisiones históricas.
- Mantener la documentación de Fase 02 dentro de `fases/fase-02/` y actualizar este índice.
