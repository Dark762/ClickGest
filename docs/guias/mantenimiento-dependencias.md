# Mantenimiento de dependencias

## Una sola fuente de versiones

Se utiliza Central Package Management de NuGet: `Directory.Packages.props` en la raíz de la solución. Cada proyecto conserva sus referencias directas y metadatos (por ejemplo `PrivateAssets`), pero no declara versiones localmente. No se permite `VersionOverride`. No se activa el pinning transitivo global; los pins de seguridad explícitos, como YamlDotNet, se conservan. Los SDK, workloads y herramientas externas siguen gestionándose por su propio mecanismo (`global.json`, MAUI, SDK de Aspire, Docker y GitHub Actions).

Ejemplo para una versión ya aprobada (no instalar el paquete en proyectos que no lo necesitan):

```xml
<!-- Directory.Packages.props -->
<PackageVersion Include="MudBlazor" Version="9.17.0" />
<!-- Proyecto que ya consume el paquete -->
<PackageReference Include="MudBlazor" />
```

Al modificar la versión central de MudBlazor, se actualizan App.Shared, App.Web.Client y ClickGest.App.Native juntos. No degradar referencias para resolver NU1605. Las versiones no incluidas en la actualización permanecen intactas.

## Dependabot

`.github/dependabot.yml` usa la raíz de la solución para NuGet y mantiene la revisión semanal. Las actualizaciones minor/patch se agrupan por .NET, MudBlazor, validación, pruebas y backend. Los saltos mayores quedan fuera de esos grupos; las actualizaciones de seguridad no se ignoran ni se agrupan con el mantenimiento ordinario. La configuración no activa ni desactiva por sí sola las alertas o security updates del repositorio: confirmar esas opciones en GitHub. Docker y Actions tienen sus propios límites. No aprobar automáticamente dependencias: revisar notas de versión, avisos de seguridad, parches y checks; un PR obsoleto se cierra únicamente cuando esté cubierto por un reemplazo verificable.

## Procedimiento de revisión

1. Trabajar desde develop actualizado en una rama de mantenimiento.
2. Revisar la propuesta y los cambios de API; mantener alineadas librerías relacionadas. Saltos mayores (por ejemplo KubernetesClient 19 → 21) se evalúan en una entrega separada, incluyendo compatibilidad del despliegue y pins de seguridad.
3. Ejecutar desde la raíz con el SDK seleccionado por global.json:

```powershell
dotnet restore ClickGest.API/ClickGest.API.csproj
dotnet build ClickGest.API/ClickGest.API.csproj -c Release
dotnet build App/App.Web/App.Web.csproj -c Release
dotnet test ClickGest.Application.UnitTests/ClickGest.Application.UnitTests.csproj -c Release
dotnet list ClickGest.API/ClickGest.API.csproj package --vulnerable --include-transitive
```

4. CI ejecuta además integración PostgreSQL, pruebas funcionales HTTP, escaneo de secretos y build/publish de contenedores. Security ejecuta CodeQL y Trivy. NuGetAudit mantiene su configuración vigente.
5. Native test installers debe comprobar APK Android y MSIX Windows también cuando cambie el archivo central. La API Docker copia Directory.Packages.props antes de restaurar; mantener esa copia al editar el Dockerfile.
6. Verificar manualmente login y hashes existentes, invitaciones, validación, tabla, formularios, diálogos, tema claro/oscuro y flujos operativos en web; instalar y abrir MAUI en dispositivos. Una compilación correcta no demuestra compatibilidad visual ni una actualización física sin pérdida de datos.
7. Fusionar cuando pasen los checks requeridos por develop y se hayan revisado los cambios. No desactivar las protecciones para forzar el merge. Los cambios de dependencias no implican migraciones de base de datos salvo que se documenten explícitamente.

Referencias: [Central Package Management](https://learn.microsoft.com/nuget/consume-packages/central-package-management), [opciones Dependabot](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference).
