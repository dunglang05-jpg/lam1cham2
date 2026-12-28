using Microsoft.Win32;
using LamMotCham.Domain;
using System.Diagnostics;

namespace LamMotCham.Infrastructure.Windows;

public sealed class WindowsOperations
{
    public static IReadOnlyList<OperationDefinition> Catalog { get; } =
    [
        new("timezone","Múi giờ Việt Nam","Đặt UTC+07:00 (SE Asia Standard Time).",true,true),
        new("timesync","Đồng bộ ngày giờ","Yêu cầu dịch vụ Windows Time đồng bộ; không thay đổi dịch vụ.",true,true),
        new("desktop","Biểu tượng Desktop","Hiện This PC, Recycle Bin và Control Panel cho tài khoản hiện tại.",false,true),
        new("extensions","Hiện phần mở rộng file","Hiện đuôi file trong File Explorer; không thay đổi liên kết file.",false,true),
        new("explorer","File Explorer mở This PC","Áp dụng cho tài khoản hiện tại.",false,true),
        new("taskbar","Căn trái Taskbar","Áp dụng trên Windows 11; có thể cần đăng xuất.",false,true),
        new("office-shortcuts","Đưa Word, Excel, PowerPoint ra Desktop","Chỉ sao chép shortcut hiện có; không cài Office.",false,true),
        new("ads","Tắt mã quảng cáo cá nhân hóa","Chỉ tắt Advertising ID cho tài khoản hiện tại.",false,true),
        new("power","Chế độ nguồn điện cân bằng","Chuyển sang Balanced nếu Windows hỗ trợ.",true,false)
    ];

    public async Task<TaskResult> ExecuteAsync(OperationDefinition op)
    {
        if (!Catalog.Any(x => x.Id == op.Id)) return TaskResult.Fail("Tác vụ không được phép.");
        if (Catalog.First(x => x.Id == op.Id).RequiresAdmin && !LocalPaths.IsAdministrator())
            return TaskResult.Skip("Cần mở ứng dụng với quyền quản trị.");
        try
        {
            return op.Id switch
            {
                "timezone" => await SetTimezoneAsync(),
                "timesync" => await RunCheckedAsync("w32tm.exe", ["/resync"], "Đã yêu cầu đồng bộ thời gian."),
                "desktop" => DesktopIcons(),
                "extensions" => SetDword(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","HideFileExt",0,"Đã hiện phần mở rộng."),
                "explorer" => SetDword(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","LaunchTo",1,"Đã đặt File Explorer vào This PC."),
                "taskbar" => Environment.OSVersion.Version.Build >= 22000
                    ? SetDword(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","TaskbarAl",0,"Đã chọn căn trái; có thể cần đăng xuất.")
                    : TaskResult.Skip("Chỉ áp dụng cho Windows 11."),
                "office-shortcuts" => OfficeShortcuts(),
                "ads" => SetDword(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo","Enabled",0,"Đã tắt Advertising ID."),
                "power" => await SetBalancedPowerAsync(),
                _ => TaskResult.Fail("Tác vụ không được hỗ trợ.")
            };
        }
        catch (Exception ex) { return TaskResult.Fail(ex.Message); }
    }

    private static TaskResult SetDword(string path, string key, int value, string message)
    {
        using var reg = Registry.CurrentUser.CreateSubKey(path);
        if (reg is null) return TaskResult.Fail("Không mở được registry.");
        if (reg.GetValue(key) is int old && old == value) return TaskResult.Skip("Đã đúng cấu hình.");
        reg.SetValue(key,value, RegistryValueKind.DWord);
        return reg.GetValue(key) is int verified && verified == value ? TaskResult.Success(message) : TaskResult.Fail("Không xác minh được thay đổi.");
    }
    private static TaskResult DesktopIcons()
    {
        const string path=@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
        string[] ids=["{20D04FE0-3AEA-1069-A2D8-08002B30309D}","{645FF040-5081-101B-9F08-00AA002F954E}","{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}"];
        foreach(var id in ids)
        {
            var result=SetDword(path,id,0,"");
            if(result.State==TaskState.Failed) return result;
        }
        return TaskResult.Success("Đã thiết lập 3 biểu tượng; có thể cần đăng xuất/làm mới Explorer.");
    }
    private static TaskResult OfficeShortcuts()
    {
        var desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if(string.IsNullOrWhiteSpace(desktop) || !Directory.Exists(desktop)) return TaskResult.Fail("Không tìm thấy thư mục Desktop.");
        var roots=new[]{ Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) };
        int copied=0, exists=0;
        foreach(string office in new[]{"Word","Excel","PowerPoint"})
        {
            var destination=Path.Combine(desktop,office+".lnk");
            if(File.Exists(destination)){exists++;continue;}
            string? found=null;
            foreach (string root in roots.Where(Directory.Exists))
            {
                var opts=new EnumerationOptions {RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint,MaxRecursionDepth=6};
                found=Directory.EnumerateFiles(root,"*.lnk",opts).FirstOrDefault(f=>string.Equals(Path.GetFileNameWithoutExtension(f),office,StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFileNameWithoutExtension(f),"Microsoft "+office,StringComparison.OrdinalIgnoreCase));
                if(found is not null)break;
            }
            if(found is not null){File.Copy(found,destination,false);copied++;}
        }
        return copied+exists==3 ? TaskResult.Success($"Shortcut Office: tạo {copied}, có sẵn {exists}.")
            : TaskResult.Review($"Tạo {copied}, có sẵn {exists}. Các shortcut khác chưa tìm thấy; Office cần được cài hợp lệ.");
    }
    private static async Task<TaskResult> SetTimezoneAsync()
    {
        var before=await ProcessRunner.RunAsync("tzutil.exe",["/g"],TimeSpan.FromSeconds(10));
        if(before.Success && before.Output.Trim()=="SE Asia Standard Time") return TaskResult.Skip("Đã ở múi giờ Việt Nam.");
        var set=await ProcessRunner.RunAsync("tzutil.exe",["/s","SE Asia Standard Time"]);
        if(!set.Success)return TaskResult.Fail($"tzutil trả mã {set.ExitCode}");
        var after=await ProcessRunner.RunAsync("tzutil.exe",["/g"],TimeSpan.FromSeconds(10));
        return after.Success && after.Output.Trim()=="SE Asia Standard Time" ? TaskResult.Success("Đã đặt múi giờ Việt Nam.") : TaskResult.Review("Chưa xác minh được múi giờ.");
    }
    private static async Task<TaskResult> SetBalancedPowerAsync()
    {
        var r=await ProcessRunner.RunAsync("powercfg.exe",["/setactive","SCHEME_BALANCED"]);
        if(!r.Success)return TaskResult.Fail($"powercfg trả mã {r.ExitCode}.");
        var check=await ProcessRunner.RunAsync("powercfg.exe",["/getactivescheme"],TimeSpan.FromSeconds(10));
        return check.Success && check.Output.Contains("381b4222-f694-41f0-9685-ff5bb260df2e",StringComparison.OrdinalIgnoreCase)
            ? TaskResult.Success("Đã đặt Balanced.") : TaskResult.Review("Chưa xác minh được chế độ nguồn.");
    }
    private static async Task<TaskResult> RunCheckedAsync(string file,string[] args,string message)
    {
        var r=await ProcessRunner.RunAsync(file,args);
        return r.Success?TaskResult.Success(message):TaskResult.Fail($"Mã lỗi {r.ExitCode}. Kiểm tra trạng thái dịch vụ và mạng.");
    }

    public static IReadOnlyList<string> DetectMcAfee()
    {
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            try
            {
                using var root=RegistryKey.OpenBaseKey(hive,view);
                using var uninstall=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach(string key in uninstall?.GetSubKeyNames()??[])
                {
                    using var sub=uninstall?.OpenSubKey(key);
                    if(sub?.GetValue("DisplayName") is string name && name.Contains("McAfee",StringComparison.OrdinalIgnoreCase)) names.Add(name);
                }
            }
            catch { }
        }
        return names.Order().ToArray();
    }
    public static async Task<TaskResult> RenameComputerAsync(string value)
    {
        if(!LocalPaths.IsAdministrator())return TaskResult.Skip("Cần quyền quản trị.");
        if(!DeviceNameRules.Valid(value))return TaskResult.Fail("Tên máy 1–15 ký tự, chỉ chữ, số, dấu gạch ngang; cần có chữ.");
        if(string.Equals(Environment.MachineName,value,StringComparison.OrdinalIgnoreCase))return TaskResult.Skip("Tên máy đã đúng.");
        // Input has been restricted by DeviceNameRules to literal letters, digits and hyphen.
        var result=await ProcessRunner.PowerShellAsync($"Rename-Computer -NewName '{value}' -Confirm:$false -ErrorAction Stop",readOnly:false);
        return result.Success ? TaskResult.Review("Đã yêu cầu đổi tên. Khởi động lại thủ công và xác minh.") : TaskResult.Fail(result.Summary);
    }
    public static void OpenUri(string uri) => Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});
}
