using System.IO.Pipes;
using System.Text;
using Veltrixa.Contracts;

namespace Veltrixa.Services;

internal static class LocalServiceClient
{
    internal static string? Request(string command, int connectMs = 5000, int responseMs = 35000)
    {
        using var pipe = new NamedPipeClientStream(
            ".",
            StandbyPipeProtocol.PipeName,
            StandbyPipeProtocol.ClientAccess,
            PipeOptions.Asynchronous,
            System.Security.Principal.TokenImpersonationLevel.Identification,
            HandleInheritability.None);
        pipe.Connect(connectMs);

        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 128, leaveOpen: true);
        using var reader = new StreamReader(pipe, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, 128, leaveOpen: true);
        writer.WriteLine(command);
        writer.Flush();

        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(responseMs));
        try
        {
            return reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException("The Standby service response timed out.");
        }
    }
}
