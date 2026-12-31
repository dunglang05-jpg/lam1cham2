using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        BuildModules();
        BuildFeatureChecklist();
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
        foreach (var group in WingetInstaller.Catalog.GroupBy(p=>p.Category))
        {
            var (color,pale,glyph)=CategoryStyle(group.Key);
            var grid=new UniformGrid { Columns=2 };
            SoftwarePanel.Children.Add(SectionFrame(group.Key,$"{group.Count()} ứng dụng",glyph,color,pale,grid));
            foreach (var p in group)
            {
                var icon=PackageIcon(p.Id);
                var row=CreateChoice(p.Name,p.Description,p.DefaultSelected,"Chưa kiểm tra",icon.Glyph,icon.Foreground,icon.Background,true,BrandIcon(p.Id),p.Id);
                _packages.Add((p,row.Check,row.State));
                row.Check.Checked += (_, _) => UpdateSummary();
                row.Check.Unchecked += (_, _) => UpdateSummary();
                grid.Children.Add(row.Root);
            }
        }
        foreach(var group in WindowsOperations.Catalog.GroupBy(op=>op.Id switch {
            "timezone" or "timesync" => "Ngày giờ & khu vực",
            "desktop" or "extensions" or "explorer" or "taskbar" or "office-shortcuts" => "Giao diện & trải nghiệm",
            _ => "Quyền riêng tư & hiệu năng"
        }))
        {
            var (ink,pale,glyph)=group.Key switch {
                "Ngày giờ & khu vực" => ("#106CA7","#E0F2FE","\uE823"),
                "Giao diện & trải nghiệm" => ("#5F49BF","#F0EAFF","\uE7F4"),
                _ => ("#117F68","#DEF7EB","\uEA18")
            };
            var panel=new StackPanel();
            OperationsPanel.Children.Add(SectionFrame(group.Key,$"{group.Count()} thiết lập",glyph,ink,pale,panel));
            foreach (var op in group)
            {
                var row=CreateChoice(op.Title,op.Description+(op.RequiresAdmin ? " · Cần quyền quản trị" : ""),op.DefaultSelected,"Sẵn sàng",OperationIcon(op.Id),ink,pale);
                _operations.Add((op,row.Check,row.State));
                row.Check.Checked += (_, _) => UpdateSummary();
                row.Check.Unchecked += (_, _) => UpdateSummary();
                panel.Children.Add(row.Root);
            }
        }
        foreach (var item in CleanupService.Catalog)
        {
            var row=CreateChoice(item.Title,item.NeedsAdmin?"Cần quyền quản trị · tệp tạm hơn 24 giờ":"Tệp tạm hơn 24 giờ",item.Id=="user-temp","Chưa quét","\uE74D","#087E68","#D8F4EA");
            _cleanupItems.Add((item,row.Check,row.State));
            CleanupPanel.Children.Add(row.Root);
        }
        foreach (var group in DefaultChecklist.Items.Select((item,i)=>(item,i)).GroupBy(x=>x.i<10))
        {
            bool system=group.Key;
            var content=new StackPanel();
            var ink=system?"#156DA4":"#117F68";
            var pale=system?"#DDF2FF":"#DDF7E8";
            ChecklistPanel.Children.Add(SectionFrame(system?"Hệ thống Windows":"Phần cứng & bàn giao",$"{group.Count()} mục kiểm tra",system?"\uE7F4":"\uE9D5",ink,pale,content));
            foreach(var entry in group)
            {
                var item=entry.item;
                var row=CreateChoice(item.Title,item.Detail,false,"Chưa kiểm tra",ChecklistIcon(item.Id),ink,pale);
                _checks.Add((item,row.Check));
                row.Check.Checked += (_, _) => { row.State.Text="Đạt"; UpdateSummary(); };
                row.Check.Unchecked += (_, _) => { row.State.Text="Chưa kiểm tra"; UpdateSummary(); };
                content.Children.Add(row.Root);
            }
        }
    }

    private static (string Ink,string Pale,string Glyph) CategoryStyle(string category)=>category switch
    {
        "Trình duyệt"=>("#1958C8","#DBEAFF","\uE774"),
        "PDF"=>("#A74932","#FBE5DE","\uE8A5"),
        "Tiện ích"=>("#7144B7","#EFE4FF","\uE8B7"),
        "Media"=>("#A36313","#FFF0D5","\uE768"),
        "Liên lạc"=>("#087F90","#D9F6F8","\uE715"),
        _=>("#137D63","#DBF6EA","\uE7F4")
    };

    private static Border SectionFrame(string title,string detail,string glyph,string ink,string pale,Panel content)
    {
        var header=new DockPanel{LastChildFill=true};
        var icon=new Border{Width=31,Height=31,Background=Brush(ink),CornerRadius=new CornerRadius(8),Child=Glyph(glyph,"#FFFFFF",16),Margin=new Thickness(0,0,10,0)};
        DockPanel.SetDock(icon,Dock.Left); header.Children.Add(icon);
        var count=new TextBlock{Text=detail,Foreground=Brush(ink),FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        DockPanel.SetDock(count,Dock.Right); header.Children.Add(count);
        header.Children.Add(new TextBlock{Text=title,FontSize=15,FontWeight=FontWeights.Bold,Foreground=Brush(ink),VerticalAlignment=VerticalAlignment.Center});
        var stack=new StackPanel();
        stack.Children.Add(new Border{Background=Brush(pale),CornerRadius=new CornerRadius(10,10,0,0),Padding=new Thickness(11,9,11,9),Child=header,BorderBrush=Brush("#C2CEDF"),BorderThickness=new Thickness(0,0,0,1)});
        content.Margin=new Thickness(6);
        stack.Children.Add(content);
        return new Border{Child=stack,CornerRadius=new CornerRadius(11),BorderBrush=Brush("#B6C4D9"),BorderThickness=new Thickness(1.25),Background=Brush("#FFFFFF"),Margin=new Thickness(0,0,0,14)};
    }

    private static readonly Dictionary<string,ImageSource> BrandIcons=new(StringComparer.OrdinalIgnoreCase);
    private static ImageSource? BrandIcon(string id)
    {
        if(BrandIcons.TryGetValue(id,out var cached)) return cached;
        var file=id switch {
            "Google.Chrome"=>"chrome","Brave.Brave"=>"brave","Foxit.FoxitReader"=>"foxit","Adobe.Acrobat.Reader.64-bit"=>"acrobat",
            "SumatraPDF.SumatraPDF"=>"sumatra","UniKey.UniKey"=>"unikey","RARLab.WinRAR"=>"winrar","7zip.7zip"=>"sevenzip",
            "VideoLAN.VLC"=>"vlc","Zoom.Zoom"=>"zoom","VNGCorp.Zalo"=>"zalo",_=>null
        };
        if(file is null)return null;
        try
        {
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource=new Uri($"pack://application:,,,/LamMotCham;component/Assets/Apps/{file}.png",UriKind.Absolute);
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.EndInit();bitmap.Freeze();
            BrandIcons[id]=bitmap;return bitmap;
        }
        catch {return null;} // Identified glyph remains usable when an optional resource is unavailable.
    }

    private static FrameworkElement BrandVisual(string id,string glyph,string color,double size)
    {
        var src=BrandIcon(id);
        if(src is not null)return new Image{Source=src,Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        var shortName=id switch {"CodecGuide.K-LiteCodecPack.Standard"=>"K-Lite","DucFabulous.UltraViewer"=>"UV",_=>null};
        return shortName is null?Glyph(glyph,color,size*.55):new TextBlock{Text=shortName,Foreground=Brush(color),FontSize=size*.33,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }

    private void BuildFeatureChecklist()
    {
        foreach(var feature in new[]{
            (Index:1,Title:"Cài phần mềm",Detail:"13 ứng dụng WinGet",Status:"Có sẵn",Glyph:"\uE71D",Ink:"#6142BA",Pale:"#F1EBFF"),
            (Index:2,Title:"Tối ưu Windows",Detail:"9 thiết lập cơ bản",Status:"Có sẵn",Glyph:"\uE713",Ink:"#1175A5",Pale:"#E3F4FF"),
            (Index:3,Title:"Ổ đĩa & tài khoản",Detail:"Chia ổ: chỉ xem trước",Status:"Một phần",Glyph:"\uEDA2",Ink:"#956016",Pale:"#FFF1D8"),
            (Index:4,Title:"Dọn dẹp",Detail:"Quét + dọn file tạm",Status:"Có sẵn",Glyph:"\uE74D",Ink:"#0E896F",Pale:"#E2F8ED"),
            (Index:5,Title:"Kiểm tra & bàn giao",Detail:"22 mục · xuất CSV",Status:"Có sẵn",Glyph:"\uE9D5",Ink:"#178052",Pale:"#E4F7E9"),
            (Index:6,Title:"Mô-đun & cập nhật",Detail:"Tự cập nhật: chưa có",Status:"Một phần",Glyph:"\uE895",Ink:"#7561B7",Pale:"#F0ECFB")
        })
        {
            var row=new DockPanel();
            var tile=new Border{Width=35,Height=35,CornerRadius=new CornerRadius(9),Background=Brush(feature.Ink),Child=Glyph(feature.Glyph,"#FFFFFF",17),Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Top};
            DockPanel.SetDock(tile,Dock.Left);row.Children.Add(tile);
            var labels=new StackPanel();
            labels.Children.Add(new TextBlock{Text=feature.Title,FontSize=13,FontWeight=FontWeights.Bold,Foreground=Brush("#172B45"),TextWrapping=TextWrapping.Wrap});
            labels.Children.Add(new TextBlock{Text=feature.Detail,FontSize=11,Foreground=Brush("#52667E"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)});
            labels.Children.Add(new TextBlock{Text=(feature.Status=="Có sẵn"?"✓ ":"◐ ")+feature.Status,FontSize=11,Foreground=Brush(feature.Status=="Có sẵn"?"#08784E":"#995E05"),FontWeight=FontWeights.SemiBold});
            row.Children.Add(labels);
            var b=new Button{Content=row,Background=Brush(feature.Pale),BorderBrush=Brush("#BACAE2"),BorderThickness=new Thickness(1.25),Margin=new Thickness(4),Padding=new Thickness(9),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top,MinHeight=90};
            var index=feature.Index;
            b.Click+=(_,_)=>Navigation.SelectedIndex=index;
            AutomationProperties.SetName(b,feature.Title+": "+feature.Status);
            FeaturePanel.Children.Add(b);
        }
    }

    private static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private static TextBlock Glyph(string glyph, string color, double size=20) => new()
    {
        Text=glyph, FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=size,
        Foreground=Brush(color), HorizontalAlignment=HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center, TextWrapping=TextWrapping.NoWrap
    };

    private static Border IconTile(string glyph,string color,string background) => new()
    {
        Child=Glyph(glyph,color), Background=Brush(background), Width=42, Height=42,
        CornerRadius=new CornerRadius(12), VerticalAlignment=VerticalAlignment.Top,
        Margin=new Thickness(0,0,12,0)
    };

    private static (string Glyph,string Foreground,string Background) PackageIcon(string id) => id switch
    {
        "Google.Chrome" => ("\uE774","#158763","#E2F8EC"),
        "Brave.Brave" => ("\uEA18","#C06420","#FFF0DE"),
        "Foxit.FoxitReader" => ("\uE8A5","#BE672B","#FFF0E4"),
        "Adobe.Acrobat.Reader.64-bit" => ("\uE8A5","#B34449","#FCEBE7"),
        "SumatraPDF.SumatraPDF" => ("\uE8A5","#98641B","#FFF2DE"),
        "UniKey.UniKey" => ("\uE765","#5B50DD","#EAEAFF"),
        "RARLab.WinRAR" => ("\uE7B8","#7A4AA5","#F0EAFF"),
        "7zip.7zip" => ("\uE7B8","#087F76","#DDF7F1"),
        "VideoLAN.VLC" => ("\uE768","#C06420","#FFF0DE"),
        "CodecGuide.K-LiteCodecPack.Standard" => ("\uE768","#5B50DD","#EAEAFF"),
        "Zoom.Zoom" => ("\uE722","#2373B8","#E1F0FF"),
        "VNGCorp.Zalo" => ("\uE715","#177FAF","#E2F3FC"),
        _ => ("\uE7F4","#6551B8","#F0EAFF")
    };

    private static string OperationIcon(string id) => id switch
    {
        "timezone" or "timesync" => "\uE823",
        "desktop" => "\uE7F4",
        "extensions" or "explorer" => "\uE8B7",
        "taskbar" => "\uE71D",
        "office-shortcuts" => "\uE8A5",
        "ads" => "\uEA18",
        "power" => "\uE7E8",
        _ => "\uE713"
    };

    private static string ChecklistIcon(string id) => id switch
    {
        "wifi" => "\uE701", "bluetooth" => "\uE702",
        "battery" => "\uE850", "speaker" => "\uE767",
        "mic" => "\uE720", "webcam" => "\uE722",
        "keyboard" => "\uE765", "storage" => "\uEDA2",
        "screen" or "touchpad" => "\uE7F4",
        "security" or "firewall" or "bitlocker" => "\uEA18",
        _ => "\uE9D5"
    };

    private static (Border Root, CheckBox Check, TextBlock State) CreateChoice(string title,string description,bool selected,string state,string glyph,string color,string pale,bool tileLayout=false,ImageSource? brand=null,string? packageId=null)
    {
        Grid grid = new();
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        if(tileLayout)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        else grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var tile=IconTile(glyph,color,pale);
        if(tileLayout)
        {
            tile.Width=58;tile.Height=58;tile.Background=Brush("#FFFFFF");tile.BorderThickness=new Thickness(1);tile.BorderBrush=Brush("#D2DCEB");tile.CornerRadius=new CornerRadius(12);
            tile.Child=packageId is not null?BrandVisual(packageId,glyph,color,45):brand is not null?new Image{Source=brand,Width=45,Height=45,Stretch=Stretch.Uniform}:Glyph(glyph,color,27);
        }
        if(tileLayout)Grid.SetRowSpan(tile,2);
        grid.Children.Add(tile);
        StackPanel content=new();
        content.Children.Add(new TextBlock{Text=title,FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        content.Children.Add(new TextBlock{Text=description,FontSize=12,Foreground=Brush("#64748B"),Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap});
        CheckBox check=new(){Content=content,IsChecked=selected,Margin=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetName(check,title);
        Grid.SetColumn(check,1);
        grid.Children.Add(check);
        TextBlock status=new(){Text=state,FontSize=11,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        var statusStyle=new Style(typeof(TextBlock));
        statusStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty,Brush("#5C708B")));
        var badgeStyle=new Style(typeof(Border));
        badgeStyle.Setters.Add(new Setter(Border.BackgroundProperty,Brush("#EAF0F7")));
        foreach (var group in new[]{
            (Texts:new[]{"Thành công","Đã cài","Đạt"},Ink:"#137E58",Fill:"#E1F6EB"),
            (Texts:new[]{"Lỗi"},Ink:"#B34449",Fill:"#FDEAEA"),
            (Texts:new[]{"Cần kiểm tra","Không kiểm tra được","Cần quyền quản trị"},Ink:"#925A13",Fill:"#FFF3DA"),
            (Texts:new[]{"Đang xử lý"},Ink:"#4659DD",Fill:"#EDF0FF")})
        {
            foreach (var label in group.Texts)
            {
                var textTrigger=new DataTrigger{Binding=new Binding(nameof(TextBlock.Text)){Source=status},Value=label};
                textTrigger.Setters.Add(new Setter(TextBlock.ForegroundProperty,Brush(group.Ink)));
                statusStyle.Triggers.Add(textTrigger);
                var backgroundTrigger=new DataTrigger{Binding=new Binding(nameof(TextBlock.Text)){Source=status},Value=label};
                backgroundTrigger.Setters.Add(new Setter(Border.BackgroundProperty,Brush(group.Fill)));
                badgeStyle.Triggers.Add(backgroundTrigger);
            }
        }
        status.Style=statusStyle;
        var badge=new Border{Child=status,Style=badgeStyle,CornerRadius=new CornerRadius(6),Padding=new Thickness(8,4,8,4),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(31,9,0,0)};
        if(tileLayout){Grid.SetRow(badge,1);Grid.SetColumn(badge,1);}
        else {Grid.SetColumn(badge,2);badge.Margin=new Thickness(14,0,0,0);badge.VerticalAlignment=VerticalAlignment.Center;badge.MaxWidth=145;}
        grid.Children.Add(badge);
        var cardStyle=new Style(typeof(Border));
        cardStyle.Setters.Add(new Setter(Border.BackgroundProperty,Brush("#F4F7FC")));
        cardStyle.Setters.Add(new Setter(Border.BorderBrushProperty,Brush("#CCD8EA")));
        var selectTrigger=new DataTrigger{Binding=new Binding(nameof(CheckBox.IsChecked)){Source=check},Value=true};
        selectTrigger.Setters.Add(new Setter(Border.BackgroundProperty,Brush(pale)));
        selectTrigger.Setters.Add(new Setter(Border.BorderBrushProperty,Brush(color)));
        cardStyle.Triggers.Add(selectTrigger);
        return (new Border{Child=grid,Style=cardStyle,CornerRadius=new CornerRadius(12),Padding=new Thickness(12),Margin=new Thickness(4,3,4,4),BorderThickness=new Thickness(1.4)},check,status);
    }

    private void BuildModules()
    {
        foreach (var module in new[]{
            ("\uE71D","Phần mềm WinGet","Danh mục 13 ứng dụng","#4F46CF","#EAEAFF"),
            ("\uE713","Windows cơ bản","Các thiết lập có xác nhận","#177FAF","#E2F3FC"),
            ("\uE7F4","Thông tin thiết bị","Đọc cấu hình Windows","#2373B8","#E1F0FF"),
            ("\uE74D","File tạm","Quét và dọn có kiểm soát","#087E68","#E1F8F0"),
            ("\uE9D5","Checklist bàn giao","22 mục và xuất CSV","#138260","#E4F8F0"),
            ("\uEDA2","Xem trước ổ đĩa","Không ghi phân vùng","#98641B","#FFF2DE")})
        {
            var panel=new DockPanel();
            var tile=IconTile(module.Item1,module.Item4,module.Item5);
            DockPanel.SetDock(tile,Dock.Left);
            panel.Children.Add(tile);
            var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            labels.Children.Add(new TextBlock{Text=module.Item2,FontWeight=FontWeights.SemiBold,FontSize=14});
            labels.Children.Add(new TextBlock{Text=module.Item3,FontSize=12,Foreground=Brush("#64748B"),Margin=new Thickness(0,5,0,0)});
            panel.Children.Add(labels);
            ModulesPanel.Children.Add(new Border{Child=panel,Background=Brush("#F7F9FD"),CornerRadius=new CornerRadius(12),Padding=new Thickness(13),Margin=new Thickness(4),BorderBrush=Brush("#CCD8EA"),BorderThickness=new Thickness(1)});
        }
    }

    private void UpdateSummary()
    {
        int packages=_packages.Count(p=>p.Check.IsChecked==true), ops=_operations.Count(p=>p.Check.IsChecked==true), checks=_checks.Count(p=>p.Check.IsChecked==true);
        SummaryPackages.Text=packages.ToString(); SummaryOperations.Text=ops.ToString();
        SummaryChecks.Text=$"{checks}/{_checks.Count}";
        PackageCount.Text=$"Đã chọn {packages} / {_packages.Count} ứng dụng";
        ChecklistProgressText.Text=$"{checks} / {_checks.Count} mục đạt";
        ChecklistProgress.Value=_checks.Count==0?0:100d*checks/_checks.Count;
        OverviewCheckProgress.Value=ChecklistProgress.Value;
        OverviewPackageProgress.Value=PackageSelectionProgress.Value=_packages.Count==0?0:100d*packages/_packages.Count;
        OverviewOperationProgress.Value=OperationSelectionProgress.Value=_operations.Count==0?0:100d*ops/_operations.Count;
        SelectedIconsPanel.Children.Clear();
        foreach(var entry in _packages.Where(x=>x.Check.IsChecked==true))
        {
            var icon=PackageIcon(entry.Package.Id);
            var chip=new Border{Width=33,Height=33,CornerRadius=new CornerRadius(7),Background=Brush("#FFFFFF"),Margin=new Thickness(0,0,5,5),Child=BrandVisual(entry.Package.Id,icon.Glyph,icon.Foreground,26),ToolTip=entry.Package.Name};
            AutomationProperties.SetName(chip,entry.Package.Name);
            SelectedIconsPanel.Children.Add(chip);
        }
        if(packages==0)SelectedIconsPanel.Children.Add(new TextBlock{Text="Chưa chọn ứng dụng",Foreground=Brush("#FFFFFF"),FontSize=12});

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
        RunProgress.Value=0;RunProgressText.Text=$"0 / {total} tác vụ đã xử lý";
        RunPercent.Text="0%"; RunPhaseText.Text="Đang thực hiện"; RunCurrentTask.Text="Đang chuẩn bị hàng đợi...";
        RunSuccess.Text=RunError.Text=RunSkipped.Text=RunReview.Text="0";
        RunProgress.Foreground=Brush("#4659DD");
        try
        {
            bool winget=packages.Length==0||await _installer.IsAvailableAsync();
            foreach(var package in packages)
            {
                if(_stopRequested)break;
                StatusText.Text=$"Đang xử lý {package.Name}...";
                RunCurrentTask.Text="Đang cài / xác minh: "+package.Name;
                var row=_packages.First(x=>x.Package.Id==package.Id);row.State.Text="Đang xử lý";
                AddLog("Đang xử lý: "+package.Name,"#4659DD","\uE895");
                TaskResult result=winget?await _installer.InstallAsync(package):TaskResult.Skip("WinGet không khả dụng.");
                row.State.Text=result.State==TaskState.Succeeded?"Đã cài":StateLabel(result.State);
                Record(package.Id,package.Name,result);
            }
            foreach(var op in operations)
            {
                if(_stopRequested)break;
                StatusText.Text="Đang thiết lập "+op.Title+"...";
                RunCurrentTask.Text="Đang thiết lập: "+op.Title;
                var row=_operations.First(x=>x.Operation.Id==op.Id);row.State.Text="Đang xử lý";
                AddLog("Đang thiết lập: "+op.Title,"#4659DD","\uE895");
                var result=await Task.Run(()=>_windows.ExecuteAsync(op));
                row.State.Text=StateLabel(result.State);
                Record(op.Id,op.Title,result);
            }
        }
        catch(Exception ex){AddLog("Dừng do lỗi: "+ex.Message,"#B34449","\uE783");RunPhaseText.Text="Lỗi phiên chạy";RunCurrentTask.Text="Đã dừng do lỗi; xem nhật ký";}
        finally
        {
            _isRunning=false;SetBusy(false);
            RunProgressText.Text=$"{finished} / {total} tác vụ đã xử lý";
            if (RunPhaseText.Text!="Lỗi phiên chạy")
            {
                RunPhaseText.Text=_stopRequested?"Đã dừng":failed+review>0?"Cần kiểm tra":skipped>0?"Có mục bỏ qua":"Đã xử lý";
                RunCurrentTask.Text=_stopRequested?"Dừng an toàn sau tác vụ hiện tại":"Phiên thiết lập kết thúc · xem nhật ký";
            }
            RunProgress.Foreground=Brush(_stopRequested||failed+review>0||RunPhaseText.Text=="Lỗi phiên chạy"?"#C98A31":skipped>0?"#65768C":"#17A47B");
            StatusText.Text=_stopRequested?$"Đã dừng sau tác vụ hiện tại. {finished}/{total} đã xử lý.":"Phiên thiết lập kết thúc. Xem nhật ký và các mục cần kiểm tra.";
        }
        void Record(string id,string name,TaskResult result)
        {
            finished++;
            switch(result.State){case TaskState.Succeeded:success++;break;case TaskState.Failed:failed++;break;case TaskState.Skipped:skipped++;break;case TaskState.Attention:review++;break;}
            RunProgress.Value=100d*finished/total;RunPercent.Text=$"{RunProgress.Value:0}%";
            RunProgressText.Text=$"{finished} / {total} tác vụ đã xử lý";
            RunSuccess.Text=success.ToString();RunError.Text=failed.ToString();RunSkipped.Text=skipped.ToString();RunReview.Text=review.ToString();
            var (ink,glyph)=result.State switch
            {
                TaskState.Succeeded=>("#138260","\uE73E"),
                TaskState.Failed=>("#B34449","\uE783"),
                TaskState.Attention=>("#925A13","\uE7BA"),
                _=>("#526883","\uE72A")
            };
            AddLog($"{StateLabel(result.State)} · {name} · {result.Message}",ink,glyph);
            try{LocalPaths.Log($"{id}: {result.State}");}catch{}
        }
    }

    private static string StateLabel(TaskState state)=>state switch
    {TaskState.Succeeded=>"Thành công",TaskState.Skipped=>"Bỏ qua",TaskState.Attention=>"Cần kiểm tra",_=>"Lỗi"};
    private void AddLog(string text,string color="#526883",string glyph="\uE8A5")
    {
        var row=new DockPanel{Margin=new Thickness(5,5,5,5),LastChildFill=true};
        var icon=Glyph(glyph,color,16);icon.Margin=new Thickness(0,3,9,0);icon.VerticalAlignment=VerticalAlignment.Top;
        DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
        var labels=new StackPanel();
        labels.Children.Add(new TextBlock{Text=DateTime.Now.ToString("HH:mm:ss"),Foreground=Brush("#64748B"),FontSize=10});
        labels.Children.Add(new TextBlock{Text=text,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,2,0,0)});
        row.Children.Add(labels);
        var item=new ListBoxItem{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(4)};
        ExecutionList.Items.Add(item);ExecutionList.ScrollIntoView(item);
    }
    private void Stop_Click(object sender,RoutedEventArgs e)
    {
        _stopRequested=true;StopButton.IsEnabled=false;RunPhaseText.Text="Đang dừng";StatusText.Text="Sẽ dừng khi tác vụ hiện tại hoàn tất. Không ngắt trình cài.";
    }

    private async void ReadDisk_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;SetBusy(true);StatusText.Text="Đang đọc ổ đĩa và BitLocker...";
        try
        {
            var values=await Task.Run(()=>_disk.Volumes());
            VolumesText.Text=values.Count==0?"Không tìm thấy ổ cục bộ sẵn sàng.":$"{values.Count} ổ cục bộ sẵn sàng";
            VolumePanel.Children.Clear();
            foreach(var volume in values)
            {
                var title=new TextBlock{Text=$"{volume.Letter}  {volume.Label} · {volume.FileSystem}",FontWeight=FontWeights.SemiBold,FontSize=14};
                var detail=new TextBlock{Text=$"{FormatSize(volume.FreeBytes)} trống / {FormatSize(volume.SizeBytes)}",FontSize=12,Foreground=Brush("#64748B"),Margin=new Thickness(0,4,0,6)};
                double used=volume.SizeBytes>0?Math.Clamp(100d*(volume.SizeBytes-volume.FreeBytes)/volume.SizeBytes,0,100):0;
                var bar=new ProgressBar{Minimum=0,Maximum=100,Value=used,Height=10,Foreground=Brush(used>90?"#D38B38":"#4659DD")};
                var labels=new StackPanel();labels.Children.Add(title);labels.Children.Add(detail);labels.Children.Add(bar);
                var panel=new DockPanel();var tile=IconTile("\uEDA2","#177FAF","#E2F3FC");DockPanel.SetDock(tile,Dock.Left);panel.Children.Add(tile);panel.Children.Add(labels);
                VolumePanel.Children.Add(new Border{Child=panel,Padding=new Thickness(12),Margin=new Thickness(0,0,0,8),Background=Brush("#F7F9FD"),CornerRadius=new CornerRadius(10)});
            }
            BitLockerText.Text="BitLocker C: "+await DiskService.EncryptionStatusAsync();
            StatusText.Text="Đã đọc thông tin ổ đĩa. Không thay đổi dữ liệu.";
        }catch(Exception ex){StatusText.Text="Không đọc được: "+ex.Message;}
        finally{SetBusy(false);}
    }
    private async void PreviewDisk_Click(object sender,RoutedEventArgs e)
    {
        if(_busy)return;
        PartitionVisual.Visibility=Visibility.Collapsed;
        if(!int.TryParse(PartitionInput.Text,out int size)){PartitionPreview.Text="Nhập dung lượng D bằng số nguyên GiB.";return;}
        SetBusy(true);StatusText.Text="Đang kiểm tra giới hạn phân vùng...";
        try
        {
            var disk=await _disk.InspectAsync();
            if(!disk.Eligible){PartitionPreview.Text="Không thể lập phương án: "+disk.Reason;return;}
            var plan=DiskService.Preview(disk,size);
            PartitionPreview.Text=$"Hiện tại C: {FormatSize(disk.CurrentBytes)}, trống {FormatSize(disk.FreeBytes)}\nDự kiến C: {FormatSize(plan.NewCBytes)} · D: {FormatSize(plan.NewDBytes)}\nBản thử nghiệm không ghi phân vùng.";
            PreviewCColumn.Width=new GridLength(plan.NewCBytes/(double)disk.CurrentBytes,GridUnitType.Star);
            PreviewDColumn.Width=new GridLength(plan.NewDBytes/(double)disk.CurrentBytes,GridUnitType.Star);
            PartitionVisual.Visibility=Visibility.Visible;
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
        StatusDot.Fill=Brush(busy?"#5064EB":"#17A47B");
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
