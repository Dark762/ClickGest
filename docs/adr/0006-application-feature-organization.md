# ADR 0006 — Organización de Application por funcionalidad

- **Estado:** Aceptado.
- **Contexto:** Después del ADR 0005, los contratos de Application estaban dispersos o mezclados con interfaces y validación; además el proyecto declaraba una carpeta global DTOs vacía.

## Decisión

Organizar físicamente `ClickGest.Application/Features` por funcionalidad y utilizar subcarpetas solamente cuando haya archivos reales:

| Carpeta | Responsabilidad |
| --- | --- |
| DTOs | Contratos de entrada/salida, read models de aplicación, resultados de operaciones y enumeraciones asociadas. Agrupar tipos estrechamente relacionados en archivos Contracts; separar cuando su tamaño o responsabilidad lo justifique. |
| Commands | Casos de uso de escritura; conservar comando, handler y validador de un caso en el mismo archivo cuando facilite su lectura. |
| Queries | Casos de uso de lectura; no añadir handlers artificiales solo para completar la estructura. |
| Interfaces | Puertos/contratos de servicios o persistencia requeridos por Application. |
| Validators | Validación de forma de solicitudes y adaptación a reglas de Domain; no duplicar reglas de negocio. |
| Services | Servicios concretos de aplicación, por ejemplo importación, generación documental e informes. |

Mantener Common para tipos verdaderamente compartidos y Behaviors para pipeline. Los contratos operativos compartidos (paginación, opciones, resultado y puerto transaccional) siguen en Operations. Inventario, pedidos, documentos, cobros, notificaciones e informes tienen carpetas propias; sus contratos existentes mantienen namespace. Las suscripciones y transferencias de propiedad se separan físicamente, sin partir el puerto de administración.

No crear carpetas vacías ni declaraciones Folder Include para representar módulos futuros; el proyecto SDK incluye los archivos fuente automáticamente. No trasladar DTOs al dominio por el mero hecho de representar datos de una tabla.

## Compatibilidad y alcance

- Conservar exactamente nombres completos de tipos, miembros, valores por defecto, contratos JSON, consultas Dapper, reglas de validación y registro DI. Por ello, algunos namespaces históricos no coinciden con la ruta física; no es un error. En nuevos tipos preferir namespace acorde al módulo sin renombrar tipos públicos existentes en refactors de organización.
- No modificar interfaces de persistencia ni sus implementaciones, lógica transaccional, autorización multi-tenant, UI, dependencias, esquema ni migraciones.
- No introducir carpetas o archivos de relleno. No separar tipos relacionados solo por imponer un archivo por clase.
- La separación futura de puertos y casos de uso transaccionales es una iniciativa independiente con pruebas de comportamiento; mover carpetas no equivale a completarla.

## Validación

Verificar que los archivos movidos y declaraciones separadas conservan contenido y que la compilación, tests de dominio, PostgreSQL, HTTP y seguridad pasan antes de integrar a develop. No altera el estado de aceptación del MVP.
