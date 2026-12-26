using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;
using Veltrixa.Contracts;

namespace Veltrixa.StandbyService;

public sealed class StandbyPipeWorker : BackgroundService
{
    public const string ServiceName = "VeltrixaStandby";
    private const string DisplayName = "Veltrixa Standby Memory Service";
    private const string HelperFileName = "veltrixa-native.exe";
    private const int RequestLimit = 16;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PurgeTimeout = TimeSpan.FromSeconds(30);

    private readonly ILogger<StandbyPipeWorker> _logger;

    public StandbyPipeWorker(ILogger<StandbyPipeWorker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("{ServiceName} started", DisplayName);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);

                if (!IsLocalClient(pipe.SafePipeHandle))
                {
                    _logger.LogWarning("Rejected a non-local pipe client");
                    await WriteResponseAsync(pipe, "ERR:REMOTE", stoppingToken);
                    continue;
                }

                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                requestTimeout.CancelAfter(RequestTimeout);
                string? request;
                try
                {
                    request = await ReadRequestAsync(pipe, requestTimeout.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    await WriteResponseAsync(pipe, "ERR:TIMEOUT", stoppingToken);
                    continue;
                }

                if (request != StandbyPipeProtocol.PurgeRequest)
                {
                    _logger.LogWarning("Rejected an invalid Standby pipe request");
                    await WriteResponseAsync(pipe, "ERR:INVALID", stoppingToken);
                    continue;
                }

                var response = await PurgeStandbyAsync(stoppingToken);
                await WriteResponseAsync(pipe, response, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Standby pipe communication failed");
                await PauseBeforeRetryAsync(stoppingToken);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError(ex, "Standby pipe access was denied");
                await PauseBeforeRetryAsync(stoppingToken);
            }
            catch (Win32Exception ex)
            {
                _logger.LogError(ex, "Windows rejected a Standby service operation");
                await PauseBeforeRetryAsync(stoppingToken);
            }
        }
        _logger.LogInformation("{ServiceName} stopped", DisplayName);
    }

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            StandbyPipeProtocol.PipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 64,
            outBufferSize: 64,
            security);
    }

    private static async Task<string?> ReadRequestAsync(Stream pipe, CancellationToken cancellationToken)
    {
        var request = new byte[RequestLimit];
        var oneByte = new byte[1];
        var length = 0;
        while (length < request.Length)
        {
            var bytesRead = await pipe.ReadAsync(oneByte.AsMemory(), cancellationToken);
            if (bytesRead == 0) return null;
            if (oneByte[0] == (byte)'\n')
                return Encoding.ASCII.GetString(request, 0, length);
            if (oneByte[0] == (byte)'\r') continue;
            if (oneByte[0] < 0x20 || oneByte[0] > 0x7E) return null;
            request[length++] = oneByte[0];
        }
        return null;
    }

    private static async Task WriteResponseAsync(Stream pipe, string response, CancellationToken cancellationToken)
    {
        var bytes = Encoding.ASCII.GetBytes(response + "\n");
        await pipe.WriteAsync(bytes.AsMemory(), cancellationToken);
        await pipe.FlushAsync(cancellationToken);
    }

    private static async Task PauseBeforeRetryAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private static bool IsLocalClient(SafePipeHandle pipe)
    {
        var computerName = new StringBuilder(256);
        return GetNamedPipeClientComputerName(pipe, computerName, (uint)computerName.Capacity) &&
               string.Equals(computerName.ToString(), Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> PurgeStandbyAsync(CancellationToken stoppingToken)
    {
        var helperPath = Path.Combine(AppContext.BaseDirectory, HelperFileName);
        if (!File.Exists(helperPath))
        {
            _logger.LogError("Native Standby helper is missing at {HelperPath}", helperPath);
            return "ERR:HELPER_MISSING";
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = helperPath,
                ArgumentList = { "purge" },
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            if (process is null) return "ERR:HELPER_START";

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(PurgeTimeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                TerminateHelper(process);
                _logger.LogError("Native Standby helper timed out");
                return "ERR:HELPER_TIMEOUT";
            }
            catch (OperationCanceledException)
            {
                TerminateHelper(process);
                throw;
            }

            return process.ExitCode == 0 ? StandbyPipeProtocol.SuccessResponse : $"ERR:HELPER:{process.ExitCode}";
        }
        catch (Win32Exception ex)
        {
            _logger.LogError(ex, "Could not start the native Standby helper");
            return "ERR:HELPER_START";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Could not start the native Standby helper");
            return "ERR:HELPER_START";
        }
    }

    private void TerminateHelper(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            _logger.LogDebug("Native Standby helper exited before termination was needed");
        }
        catch (Win32Exception ex)
        {
            _logger.LogError(ex, "Could not terminate the native Standby helper");
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetNamedPipeClientComputerNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientComputerName(
        SafePipeHandle pipe,
        StringBuilder clientComputerName,
        uint maxLength);
}
