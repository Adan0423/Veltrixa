# <img src="Assets/Veltrixa-ardilla-RAM.png" alt="Ardilla con el icono de Veltrixa" width="72" align="center"> Veltrixa

> Monitor ligero de memoria y hardware para Windows, con panel e isla flotante.

[![Windows 10 2004+](https://img.shields.io/badge/Windows-10%202004%2B-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![.NET 9](https://img.shields.io/badge/.NET-9-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![WinUI 3](https://img.shields.io/badge/UI-WinUI%203-00A4EF?logo=microsoft&logoColor=white)](https://learn.microsoft.com/windows/apps/winui/winui3/)
[![C#](https://img.shields.io/badge/C%23-512BD4?logo=csharp&logoColor=white)](https://dotnet.microsoft.com/languages/csharp)
[![XAML](https://img.shields.io/badge/XAML-0C54C2?logo=microsoft&logoColor=white)](https://learn.microsoft.com/windows/apps/winui/)
[![Rust](https://img.shields.io/badge/Rust-000000?logo=rust&logoColor=white)](https://www.rust-lang.org/)
[![PowerShell](https://img.shields.io/badge/PowerShell-5391FE?logo=powershell&logoColor=white)](https://learn.microsoft.com/powershell/)

El monitoreo y la limpieza funcionan localmente, incluso sin internet. Al abrir el panel por primera vez en la sesión, la aplicación consulta la última versión publicada en GitHub para avisar en el panel si hay una actualización. No envía las mediciones ni descarga actualizaciones.

## ✨ Funciones

- 🧠 RAM en uso, disponible y caché Standby.
- 🌡️ Sensores de CPU/GPU y procesos.
- El perfil Normal actualiza RAM, sensores y procesos cada 2, 3 y 5 segundos. Ahorro usa 5, 10 y 15 segundos.
- 🪟 Panel y widget flotante compacto, con temas claro y oscuro.
- 🧹 Liberación manual de Standby; nunca se limpia automáticamente.

## 🧰 Stack

| Área | Tecnología |
| --- | --- |
| App | C# · .NET 9 · WinUI 3 · MVVM |
| Hardware | LibreHardwareMonitor · APIs de Windows |
| Limpieza | Servicio Windows · Named Pipe local · helper Rust |
| Distribución | Windows x64 · Inno Setup 6 |

## 🚀 Compilar y probar

Requiere Windows x64, .NET SDK 9 y Rust/Cargo.

```powershell
dotnet build .\Veltrixa.sln -c Release -p:Platform=x64
dotnet test .\Veltrixa.sln -c Release -p:Platform=x64
cargo test --manifest-path .\native\Cargo.toml --target x86_64-pc-windows-msvc
```

## 📦 Publicar

```powershell
.\build_installer.ps1
```

Genera el portable y, si está instalado Inno Setup 6, el instalador en `dist/`.
El instalador solicita permisos de administrador para registrar el servicio una sola vez. El servicio queda en modo manual y Veltrixa lo inicia en segundo plano al abrirse. El servicio se detiene al cerrar la última instancia de Veltrixa, incluso si usas «Finalizar tarea». Si instalaste una versión anterior, ejecuta el nuevo instalador una vez para actualizar los permisos de inicio. Veltrixa sigue ejecutándose como usuario normal; con el servicio instalado, limpiar no vuelve a mostrar UAC ni abre una terminal. Si el servicio no está instalado (por ejemplo, en el portable), Windows solicita UAC para esa limpieza.

> ℹ️ Standby es memoria reutilizable y ya forma parte de la memoria disponible. Su tamaño no indica por sí solo un problema.
