using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LamMotCham.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow();
        var root = (FrameworkElement)window.Content;
        string directory=Path.GetFullPath(args.Length>0?args[0]:"ui-review");
        Directory.CreateDirectory(directory);
        T Get<T>(string name) where T:FrameworkElement =>
            window.FindName(name) as T ?? throw new InvalidOperationException($"Missing {name}");
        void Check(bool value,string message)
        {
            if(!value)throw new InvalidOperationException(message);
            Console.WriteLine("PASS: "+message);
        }
        IEnumerable<FrameworkElement> Descendants(FrameworkElement element)
        {
            yield return element;
            IEnumerable<FrameworkElement> children=element switch{
                Panel panel=>panel.Children.OfType<FrameworkElement>(),
                Decorator decorator when decorator.Child is FrameworkElement child=>new[]{child},
                ContentControl control when control.Content is FrameworkElement content=>new[]{content},
                _=>Array.Empty<FrameworkElement>()
            };
            foreach(var child in children)
                foreach(var nested in Descendants(child)) yield return nested;
        }
        var software=Get<StackPanel>("SoftwarePanel");
        Check(software.Children.Count==6,"Six separate software category frames");
        Check(Descendants(software).OfType<CheckBox>().Count()==13,"Software cards match 13-package catalog");
        Check(Descendants(software).OfType<Image>().Count()==11,"Eleven offline brand-art resources successfully decoded");
        Check(Descendants(Get<StackPanel>("OperationsPanel")).OfType<CheckBox>().Count()==9,"Nine grouped operation cards");
        Check(Get<UniformGrid>("ModulesPanel").Children.Count==6,"Six module cards");
        Check(Get<UniformGrid>("FeaturePanel").Children.Count==6,"Overview feature checklist: six linked groups");
        Check(Get<WrapPanel>("SelectedIconsPanel").Children.Count==8,"Default selection shows eight icons");
        Check(Get<ProgressBar>("RunProgress").Value==0 && Get<TextBlock>("RunPercent").Text=="0%","Initial progress is zero, not fabricated");
        var checks=Get<StackPanel>("ChecklistPanel");
        Check(checks.Children.Count==2 && Descendants(checks).OfType<CheckBox>().Count()==22,"Two checklist frames contain all 22 items");
        var check=Descendants(checks).OfType<CheckBox>().First();
        check.IsChecked=true;
        Check(Get<TextBlock>("SummaryChecks").Text=="1/22","Checking item updates overview");
        Check(Math.Abs(Get<ProgressBar>("OverviewCheckProgress").Value-100d/22)<.01,"Checklist percentage updates");
        check.IsChecked=false;
        Check(Get<TextBlock>("SummaryChecks").Text=="0/22","Unchecking item updates overview");
        // Replace CI machine labels in exported review images only. This never runs in the distributed app.
        Get<TextBlock>("DeviceInfo").Text="LAPTOP-DEMO\nWindows 11 · x64\nTài khoản: Kỹ thuật viên";
        Get<TextBlock>("AccountText").Text="Kỹ thuật viên · Minh họa";
        Get<TextBox>("ComputerNameInput").Text="LAPTOP-DEMO";
        var navigation=Get<ListBox>("Navigation");
        var pages=Get<TabControl>("Pages");
        ((Button)Get<UniformGrid>("FeaturePanel").Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(pages.SelectedIndex==1,"Feature card navigates to its screen");
        var package=Descendants(software).OfType<CheckBox>().First();
        package.IsChecked=false;
        Check(Get<WrapPanel>("SelectedIconsPanel").Children.Count==7 && Get<TextBlock>("SummaryPackages").Text=="7","Brand strip follows selection");
        package.IsChecked=true;
        foreach(var index in Enumerable.Range(0,7))
        {
            navigation.SelectedIndex=index;
            Check(pages.SelectedIndex==index,$"Navigation selects screen {index+1}");
            root.Measure(new Size(1280,840));
            root.Arrange(new Rect(0,0,1280,840));
            root.UpdateLayout();
            var image=new RenderTargetBitmap(1280,840,96,96,PixelFormats.Pbgra32);
            image.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output=File.Create(Path.Combine(directory,$"screen-{index+1}.png"));
            encoder.Save(output);
        }
        window.Close();
        app.Shutdown();
        return 0;
    }
}
