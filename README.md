# <img src="Assets/Veltrixa-ardilla-RAM.png" alt="Ardilla con el icono de Veltrixa" width="72" align="center"> Veltrixa

**Monitor de RAM y hardware para Windows.** Consulta la memoria en uso desde un widget flotante, identifica qué procesos consumen más RAM y libera la caché Standby cuando lo necesites.

[![Descargar para Windows x64](https://img.shields.io/badge/Descargar-Windows_x64-087F78?style=for-the-badge)](https://github.com/Adan0423/Veltrixa/releases/latest)
[![Última versión](https://img.shields.io/github/v/release/Adan0423/Veltrixa?label=Versi%C3%B3n&color=7041C6&style=for-the-badge)](https://github.com/Adan0423/Veltrixa/releases)
[![Compilación y pruebas](https://github.com/Adan0423/Veltrixa/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Adan0423/Veltrixa/actions/workflows/ci.yml)

Compatible con **Windows 10 versión 2004 o posterior y Windows 11**, en equipos x64.

[Guía de uso](docs/USO.md) · [Historial de versiones](https://github.com/Adan0423/Veltrixa/releases) · [Reportar un problema](https://github.com/Adan0423/Veltrixa/issues/new)

[Licencia](LICENSE) · [Cómo colaborar](CONTRIBUTING.md) · [Seguridad](SECURITY.md)

## <img src="docs/icons/monitor.svg" width="28" align="center" alt=""> Primeros pasos

Descarga el instalador `.exe` de la [última versión](https://github.com/Adan0423/Veltrixa/releases/latest) y ejecútalo. Windows solicitará permisos de administrador para registrar el servicio. Después puedes abrir Veltrixa como usuario normal.

Haz clic en el centro del widget para ampliarlo o **haz clic derecho** para ir directamente a una sección.

| Sección | Qué puedes consultar |
| :--- | :--- |
| **Resumen** | RAM instalada, en uso y disponible. Desde aquí también puedes liberar la caché Standby. |
| **Hardware** | Carga y temperatura de CPU y GPU, ventiladores, batería y disco del sistema, según los sensores disponibles. |
| **Procesos** | Consumo de RAM por proceso, ordenado de mayor a menor. Busca por nombre o PID. |

> [!TIP]
> Windows ya cuenta la caché Standby como memoria disponible. Una cifra alta por sí sola no indica que falte RAM. Veltrixa solo vacía esa caché cuando pulsas **Liberar**.

<details>
<summary><strong>Temas y frecuencia de actualización</strong></summary>

Puedes elegir **Sistema**, **Claro** u **Oscuro**. El perfil **Ahorro** reduce la frecuencia de las consultas.

| Perfil | RAM | Sensores | Procesos |
| :--- | ---: | ---: | ---: |
| Normal | 2 s | 3 s | 5 s |
| Ahorro | 5 s | 10 s | 15 s |

</details>

## <img src="docs/icons/shield.svg" width="28" align="center" alt=""> Privacidad y permisos

- **Datos locales.** El monitoreo y la limpieza funcionan sin conexión. Al abrir el panel por primera vez en cada sesión, Veltrixa consulta GitHub para avisarte si hay una versión nueva. Las mediciones se quedan en tu equipo.
- **Servicio de Windows.** `VeltrixaStandby` se inicia al abrir la app y se detiene al cerrar la última instancia, incluso si usas **Finalizar tarea**. Su inicio permanece en modo manual.
- **Versión portable.** Si el servicio no está instalado, Windows pide autorización cada vez que solicitas liberar la caché. Con el servicio instalado, puedes hacerlo sin volver a aceptar el aviso.

## <img src="docs/icons/layers.svg" width="28" align="center" alt=""> Lenguajes y tecnologías

[![C#](docs/icons/csharp.svg)](Services/) [![XAML](docs/icons/xaml.svg)](Views/WidgetWindow.xaml) [![Rust](docs/icons/rust.svg)](native/src/) [![PowerShell](docs/icons/powershell.svg)](build_installer.ps1) [![Pascal Script](docs/icons/pascal.svg)](installer.iss)

| Componente | Lenguajes y herramientas | Función |
| :--- | :--- | :--- |
| [Interfaz](Views/) | **C# · XAML** · .NET 9 · WinUI 3 | Panel y widget ampliado con MVVM y CommunityToolkit.Mvvm. |
| [Widget compacto](native/src/widget.rs) | **Rust** · Win32 · GDI | Dibuja la vista compacta y procesa los clics antes de cargar WinUI. |
| [Monitoreo](Services/) | **C#** · LibreHardwareMonitor · API de Windows | Lee los contadores de memoria, los sensores y el consumo por proceso. |
| [Servicio](service/) | **C#** · .NET Worker · Named Pipes | Recibe solicitudes locales y ejecuta la limpieza mediante un [componente en Rust](native/src/main.rs). |
| [Distribución](build_installer.ps1) | **PowerShell** · **Pascal Script** · Inno Setup 6 | Genera el ZIP portable y el instalador para Windows x64. |
| [Pruebas](.github/workflows/ci.yml) | xUnit · Cargo · GitHub Actions | Compila la solución y ejecuta las pruebas de C# y Rust en Windows. |

## <img src="docs/icons/terminal.svg" width="28" align="center" alt=""> Compilar y probar

Necesitas Windows x64, el SDK de .NET 9 y Rust con Cargo, las herramientas de compilación de MSVC y el SDK de Windows.

```powershell
rustup target add x86_64-pc-windows-msvc
dotnet build .\Veltrixa.sln -c Release -p:Platform=x64
dotnet test .\Tests\Veltrixa.Tests.csproj -c Release -p:Platform=x64 --no-build
cargo test --manifest-path .\native\Cargo.toml --target x86_64-pc-windows-msvc
```

### Generar paquetes

```powershell
.\build_installer.ps1
```

El script guarda el ZIP portable en `dist/`. Si encuentra Inno Setup 6, también genera el instalador. Usa `-SkipInstaller` para crear solo el ZIP o `-InstallerOnly` para crear solo el instalador.

## Colaboración

[Adan0423](https://github.com/Adan0423) mantiene Veltrixa y revisa las propuestas que llegan al repositorio oficial. Consulta la [guía de contribución](CONTRIBUTING.md) y el [código de conducta](CODE_OF_CONDUCT.md) antes de enviar un cambio.

Si detectas una vulnerabilidad, [repórtala en privado](SECURITY.md).

## Licencia

Veltrixa se distribuye bajo la [Sustainable Use License 1.0](LICENSE). Puedes usarla y modificarla gratis para uso personal, fines no comerciales y operaciones internas de tu empresa.

- **Compartir copias.** Solo puedes distribuirlas gratis y con fines no comerciales. Incluye la licencia, conserva los avisos originales e identifica claramente cualquier modificación.
- **Venta e integración.** La licencia no permite vender Veltrixa, cobrar por distribuirla ni ofrecerla como parte de un producto de pago.
- **Colaboración voluntaria.** Puedes mantener tus cambios en privado. Si quieres proponerlos para la versión oficial, envía un [pull request](CONTRIBUTING.md).

Los componentes de terceros conservan sus propias licencias. La licencia no concede derechos para presentar otros proyectos con el nombre, el icono o la mascota de Veltrixa.
