using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Hosting;

namespace Veltrixa.StandbyService;

// Windows signals process exit even when "End task" skips all app cleanup.
internal sealed class AppLifetimeWorker(IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Allow a quick relaunch or a second Windows session to take over.
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            var apps = Process.GetProcessesByName("Veltrixa");
            if (apps.Length == 0)
            {
                lifetime.StopApplication();
                return;
            }

            try
            {
                // Recheck all sessions when this instance exits. No polling while open.
                await apps[0].WaitForExitAsync(stoppingToken);
            }
            catch (InvalidOperationException)
            {
                // The process exited before we could register the wait.
            }
            catch (Win32Exception)
            {
                // A process handle may be unavailable during session teardown.
            }
            finally
            {
                foreach (var app in apps) app.Dispose();
            }
        }
    }
}
