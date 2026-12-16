# Paquetes transitivos vulnerables (AB#101733) · diseño corto

Fecha: 2026-12-16 · Línea: core · Rama: `chore/101733-paquetes-transitivos-vulnerables` · Tamaño: cambio pequeño (`.csproj` y, desde la implementación, 17 ficheros de test de Admin por la migración a `bunit` 2.x)

## Problema

`dotnet list package --vulnerable --include-transitive` marca paquetes transitivos vulnerables que el build no avisa. El análisis completo (qué paquete directo arrastra cada uno y en qué proyectos) está en la descripción de AB#101733. Resumen:

- Casi todo sale de EF Core 8.0.1 en `DocumentIA.Data`, que arrastra `Microsoft.Data.SqlClient` 5.1.1 y con él `Azure.Identity` 1.7.0, IdentityModel 6.24.0 y `System.Formats.Asn1` 5.0.0; además `Microsoft.Extensions.Caching.Memory` 8.0.0 y `System.Text.Json` 8.0.0.
- `DocumentIA.Functions` está limpio: declara como directos SqlClient 5.2.0, Azure.Identity 1.21.0 e IdentityModel 8.19.1. De lo desplegado, las versiones vulnerables solo se ejecutan en el Admin.
- En tests: `AngleSharp` 1.2.0 (por `bunit`), `System.Text.Json` 6.0.0 (por `Microsoft.Playwright` 1.44.0) y `System.Net.Http` y `System.Text.RegularExpressions` 4.3.0 (por `xunit` 2.5.x en AssetResolver.Tests).

## Cambios

Versiones comprobadas en nuget.org el 2026-12-16.

| Proyecto | Cambio | Motivo |
|---|---|---|
| `DocumentIA.Data` | Los cuatro paquetes `Microsoft.EntityFrameworkCore*` de 8.0.1 a 8.0.34 | 8.0.34 depende de Caching.Memory 8.0.1, `System.Formats.Asn1` 8.0.2 y SqlClient 5.1.9 |
| `DocumentIA.Data` | Nuevo `Microsoft.Data.SqlClient` 5.2.0 | La versión que Functions ya ejecuta en DEV, PRE y PRO |
| `DocumentIA.Data` | Nuevo `Azure.Identity` 1.17.2 | SqlClient 5.2.0 pide 1.10.3, todavía con aviso. No vale la 1.21.0 de Functions: desde la 1.18.0 arrastra `Microsoft.Extensions.*` 10.0.3 y rompe la restauración de Core y Plugins (NU1605); la 1.17.2 es la más alta que no lo hace |
| `DocumentIA.Functions` | `Microsoft.EntityFrameworkCore.Design` e `InMemory` de 8.0.1 a 8.0.34 | Misma versión de EF en toda la solución |
| `DocumentIA.Tests.Unit` | `Microsoft.EntityFrameworkCore.Sqlite` de 8.0.1 a 8.0.34 | Ídem |
| `DocumentIA.Tests.Admin` | `bunit` de 1.38.5 a 2.15.2, con los tests adaptados a su API | `bunit` 1.x no funciona con `AngleSharp` 1.5.0, la primera versión sin aviso; `bunit` 2.15.2 pide `AngleSharp` 1.10.1 |
| `DocumentIA.Tests.E2E` | Nuevo `System.Text.Json` 10.0.16 (la de Core) | Evita subir Playwright, que obligaría a reinstalar navegadores |
| `DocumentIA.AssetResolver.Tests` | `xunit` de `2.5.*` a 2.9.2 | Como el resto de proyectos de test, que salen limpios |

Los fijados de SqlClient, Azure.Identity e IdentityModel se mantienen en Functions tal cual: Functions no cambia de versiones salvo el parche de EF.

Si con estos cambios el listado sigue marcando algo (por ejemplo `System.Text.Json` 8.0.x en Data o IdentityModel), se añade el fijado mínimo en el proyecto que lo arrastra y se anota en el commit.

## Fuera de alcance

- Gestión central de paquetes (`Directory.Packages.props`).
- Subir EF Core de versión mayor o `Microsoft.Playwright`. (`bunit` salió de esta lista durante la implementación.)
- Los comodines `8.*` de `DocumentIA.AssetResolver` (hoy resuelven a versiones sin aviso).

## Riesgos

- **Admin**: cambia de SqlClient 5.1.1 a 5.2.0 y de Azure.Identity 1.7.0 a 1.21.0. Afecta a la conexión a SQL con identidad. Los tests no lo cubren: hay que probarlo desplegado en DEV.
- **Functions**: 33 parches de EF Core 8.0.x de golpe. Mismo proveedor y mismo SqlClient; riesgo bajo, cubierto por Tests.Unit y por la validación en DEV.
- **Tests.Admin**: `bunit` 1.38.5 con un `AngleSharp` más nuevo que el que declara. Si los 246 tests no pasan, se prueba la siguiente versión sin aviso o se sube `bunit` a 1.40.0 con el mismo fijado.
- **Avisos nuevos**: una versión declarada por debajo de la que pide otro paquete da NU1605 o NU1608. El build tiene que seguir a cero.

## Verificación

En local, de uno en uno:

1. `dotnet list src/backend/DocumentIA.sln package --vulnerable --include-transitive` y lo mismo en `src/plugins/DocumentIA.AssetResolver.Tests`: sin paquetes vulnerables.
2. `dotnet build src/backend/DocumentIA.sln`: 0 avisos.
3. Tests Unit (1708), Admin (246) y AssetResolver (14) en verde.
4. `dotnet format src/backend/DocumentIA.sln --verify-no-changes`: limpio.

En DEV, tras integrar y con sí explícito a los despliegues (pipelines de Functions y de Admin): el Admin abre el Monitor y lee de SQL; una ejecución de Functions persiste en SQL.

## Impacto documental

- Técnica: ninguno previsto; se revisa si `docs/03_DISENO_TECNICO_DETALLADO.md` o el README citan versiones de EF Core o SqlClient y se corrigen en el mismo commit.
- Funcional, Arquitectura, Explotación: ninguno; sin cambio de comportamiento, de infraestructura ni de operación. Sin ADR: no se cambia de librería, solo de versión.

## Estado de la task al terminar

Con la verificación local, AB#101733 queda con el «Hecho cuando» cumplido. La prueba en DEV del Admin queda como pendiente ligado al siguiente despliegue.

## Resultado de la implementación (2026-12-16)

- `Azure.Identity` queda en 1.17.2 en Data, no en 1.21.0 (motivo en la tabla). Functions sigue resolviendo su 1.21.0; el Admin pasa a 1.17.2 con Azure.Core 1.50.0 y mantiene `Microsoft.Extensions.*` en 8.0.x.
- `AngleSharp` no se puede fijar con `bunit` 1.x: con la 1.5.0, 7 de los 246 tests de Admin fallan con `MissingMethodException` en `Bunit.RefreshableElementCollection.get_Item`, porque `bunit` 1.x está compilado contra `AngleSharp` 1.2.0. Por decisión del usuario se migra `bunit` a 2.15.2 dentro de esta task. Cambios en los tests, todos mecánicos: `TestContext` pasa a `BunitContext`, `RenderComponent<T>` a `Render<T>`, `SetParametersAndRender` a `Render`, `IRenderedFragment` a `IRenderedComponent<T>` y `DisposeComponents()` a `await DisposeComponentsAsync()`. La carpeta `Wizard/`, excluida de la compilación, no se toca.
- Verificado en local: listado de vulnerables vacío en los nueve proyectos de la solución y en `DocumentIA.AssetResolver.Tests`; build 0 avisos y 0 errores; Unit 1708/1708, Admin 246/246, AssetResolver 14/14; formato limpio.
