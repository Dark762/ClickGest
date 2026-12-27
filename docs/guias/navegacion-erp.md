# Navegación del ERP

Las páginas privadas del espacio de trabajo comparten WorkspaceLayout: inicio compacto, menú lateral plegable en escritorio, menú móvil y cabecera con empresa actual, apariencia y cuenta. El selector de empresa dirige a Mis empresas y conserva el flujo existente de cambio de sesión. El catálogo permite acceder a productos y categorías; los módulos aún no implementados no aparecen.

La visibilidad utiliza permisos de la sesión recibidos de la API. El layout consulta /api/auth/me al entrar y al navegar (intervalo mínimo de 20 segundos), y permite actualizar el acceso manualmente desde el menú de cuenta. La sesión revocada se limpia; una pérdida temporal de conectividad no concede permisos ni revoca por sí sola la sesión. La autorización del servidor sigue siendo obligatoria para las operaciones. El panel SaaS requiere la política de plataforma existente y no aparece en sesiones de empresa.

Si Catálogo no aparece para un propietario o administrador autorizado, comprobar que la migración 0016_catalog.sql ha sido aplicada y que el perfil tiene catalog.read, y actualizar el acceso. No se asignan permisos desde la interfaz.

Mantener la preferencia de apariencia por plataforma y el indicador de sincronización existente. La capacidad offline comercial sigue pendiente conforme al backlog de Fase 02; los indicadores de conectividad no implican disponibilidad offline de productos.
