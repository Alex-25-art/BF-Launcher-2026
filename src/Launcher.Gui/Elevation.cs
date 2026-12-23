using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Launcher.Core;

namespace Launcher.Gui;

internal static class Elevation
{
    public const string CancelledMessage = "cancelled";

    public static async Task<OperationResult> RunTaskAsync(string task, string root = "", int pid = 0, string service = "")
    {
        var exe = Environment.ProcessPath ?? "";
        if (string.IsNullOrEmpty(exe)) return OperationResult.Failure("executable path not found");
        var resultFile = Path.Combine(Path.GetTempPath(), "bf-launcher-elevated-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            };
            psi.ArgumentList.Add("--task");
            psi.ArgumentList.Add(task);
            if (!string.IsNullOrWhiteSpace(root))
            {
                psi.ArgumentList.Add("--root");
                psi.ArgumentList.Add(root);
            }
            if (pid > 0)
            {
                psi.ArgumentList.Add("--pid");
                psi.ArgumentList.Add(pid.ToString());
            }
            if (!string.IsNullOrWhiteSpace(service))
            {
                psi.ArgumentList.Add("--service");
                psi.ArgumentList.Add(service);
            }
            psi.ArgumentList.Add("--result");
            psi.ArgumentList.Add(resultFile);

            Process? process;
            try
            {
                process = Process.Start(psi);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return OperationResult.Failure(CancelledMessage);
            }
            if (process is null) return OperationResult.Failure("process did not start");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return OperationResult.Failure("timeout");
            }

            if (File.Exists(resultFile))
            {
                try
                {
                    using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(resultFile).ConfigureAwait(false));
                    var ok = doc.RootElement.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
                    var message = doc.RootElement.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String
                        ? msgEl.GetString() ?? ""
                        : "";
                    return ok ? OperationResult.Success(message) : OperationResult.Failure(message);
                }
                catch
                {
                }
            }
            return process.ExitCode == 0
                ? OperationResult.Success("")
                : OperationResult.Failure("exit code " + process.ExitCode);
        }
        finally
        {
            try
            {
                if (File.Exists(resultFile)) File.Delete(resultFile);
            }
            catch
            {
            }
        }
    }
}
