using System.Diagnostics;
using Veltrixa.Models;

namespace Veltrixa.Services;

public sealed class ProcessMemoryService
{
    public IReadOnlyList<ProcessMemoryItem> ReadProcesses()
    {
        // Only query responsiveness for the leading rows.
        var candidates = new List<(Process Process, string Name, long WorkingSet, long PrivateMemory)>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var rawName = process.ProcessName;
                var name = string.IsNullOrWhiteSpace(rawName)
                    ? "Sistema"
                    : (rawName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? rawName : rawName + ".exe");

                candidates.Add((process, name, process.WorkingSet64, process.PrivateMemorySize64));
                continue;
            }
            catch
            {
                // Procesos del sistema protegidos por Windows (System, Registry, etc.) se omiten de forma segura.
            }
            process.Dispose();
        }

        var result = new List<ProcessMemoryItem>(candidates.Count);
        foreach (var candidate in candidates.OrderByDescending(p => p.WorkingSet))
        {
            try
            {
                result.Add(new ProcessMemoryItem(
                    candidate.Process.Id,
                    candidate.Name,
                    candidate.WorkingSet,
                    candidate.PrivateMemory,
                    result.Count >= 30 ? "—" : candidate.Process.Responding ? "Activo" : "Sin responder"));
            }
            catch
            {
                // A process may exit between enumeration and inspection.
            }
            finally
            {
                candidate.Process.Dispose();
            }
        }

        return result;
    }

    public static ProcessMemoryItem[] SelectRows(IReadOnlyList<ProcessMemoryItem> processes, string filter)
    {
        filter = filter.Trim();
        if (filter.Length == 0) return processes.Take(30).ToArray();
        return processes.Where(p => p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            p.Pid.ToString().Contains(filter, StringComparison.Ordinal)).ToArray();
    }
}
