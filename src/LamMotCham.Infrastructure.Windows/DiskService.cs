using System.Text.Json;
using LamMotCham.Domain;

namespace LamMotCham.Infrastructure.Windows;

public sealed class DiskService
{
    public IReadOnlyList<VolumeInfo> Volumes() => DriveInfo.GetDrives().Where(d=>d.IsReady && d.DriveType==DriveType.Fixed)
        .Select(d=>new VolumeInfo(d.Name,d.VolumeLabel,d.DriveFormat,d.TotalSize,d.AvailableFreeSpace)).ToArray();

    public async Task<DiskSnapshot> InspectAsync()
    {
        if (!LocalPaths.IsAdministrator()) return Blocked("Cần quyền quản trị để đọc giới hạn phân vùng.");
        try
        {
            const string script = """
                if ($env:SystemDrive -ne 'C:') { throw 'The system drive is not C:' }
                $p = Get-Partition -DriveLetter C -ErrorAction Stop
                $d = Get-Disk -Number $p.DiskNumber -ErrorAction Stop
                $v = Get-Volume -DriveLetter C -ErrorAction Stop
                $lim = Get-PartitionSupportedSize -DriveLetter C -ErrorAction Stop
                $bl = 'Unknown'
                try {
                    $bit = Get-BitLockerVolume -MountPoint C: -ErrorAction Stop
                    if ($bit) { $bl = [string]$bit.VolumeStatus + '/' + [string]$bit.ProtectionStatus }
                } catch {}
                $hasD = $null -ne (Get-Volume -DriveLetter D -ErrorAction SilentlyContinue)
                if (Get-PSDrive -Name D -ErrorAction SilentlyContinue) { $hasD=$true }
                $online = (-not $d.IsOffline) -and (-not $d.IsReadOnly)
                $eligible = ($online -and [string]$d.HealthStatus -eq 'Healthy' -and [string]$d.PartitionStyle -eq 'GPT' -and [string]$v.FileSystem -eq 'NTFS' -and [string]$v.HealthStatus -eq 'Healthy' -and $bl -eq 'FullyDecrypted/Off' -and (-not $hasD))
                $reason = if ($eligible) {'OK'} elseif ($hasD) {'D_ALREADY_EXISTS'} elseif ($bl -ne 'FullyDecrypted/Off') {'ENCRYPTION_NOT_VERIFIED_DECRYPTED'} else {'DISK_NOT_SUPPORTED'}
                [ordered]@{ DiskNumber=[int]$p.DiskNumber; PartitionNumber=[int]$p.PartitionNumber; DiskId=[string]$d.UniqueId; OffsetBytes=[long]$p.Offset; CurrentBytes=[long]$p.Size; FreeBytes=[long]$v.SizeRemaining; MinimumBytes=[long]$lim.SizeMin; Eligible=[bool]$eligible; Reason=$reason; EncryptionState=$bl } | ConvertTo-Json -Compress
                """;
            var r=await ProcessRunner.PowerShellAsync(script);
            if(!r.Success)return Blocked("Không đọc được thông tin phân vùng: "+r.Summary);
            var data=JsonSerializer.Deserialize<DiskSnapshot>(r.Output.Trim(),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(data is null)return Blocked("Không thể đọc trạng thái ổ đĩa.");
            if(!data.Eligible)
                return data with { Reason=data.Reason switch {
                    "D_ALREADY_EXISTS"=>"Đã có ổ D hoặc ký tự D đang được sử dụng.",
                    "ENCRYPTION_NOT_VERIFIED_DECRYPTED"=>"Ổ C đang mã hóa hoặc không xác minh được BitLocker. Không tự giải mã.",
                    _=>"Chỉ hỗ trợ C trên GPT/NTFS, ổ và volume Healthy, online, không chỉ đọc."
                }};
            return data;
        }
        catch(Exception ex){return Blocked("Không thể xem trước: "+ex.Message);}
    }

    private static DiskSnapshot Blocked(string reason)=>new(-1,-1,"",0,0,0,0,false,reason,"Unknown");

    // The beta deliberately exposes inspection and plan creation ONLY. Real writes
    // require a dedicated VM test matrix and reviewed recovery procedures before release.
    public static bool ApplyEnabled => false;

    public static PartitionPlan Preview(DiskSnapshot disk,int newDGiB)=>PartitionPlanner.Create(disk,newDGiB);

    public static async Task<string> EncryptionStatusAsync()
    {
        try
        {
            if(!LocalPaths.IsAdministrator())return "Chạy với quyền quản trị để đọc trạng thái";
            var r=await ProcessRunner.PowerShellAsync("$v = Get-BitLockerVolume -MountPoint C: -ErrorAction Stop; [string]$v.VolumeStatus + ' / ' + [string]$v.ProtectionStatus");
            return r.Success?r.Output.Trim():"Không đọc được trạng thái; xem trong Cài đặt Windows.";
        }
        catch{return "Không xác định";}
    }
}
