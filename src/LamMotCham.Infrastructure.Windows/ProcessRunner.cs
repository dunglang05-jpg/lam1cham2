using System.Diagnostics;
using System.Text;

namespace LamMotCham.Infrastructure.Windows;

public sealed record ProcessOutcome(int ExitCode, string Output, string Error)
{
    public bool Success => ExitCode == 0;
    public string Summary => string.IsNullOrWhiteSpace(Error) ? Output.Trim() : Error.Trim();
}

public static class ProcessRunner
{
    // Read-only calls may time out and be terminated. Mutating commands deliberately
    // complete before the next operation; never kill a live disk resize or installer.
    public static async Task<ProcessOutcome> RunAsync(string exe, IEnumerable<string> args, TimeSpan? readOnlyTimeout = null)
    {
        using var process = new Process { StartInfo = new()
        {
            FileName = exe, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        }};
        foreach (var arg in args) process.StartInfo.ArgumentList.Add(arg);
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (readOnlyTimeout is TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            try { await process.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                await process.WaitForExitAsync();
                return new(-1, "", "Quá thời gian kiểm tra.");
            }
        }
        else await process.WaitForExitAsync();
        string output = await stdout, error = await stderr;
        return new(process.ExitCode, output, error);
    }

    public static Task<ProcessOutcome> PowerShellAsync(string script, bool readOnly = true)
    {
        string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        string wrapper = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8; " + script;
        return RunAsync(executable, ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapper))],
            readOnly ? TimeSpan.FromSeconds(45) : null);
    }
}
