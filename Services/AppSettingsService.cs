using System.Text.Json;

namespace Veltrixa.Services;

public sealed class AppSettings
{
    public bool PowerSaving { get; set; }
    public bool CompactLayoutInitialized { get; set; }
    public string Theme { get; set; } = "Default";
    public int WidgetX { get; set; } = -1;
    public int WidgetY { get; set; } = -1;
    public int DashboardWidth { get; set; }
    public int DashboardHeight { get; set; }
}

public sealed class AppSettingsService
{
    public static AppSettingsService Current { get; } = new();
    private readonly object _sync = new();
    private readonly string _path;

    public AppSettings Values { get; private set; }

    private AppSettingsService()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Veltrixa");
        _path = Path.Combine(root, "settings.json");
        Values = Load();
    }

    public void Save()
    {
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var json = JsonSerializer.Serialize(Values, new JsonSerializerOptions { WriteIndented = true });
                var temp = _path + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LoggingService.Write("Settings", ex);
            }
        }
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return new AppSettings();
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }
}
