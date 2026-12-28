using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using LamMotCham.Application;
using LamMotCham.Domain;
using LamMotCham.Infrastructure.Windows;

namespace LamMotCham.App;

public partial class MainWindow : Window
{
    private readonly List<(SoftwarePackage Package, CheckBox Check, TextBlock State)> _packages = [];
    private readonly List<(OperationDefinition Operation, CheckBox Check, TextBlock State)> _operations = [];
    private readonly List<(CleanupItem Item, CheckBox Check, TextBlock State)> _cleanupItems = [];
    private readonly List<(ChecklistItem Item, CheckBox Check)> _checks = [];
    private readonly IDeviceInfoProvider _deviceInfo = new WindowsDeviceInfoProvider();
    private readonly IChecklistStore _store = new JsonChecklistStore();
    private readonly WingetInstaller _installer = new();
    private readonly WindowsOperations _windows = new();
    private readonly DiskService _disk = new();
    private readonly CleanupService _cleanup = new();
    private bool _busy, _isRunning, _stopRequested, _cleanupScanned;
    private readonly bool _admin;
    private static readonly string[] Titles = ["Tổng quan","Phần mềm","Tối ưu Windows","Ổ đĩa & tài khoản","Dọn dẹp & hiệu năng","Kiểm tra & bàn giao","Mô-đun & cập nhật"];

    public MainWindow()
    {
        InitializeComponent();
        _admin = LocalPaths.IsAdministrator();
        AdminStatus.Text = _admin ? "● Quyền quản trị" : "● Quyền người dùng";
        AdminButton.IsEnabled = !_admin;
        if (_admin) AdminButton.Content = "Đang có quyền quản trị";
        BuildPanels();
        Navigation.SelectedIndex = 0;
        UpdateSummary();
        ShowDevice(_deviceInfo.Capture());
        Loaded += async (_, _) => await LoadChecklistAsync();
    }

    private void Navigation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Pages is null || Navigation is null || PageTitle is null) return;
        int index = Navigation.SelectedIndex;
        if (index >= 0 && index < Titles.Length) { Pages.SelectedIndex = index; PageTitle.Text = Titles[index]; }
    }

    private void BuildPanels()
    {
        foreach (var p in WingetInstaller.Catalog)
        {
            var row = CreateChoice(p.Name, p.Category + " · " + p.Description, p.DefaultSelected, "Chưa kiểm tra");
            _packages.Add((p,row.Check,row.State));
            row.Check.Checked += (_, _) => UpdateSummary();
            row.Check.Unchecked += (_, _) => UpdateSummary();
            SoftwarePanel.Children.Add(row.Root);
        }
        foreach (var op in WindowsOperations.Catalog)
        {
            var row = CreateChoice(op.Title, op.Description + (op.RequiresAdmin ? " · Cần quyền quản trị" : ""),op.DefaultSelected,"Sẵn sàng");
            _operations.Add((op,row.Check,row.State));
            row.Check.Checked += (_, _) => UpdateSummary();
            row.Check.Unchecked += (_, _) => UpdateSummary();
            OperationsPanel.Children.Add(row.Root);
        }
        foreach (var item in CleanupService.Catalog)
        {
            var row=CreateChoice(item.Title,item.NeedsAdmin?"Cần quyền quản trị · tệp tạm hơn 24 giờ":"Tệp tạm hơn 24 giờ",item.Id=="user-temp","Chưa quét");
            _cleanupItems.Add((item,row.Check,row.State));
            CleanupPanel.Children.Add(row.Root);
        }
        int i=0;
        foreach (var item in DefaultChecklist.Items)
        {
            if (i==0 || i==10) ChecklistPanel.Children.Add(new TextBlock{Text=i==0?"HỆ THỐNG":"PHẦN CỨNG & BÀN GIAO",FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(55,102,178)),Margin=new Thickness(0,15,0,8)});
            i++;
            var row=CreateChoice(item.Title,item.Detail,false,"");
            _checks.Add((item,row.Check));
            row.Check.Checked += (_, _) => UpdateSummary();
            row.Check.Unchecked += (_, _) => UpdateSummary();
            ChecklistPanel.Children.Add(row.Root);
        }
    }

    private static (Border Root, CheckBox Check, TextBlock State) CreateChoice(string title,string description,bool selected,string state)
    {
        Grid grid = new();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
        StackPanel content = new();
        content.Children.Add(new TextBlock {Text=title,FontSize=14,FontWeight=FontWeights.SemiBold});
        content.Children.Add(new TextBlock {Text=description,FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(101,118,140)),Margin=new Thickness(0,4,10,0),TextWrapping=TextWrapping.Wrap});
        CheckBox check = new(){Content=content,IsChecked=selected,Margin=new Thickness(0,0,8,0),VerticalContentAlignment=VerticalAlignment.Center};
        TextBlock status=new(){Text=state,Foreground=new SolidColorBrush(Color.FromRgb(69,103,156)),FontSize=12,MaxWidth=200,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        Grid.SetColumn(status,1);grid.Children.Add(check);grid.Children.Add(status);
        return (new Border{Child=grid,Padding=new Thickness(0,12,0,12),BorderBrush=new SolidColorBrush(Color.FromRgb(229,235,245)),BorderThickness=new Thickness(0,0,0,1)},check,status);
    }

    private void UpdateSummary()
    {
        int packages=_packages.Count(p=>p.Check.IsChecked==true), ops=_operations.Count(p=>p.Check.IsChecked==true), checks=_checks.Count(p=>p.Check.IsChecked==true);
        SummaryPackages.Text=packages.ToString(); SummaryOperations.Text=ops.ToString();
        SummaryChecks.Text=$"{checks}/{_checks.Count}";
        PackageCount.Text=$"Đã chọn {packages} / {_packages.Count} ứng dụng";
        ChecklistProgressText.Text=$"{checks} / {_checks.Count} mục đạt";
        ChecklistProgress.Value=_checks.Count==0?0:100d*checks/_checks.Count;
    }

    private async Task LoadChecklistAsync()
    {
        try
        {
            var done=(await _store.LoadAsync()).ToHashSet();
            foreach(var check in _checks)check.Check.IsChecked=done.Contains(check.Item.Id);
            UpdateSummary();
        }
        catch { StatusText.Text="Không đọc được checklist đã lưu; có thể bắt đầu checklist mới."; }
    }

    private void ShowDevice(DeviceSnapshot device)
    {
        DeviceInfo.Text=$"{device.ComputerName}\n{device.OperatingSystem}\nKiến trúc: {device.Architecture}\nTài khoản: {device.UserName}";
        AccountText.Text=$"{device.UserName} · {(_admin?"Quản trị":"Người dùng")}";
        ComputerNameInput.Text=device.ComputerName;
    }
    private async void ReadDevice_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        SetBusy(true);StatusText.Text="Đang đọc thông tin thiết bị...";
        try
        {
            ShowDevice(_deviceInfo.Capture());
            var result=await ProcessRunner.PowerShellAsync("""
                $s=Get-CimInstance Win32_ComputerSystem
                $cpu=Get-CimInstance Win32_Processor | Select-Object -First 1
                $battery=Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
                "CPU: $($cpu.Name)"
                "RAM: $([math]::Round($s.TotalPhysicalMemory/1GB,1)) GiB"
                if($battery){"Pin: $($battery.EstimatedChargeRemaining)%"}
                """);
            if(result.Success) DeviceInfo.Text+="\n"+result.Output.Trim();
            StatusText.Text=result.Success?"Đã đọc thông tin thiết bị.":"Đã đọc thông tin cơ bản; không đọc được CPU/RAM/pin.";
        }
        catch(Exception ex){StatusText.Text="Không thể đọc thêm: "+ex.Message;}
        finally{SetBusy(false);}
    }

    private void SelectDefaults_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;foreach(var p in _packages)p.Check.IsChecked=p.Package.DefaultSelected; UpdateSummary();
    }
    private void ClearPackages_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;foreach(var p in _packages)p.Check.IsChecked=false; UpdateSummary();
    }

    private async void CheckPackages_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);
        try
        {
            if(!await _installer.IsAvailableAsync()){StatusText.Text="Chưa có WinGet. Hãy cập nhật App Installer từ Microsoft Store.";return;}
            foreach(var row in _packages)
            {
                StatusText.Text="Đang kiểm tra "+row.Package.Name+"...";
                try{row.State.Text=await _installer.IsInstalledAsync(row.Package)?"Đã cài":"Chưa xác nhận";}
                catch{row.State.Text="Không kiểm tra được";}
            }
            StatusText.Text="Đã kiểm tra danh mục. Trạng thái chưa xác nhận không đồng nghĩa chắc chắn chưa cài.";
        }
        finally{SetBusy(false);}
    }

    private Task StartSelectedAsync(bool includePackages,bool includeOperations)
    {
        SoftwarePackage[] packages=includePackages?_packages.Where(x=>x.Check.IsChecked==true).Select(x=>x.Package).ToArray():[];
        OperationDefinition[] operations=includeOperations?_operations.Where(x=>x.Check.IsChecked==true).Select(x=>x.Operation).ToArray():[];
        if(_busy)return Task.CompletedTask;
        if(packages.Length+operations.Length==0){StatusText.Text="Chưa chọn tác vụ.";return Task.CompletedTask;}
        var detail=new StringBuilder();
        detail.AppendLine($"Sẽ cài {packages.Length} phần mềm và áp dụng {operations.Length} thiết lập.");
        if(packages.Length>0)
        {
            detail.AppendLine(string.Join(", ",packages.Select(x=>x.Name)));
            detail.AppendLine("Nguồn: WinGet (ID chính xác), chương trình sẽ chấp nhận điều khoản của gói đã chọn.");
        }
        if(operations.Length>0)detail.AppendLine("Thiết lập: "+string.Join(", ",operations.Select(x=>x.Title))+".");
        detail.AppendLine("Không chia ổ, xóa dữ liệu hoặc vô hiệu hóa bảo mật trong tiến trình này.");
        if(MessageBox.Show(detail.ToString(),"Xác nhận thiết lập",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return Task.CompletedTask;
        var consent=packages.Where(x=>x.NeedsSeparateConsent).Select(x=>x.Name+" — "+x.Description).ToArray();
        if(consent.Length>0 && MessageBox.Show("Xác nhận riêng cho ứng dụng tùy chọn:\n"+string.Join("\n",consent),"Ứng dụng tùy chọn",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return Task.CompletedTask;
        return RunAsync(packages,operations);
    }

    private async void RunAll_Click(object sender,RoutedEventArgs e)=>await StartSelectedAsync(true,true);
    private async void InstallSelected_Click(object sender,RoutedEventArgs e)=>await StartSelectedAsync(true,false);
    private async void ApplyOperations_Click(object sender,RoutedEventArgs e)=>await StartSelectedAsync(false,true);

    private async Task RunAsync(SoftwarePackage[] packages,OperationDefinition[] operations)
    {
        _isRunning=true;_stopRequested=false;SetBusy(true);Navigation.SelectedIndex=0;ExecutionList.Items.Clear();
        int total=packages.Length+operations.Length,finished=0,success=0,failed=0,skipped=0,review=0;
        RunProgress.Value=0;RunProgressText.Text=$"0 / {total}";
        try
        {
            bool winget=packages.Length==0||await _installer.IsAvailableAsync();
            foreach(var package in packages)
            {
                if(_stopRequested)break;
                StatusText.Text=$"Đang xử lý {package.Name}...";
                AddLog("Đang xử lý: "+package.Name);
                TaskResult result=winget?await _installer.InstallAsync(package):TaskResult.Skip("WinGet không khả dụng.");
                var row=_packages.First(x=>x.Package.Id==package.Id);row.State.Text=result.State==TaskState.Succeeded?"Đã cài":StateLabel(result.State);
                Record(package.Id,package.Name,result);
            }
            foreach(var op in operations)
            {
                if(_stopRequested)break;
                StatusText.Text="Đang thiết lập "+op.Title+"...";AddLog("Đang thiết lập: "+op.Title);
                var result=await Task.Run(()=>_windows.ExecuteAsync(op));
                _operations.First(x=>x.Operation.Id==op.Id).State.Text=StateLabel(result.State);
                Record(op.Id,op.Title,result);
            }
        }
        catch(Exception ex){AddLog("Dừng do lỗi: "+ex.Message);failed++;}
        finally
        {
            _isRunning=false;SetBusy(false);
            RunProgressText.Text=$"{finished}/{total} · {success} đạt · {failed} lỗi · {skipped} bỏ qua · {review} cần kiểm tra";
            StatusText.Text=_stopRequested?$"Đã dừng sau tác vụ hiện tại. {finished}/{total} đã xử lý.":"Phiên thiết lập kết thúc. Xem nhật ký và các mục cần kiểm tra.";
        }
        void Record(string id,string name,TaskResult result)
        {
            finished++;
            switch(result.State){case TaskState.Succeeded:success++;break;case TaskState.Failed:failed++;break;case TaskState.Skipped:skipped++;break;case TaskState.Attention:review++;break;}
            RunProgress.Value=100d*finished/total;RunProgressText.Text=$"{finished} / {total} · {name}";
            AddLog($"{StateLabel(result.State)} · {name} · {result.Message}");
            try{LocalPaths.Log($"{id}: {result.State}");}catch{}
        }
    }

    private static string StateLabel(TaskState state)=>state switch
    {TaskState.Succeeded=>"Thành công",TaskState.Skipped=>"Bỏ qua",TaskState.Attention=>"Cần kiểm tra",_=>"Lỗi"};
    private void AddLog(string text)
    {
        var item=new TextBlock{Text=$"{DateTime.Now:HH:mm:ss}  {text}",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,4,6,4)};
        ExecutionList.Items.Add(item);ExecutionList.ScrollIntoView(item);
    }
    private void Stop_Click(object sender,RoutedEventArgs e)
    {
        _stopRequested=true;StopButton.IsEnabled=false;StatusText.Text="Sẽ dừng khi tác vụ hiện tại hoàn tất. Không ngắt trình cài.";
    }

    private async void ReadDisk_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);StatusText.Text="Đang đọc ổ đĩa và BitLocker...";
        try
        {
            var values=await Task.Run(()=>_disk.Volumes());
            VolumesText.Text=values.Count==0?"Không tìm thấy ổ cục bộ sẵn sàng.":string.Join("\n",values.Select(x=>$"{x.Letter}  {x.Label}  ·  {FormatSize(x.FreeBytes)} trống / {FormatSize(x.SizeBytes)}  ({x.FileSystem})"));
            BitLockerText.Text="BitLocker C: "+await DiskService.EncryptionStatusAsync();
            StatusText.Text="Đã đọc thông tin ổ đĩa. Không thay đổi dữ liệu.";
        }catch(Exception ex){StatusText.Text="Không đọc được: "+ex.Message;}
        finally{SetBusy(false);}
    }
    private async void PreviewDisk_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        if(!int.TryParse(PartitionInput.Text,out int size)){PartitionPreview.Text="Nhập dung lượng D bằng số nguyên GiB.";return;}
        SetBusy(true);StatusText.Text="Đang kiểm tra giới hạn phân vùng...";
        try
        {
            var disk=await _disk.InspectAsync();
            if(!disk.Eligible){PartitionPreview.Text="Không thể lập phương án: "+disk.Reason;return;}
            var plan=DiskService.Preview(disk,size);
            PartitionPreview.Text=$"Hiện tại C: {FormatSize(disk.CurrentBytes)}, trống {FormatSize(disk.FreeBytes)}\nDự kiến C: {FormatSize(plan.NewCBytes)} · D: {FormatSize(plan.NewDBytes)}\nBản thử nghiệm không ghi phân vùng.";
        }
        catch(Exception ex){PartitionPreview.Text=ex.Message;}
        finally{StatusText.Text="Hoàn tất xem trước. Không có thay đổi phân vùng.";SetBusy(false);}
    }
    private async void Rename_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        string value=ComputerNameInput.Text.Trim();
        if(!DeviceNameRules.Valid(value)){StatusText.Text="Tên máy không hợp lệ (chữ/số/gạch ngang; 1–15 ký tự).";return;}
        if(MessageBox.Show($"Đổi tên máy thành {value}? Máy sẽ cần khởi động lại thủ công.","Xác nhận đổi tên",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        SetBusy(true);
        try{var result=await WindowsOperations.RenameComputerAsync(value);StatusText.Text=result.Message;try{LocalPaths.Log($"rename-computer: {result.State}");}catch{}}
        catch(Exception ex){StatusText.Text=ex.Message;}
        finally{SetBusy(false);}
    }
    private async void CheckMcAfee_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);
        try{
            var items=await Task.Run(WindowsOperations.DetectMcAfee);
            McAfeeText.Text=items.Count==0?"Không phát hiện tên McAfee trong danh sách ứng dụng registry.":string.Join("\n",items);
            StatusText.Text="Đã kiểm tra. Không gỡ tự động.";
        }catch(Exception ex){StatusText.Text=ex.Message;}finally{SetBusy(false);}
    }
    private async Task RefreshCleanupAsync()
    {
        var rows=await _cleanup.ScanAsync();
        foreach(var row in rows)
        {
            var item=_cleanupItems.First(x=>x.Item.Id==row.Id);
            item.State.Text=item.Item.NeedsAdmin&&!_admin?"Cần quyền quản trị":$"{FormatSize(row.Bytes)} · {row.Files} tệp";
        }
        CleanupTotal.Text=$"~ {FormatSize(rows.Sum(x=>x.Bytes))} có thể dọn";
        _cleanupScanned=true;
    }
    private async void ScanCleanup_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);StatusText.Text="Đang quét file tạm...";
        try{await RefreshCleanupAsync();StatusText.Text="Đã quét. Tệp đề xuất có thể đang bị khóa; số giải phóng thực tế có thể khác.";}
        catch(Exception ex){StatusText.Text=ex.Message;}finally{SetBusy(false);}
    }
    private async void Clean_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        if(!_cleanupScanned){StatusText.Text="Quét dung lượng trước khi dọn.";return;}
        var items=_cleanupItems.Where(x=>x.Check.IsChecked==true&&(!x.Item.NeedsAdmin||_admin)).Select(x=>x.Item).ToArray();
        if(items.Length==0){StatusText.Text="Chưa chọn nhóm phù hợp.";return;}
        if(MessageBox.Show("Xóa vĩnh viễn các tệp tạm hơn 24 giờ trong: "+string.Join(", ",items.Select(x=>x.Title))+"? Tệp đang khóa sẽ bị bỏ qua.","Xác nhận dọn dẹp",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        SetBusy(true);
        try
        {
            var result=await _cleanup.CleanAsync(items.Select(x=>x.Id));
            CleanupText.Text=$"Đã xóa {result.Deleted} tệp (~{FormatSize(result.Bytes)}), bỏ qua {result.Skipped}.";
            await RefreshCleanupAsync();
            StatusText.Text=CleanupText.Text;
            try{LocalPaths.Log($"cleanup: {result.Deleted} files");}catch{}
        }catch(Exception ex){StatusText.Text=ex.Message;}
        finally{SetBusy(false);}
    }
    private void RecycleBin_Click(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo("explorer.exe","shell:RecycleBinFolder"){UseShellExecute=true});}
        catch(Exception ex){StatusText.Text=ex.Message;}
    }
    private async void SaveChecklist_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);
        try{await _store.SaveAsync(_checks.Where(x=>x.Check.IsChecked==true).Select(x=>x.Item.Id).ToArray());StatusText.Text="Đã lưu checklist trên máy.";}
        catch(Exception ex){StatusText.Text=ex.Message;}finally{SetBusy(false);}
    }
    private void ExportChecklist_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        var dialog=new SaveFileDialog{Title="Xuất checklist bàn giao",FileName="checklist-ban-giao.csv",Filter="CSV (*.csv)|*.csv",DefaultExt=".csv"};
        if(dialog.ShowDialog(this)!=true)return;
        try
        {
            var lines=new List<string>{"Id,Mục kiểm tra,Kết quả"};
            foreach(var row in _checks)lines.Add($"{Csv(row.Item.Id)},{Csv(row.Item.Title)},{Csv(row.Check.IsChecked==true?"Đạt":"Chưa kiểm tra")}");
            File.WriteAllLines(dialog.FileName,lines,new UTF8Encoding(true));
            StatusText.Text="Đã xuất CSV.";
        }catch(Exception ex){StatusText.Text=ex.Message;}
        static string Csv(string s) => (char)34 + s.Replace(((char)34).ToString(),new string((char)34,2)) + (char)34;
    }
    private void OpenLink_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {Tag:string link})return;
        try{WindowsOperations.OpenUri(link);}catch(Exception ex){StatusText.Text="Không mở được: "+ex.Message;}
    }
    private void OpenLogs_Click(object sender,RoutedEventArgs e)
    {
        try{Directory.CreateDirectory(LocalPaths.DataDirectory);Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={LocalPaths.DataDirectory}});}
        catch(Exception ex){StatusText.Text=ex.Message;}
    }
    private void Admin_Click(object sender,RoutedEventArgs e)
    {
        if(_busy||_admin)return;
        try
        {
            var path=Environment.ProcessPath;
            if(string.IsNullOrWhiteSpace(path))throw new InvalidOperationException("Không xác định được tệp ứng dụng.");
            if(MessageBox.Show("Mở lại ứng dụng bằng quyền quản trị? Lưu checklist trước nếu cần.","Quyền quản trị",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            var started=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="runas"});
            if(started is not null)System.Windows.Application.Current.Shutdown();
        }catch(Exception ex){StatusText.Text="Không nâng quyền: "+ex.Message;}
    }
    private void SetBusy(bool busy)
    {
        _busy=busy;
        foreach(var button in new[]{RunAllButton,InstallSelectedButton,ApplyOperationsButton,ReadDeviceButton,CheckPackagesButton,ReadDiskButton,PreviewDiskButton,RenameButton,McAfeeButton,ScanCleanupButton,CleanButton,SaveChecklistButton})button.IsEnabled=!busy;
        AdminButton.IsEnabled=!busy&&!_admin;
        StopButton.IsEnabled=busy&&_isRunning&&!_stopRequested;
        foreach(var p in _packages)p.Check.IsEnabled=!busy;
        foreach(var p in _operations)p.Check.IsEnabled=!busy;
        foreach(var p in _cleanupItems)p.Check.IsEnabled=!busy;
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if(_busy){e.Cancel=true;MessageBox.Show("Đợi tác vụ hiện tại hoàn tất trước khi đóng. Có thể dừng hàng đợi ở Tổng quan.","Đang thực hiện",MessageBoxButton.OK,MessageBoxImage.Information);}
        base.OnClosing(e);
    }
    private static string FormatSize(long bytes)=>bytes>=1024L*1024*1024?$"{bytes/(1024d*1024*1024):0.0} GiB":bytes>=1024*1024?$"{bytes/(1024d*1024):0.0} MiB":$"{bytes/1024d:0.0} KiB";
}
