# ADR 0001 — Mantener el stack actual

- **Estado:** Aceptado.
- **Fecha:** 2026-12-13.
- **Contexto:** El repositorio ya contiene una solución modular .NET con API, Blazor,
  MAUI, PostgreSQL/Dapper y Aspire. El objetivo es evolucionar el producto, no
  reconstruirlo.

## Problema

Existe la tentación de reescribir la solución con un framework "más moderno" (por
ejemplo, EF Core, microservicios o un frontend SPA separado) al detectar deuda técnica en
autenticación, aislamiento y migraciones.

## Alternativas

1. **Mantener el stack y corregir los fundamentos** (elegida).
2. Reescribir con EF Core y otra arquitectura.
3. Migrar a microservicios y un frontend SPA independiente.

## Decisión

Se mantienen:

- .NET 10 / ASP.NET Core (decisión original; actualización de versión en [ADR 0007](0007-dotnet-11.md)).
- Blazor + MudBlazor, incluido MAUI Blazor Hybrid.
- PostgreSQL con Npgsql y Dapper.
- MediatR y FluentValidation.
- .NET Aspire para orquestación local.
- Una única API y una única base de datos en el MVP.

Los cambios de dependencias se justifican por seguridad, soporte o valor demostrado, y
requieren un ADR propio.

## Consecuencias

- Se conserva la inversión y el conocimiento del equipo.
- Dapper exige SQL explícito y disciplina de ámbito de tenant; no hay change tracker ni
  migraciones automáticas.
- La calidad se refuerza con tests de integración PostgreSQL, no con mocks.
- Los módulos se organizan por funcionalidad dentro de las capas existentes.

## Pruebas y migración

- Build reproducible de API y tests unitarios en CI.
- Tests de integración con PostgreSQL aislado antes de ampliar módulos de negocio.
- Sin migración de datos por este ADR; cualquier cambio de esquema será incremental e
  idempotente.
