namespace Veltrixa.Contracts;

public static class StandbyPipeProtocol
{
    public const string ServiceName = "VeltrixaStandby";
    public const string HelperFileName = "veltrixa-native.exe";
    public const string HelperArgument = "purge";
    public const System.IO.Pipes.PipeAccessRights ClientAccess = System.IO.Pipes.PipeAccessRights.ReadWrite;
    public const string PipeName = "Veltrixa.Standby.v1";
    public const string SensorsRequest = "SENSORS";
    public static bool IsAcer => string.Equals(
        Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS",
            "SystemManufacturer", null)?.ToString()?.Trim(), "Acer", StringComparison.OrdinalIgnoreCase);
    public const string PurgeRequest = "PURGE";
    public const string SuccessResponse = "OK";

    public static string HelperError(int code) => code switch
    {
        1300 or 1314 or unchecked((int)0xC0000061) =>
            "Windows no concedió el privilegio de limpieza de Standby.",
        5 or unchecked((int)0xC0000022) => "Windows denegó la limpieza de Standby.",
        < 0 => $"Windows rechazó la limpieza (NTSTATUS 0x{code:X8}).",
        _ => $"No se pudo limpiar Standby (código {code})."
    };
}
