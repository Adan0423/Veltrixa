namespace Veltrixa.Services;

public static class LoggingService
{
    private static readonly object Sync = new();
    private static readonly string DirectoryPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Veltrixa");
    private static readonly string LogPath = Path.Combine(DirectoryPath, "veltrixa.log");

    public static void Write(string category, Exception exception)
    {
        Write(category, exception.ToString());
    }

    public static void Write(string category, string message)
    {
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                File.AppendAllText(LogPath,
                    $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] [{category}] {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never prevent the application from continuing or closing.
            }
        }
    }
}
