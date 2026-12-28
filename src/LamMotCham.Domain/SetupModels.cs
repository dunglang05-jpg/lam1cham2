using System.Text.RegularExpressions;

namespace LamMotCham.Domain;

public enum TaskState { Succeeded, Failed, Skipped, Attention }

public sealed record TaskResult(TaskState State, string Message)
{
    public static TaskResult Success(string message) => new(TaskState.Succeeded, message);
    public static TaskResult Fail(string message) => new(TaskState.Failed, message);
    public static TaskResult Skip(string message) => new(TaskState.Skipped, message);
    public static TaskResult Review(string message) => new(TaskState.Attention, message);
}

public sealed record OperationDefinition(string Id, string Title, string Description, bool RequiresAdmin, bool DefaultSelected = false);

public sealed record VolumeInfo(string Letter, string Label, string FileSystem, long SizeBytes, long FreeBytes);

public sealed record DiskSnapshot(int DiskNumber, int PartitionNumber, string DiskId, long OffsetBytes, long CurrentBytes, long FreeBytes, long MinimumBytes, bool Eligible, string Reason, string EncryptionState);

public sealed record PartitionPlan(DiskSnapshot Original, long NewCBytes, long NewDBytes);

public static class PartitionPlanner
{
    public const long GiB = 1024L * 1024 * 1024;
    public const long MiB = 1024L * 1024;
    public static PartitionPlan Create(DiskSnapshot disk, int newDGiB)
    {
        ArgumentNullException.ThrowIfNull(disk);
        if (!disk.Eligible) throw new InvalidOperationException(disk.Reason);
        if (newDGiB < 10 || newDGiB > 16384) throw new ArgumentOutOfRangeException(nameof(newDGiB), "Dung lượng ổ D phải từ 10 đến 16384 GiB.");
        if (disk.CurrentBytes <= 0 || disk.FreeBytes < 0 || disk.FreeBytes > disk.CurrentBytes || disk.MinimumBytes <= 0 || disk.MinimumBytes > disk.CurrentBytes ||
            disk.OffsetBytes < 0 || disk.OffsetBytes % MiB != 0 || disk.CurrentBytes % MiB != 0 || string.IsNullOrWhiteSpace(disk.DiskId)) throw new InvalidOperationException("Không xác minh được cấu trúc ổ đĩa.");
        long d = checked(newDGiB * GiB);
        long c = checked(disk.CurrentBytes - d);
        long used = disk.CurrentBytes - disk.FreeBytes;
        if (c < Math.Max(64 * GiB, disk.MinimumBytes) || c < used + 20 * GiB)
            throw new InvalidOperationException("Ổ C sau khi chia phải đủ giới hạn của Windows và còn tối thiểu 20 GiB trống.");
        return new(disk, c, d);
    }
    public static bool Matches(PartitionPlan plan, DiskSnapshot fresh)
    {
        var original = plan.Original;
        return fresh.Eligible && original.DiskNumber == fresh.DiskNumber && original.PartitionNumber == fresh.PartitionNumber &&
            original.DiskId == fresh.DiskId && original.OffsetBytes == fresh.OffsetBytes && original.CurrentBytes == fresh.CurrentBytes &&
            plan.NewCBytes >= fresh.MinimumBytes && plan.NewCBytes >= fresh.CurrentBytes - fresh.FreeBytes + 20 * GiB &&
            plan.NewCBytes + plan.NewDBytes == fresh.CurrentBytes;
    }
}
public static class DeviceNameRules
{
    public static bool Valid(string value) => value is not null && Regex.IsMatch(value, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,13}[A-Za-z0-9])?\z") && value.Any(char.IsLetter);
}
