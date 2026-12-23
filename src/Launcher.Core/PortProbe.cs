using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Launcher.Core;

public static class PortProbe
{
    public static bool IsOpen(int port, int timeoutMs = 200)
    {
        if (port <= 0) return false;
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            var task = client.ConnectAsync(IPAddress.Loopback, port, cts.Token).AsTask();
            if (!task.Wait(timeoutMs))
            {
                try { cts.Cancel(); } catch { }
                _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                return false;
            }
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Таблица прослушиваемых TCP-портов и PID процессов (один вызов netstat).</summary>
    public static Dictionary<int, int> GetListeningPids()
    {
        var result = new Dictionary<int, int>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netstat.exe",
                Arguments = "-ano -p tcp",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            using var process = Process.Start(psi);
            if (process is null) return result;
            string? line;
            while ((line = process.StandardOutput.ReadLine()) is not null)
            {
                if (!line.Contains("LISTENING", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                var local = parts[1];
                var colon = local.LastIndexOf(':');
                if (colon < 0) continue;
                if (!int.TryParse(local.Substring(colon + 1), out var port)) continue;
                if (!int.TryParse(parts[^1], out var pid)) continue;
                if (!result.ContainsKey(port)) result[port] = pid;
            }
            process.WaitForExit(3000);
        }
        catch
        {
            // нет netstat или доступ запрещён — работаем без карты портов
        }
        return result;
    }

    public static Dictionary<int, int> GetUdpListeningPids()
    {
        var result = new Dictionary<int, int>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netstat.exe",
                Arguments = "-ano -p udp",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            using var process = Process.Start(psi);
            if (process is null) return result;
            string? line;
            while ((line = process.StandardOutput.ReadLine()) is not null)
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4) continue;
                if (!parts[0].Equals("UDP", StringComparison.OrdinalIgnoreCase)) continue;
                var local = parts[1];
                var colon = local.LastIndexOf(':');
                if (colon < 0) continue;
                if (!int.TryParse(local.Substring(colon + 1), out var port)) continue;
                if (!int.TryParse(parts[^1], out var pid)) continue;
                if (!result.ContainsKey(port)) result[port] = pid;
            }
            process.WaitForExit(3000);
        }
        catch
        {
            // нет netstat или доступ запрещён — работаем без карты UDP-портов
        }
        return result;
    }
}
