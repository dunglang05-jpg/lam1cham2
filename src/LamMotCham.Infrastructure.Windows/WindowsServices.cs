using System.Text.Json;
using LamMotCham.Application;
using Microsoft.Win32;
using System.Security.Principal;

namespace LamMotCham.Infrastructure.Windows;

public sealed class WindowsDeviceInfoProvider : IDeviceInfoProvider
{
    public DeviceSnapshot Capture()
    {
        string name = "Windows";
        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var build = cv?.GetValue("CurrentBuildNumber")?.ToString();
            string displayVersion = cv?.GetValue("DisplayVersion")?.ToString() ?? "";
            string productName = cv?.GetValue("ProductName")?.ToString() ?? "Windows";
            if (int.TryParse(build, out int b)) name = b >= 22000 ? $"Windows 11 {displayVersion} (build {b})" : $"{productName} {displayVersion} (build {b})";
        }
        catch { name = Environment.OSVersion.VersionString; }
        return new(Environment.MachineName, Environment.UserName, name, Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit", DateTime.Now);
    }
}

public static class LocalPaths
{
    public static string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LamMotCham");
    public static string LogPath => Path.Combine(DataDirectory, "run.log");
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
    public static void Log(string message)
    {
        Directory.CreateDirectory(DataDirectory);
        File.AppendAllText(LogPath, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {message.Replace('\r',' ').Replace('\n',' ')}{Environment.NewLine}");
    }
}

public sealed class JsonChecklistStore : IChecklistStore
{
    private readonly string _path = Path.Combine(LocalPaths.DataDirectory, "checklist.json");
    private sealed record Payload(DateTimeOffset SavedAt, string[] CompletedIds);

    public async Task SaveAsync(IReadOnlyCollection<string> completedIds, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, new Payload(DateTimeOffset.Now, completedIds.ToArray()), new JsonSerializerOptions { WriteIndented = true }, cancellationToken);
        }
        File.Move(temp, _path, overwrite: true);
    }
    public async Task<IReadOnlyCollection<string>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_path)) return [];
        await using var stream = File.OpenRead(_path);
        return (await JsonSerializer.DeserializeAsync<Payload>(stream, cancellationToken: cancellationToken))?.CompletedIds ?? [];
    }
}
