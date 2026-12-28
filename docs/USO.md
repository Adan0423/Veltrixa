# Guía de uso de Veltrixa

[Volver al README](../README.md) · [Descargar la última versión](https://github.com/Adan0423/Veltrixa/releases/latest)

## Usar el widget

Al abrir Veltrixa, el widget muestra la **RAM en uso** y la **caché Standby**. La barra inferior indica el porcentaje de memoria utilizada.

| Para… | Haz esto |
| --- | --- |
| Mover el widget | Arrastra el icono del extremo izquierdo. |
| Ver más detalles | Haz clic en el centro del widget. |
| Abrir el panel | Haz clic derecho y elige **Resumen**, **Hardware** o **Procesos**. |
| Liberar la caché | Haz clic derecho y selecciona **Liberar caché Standby**. |
| Salir de Veltrixa | Haz clic derecho en el widget y selecciona **Cerrar**. |

## Averiguar qué consume la RAM

1. Abre **Resumen** y comprueba cuánta memoria queda **Disponible**. Windows incluye la caché Standby en esa cifra, así que no la sumes de nuevo.
2. Abre **Procesos**. Los primeros elementos de la lista son los que más RAM utilizan.
3. Escribe el nombre de una aplicación en el buscador. Si hay varios procesos con el mismo nombre, usa el PID para identificar uno concreto.

La opción **Liberar** vacía la caché Standby. Las aplicaciones abiertas conservan la memoria que están usando. Es normal que la caché vuelva a crecer a medida que usas el equipo.

## Ajustar el panel

Elige **Sistema** para seguir el tema de Windows o selecciona **Claro** u **Oscuro**. Si prefieres actualizar las mediciones con menos frecuencia, cambia de **Normal** a **Ahorro**. Veltrixa guarda las preferencias en `%LOCALAPPDATA%\Veltrixa\settings.json`.

## Resolver dudas frecuentes

**¿Por qué faltan algunas temperaturas o velocidades de ventilador?**

Los sensores disponibles dependen del equipo. Un guion indica que Veltrixa no obtuvo una lectura.

**¿Por qué Windows pide permisos al liberar la caché?**

Si usas la versión portable sin el servicio instalado, Windows pide autorización para cada limpieza. Para registrar el servicio, ejecuta el instalador completo de la última versión.

**¿Cómo compruebo si el servicio funciona?**

Abre PowerShell y ejecuta este comando con Veltrixa abierta. Luego cierra la última instancia, espera unos segundos y repítelo.

```powershell
Get-Service -Name VeltrixaStandby | Select-Object Status, StartType
```

Con la instalación completa, el estado pasa de `Running` a `Stopped`. El tipo de inicio permanece en `Manual`. Minimizar el widget mantiene la app abierta.

Si el problema continúa, [abre una incidencia](https://github.com/Adan0423/Veltrixa/issues/new) con la versión de Veltrixa, la versión de Windows, los pasos para reproducirlo y el mensaje de error. Oculta los datos personales antes de adjuntar capturas.
