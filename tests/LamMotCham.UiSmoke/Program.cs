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
        Check(Get<UniformGrid>("SoftwarePanel").Children.Count==13,"Software cards match 13-package catalog");
        Check(Get<StackPanel>("OperationsPanel").Children.Count==9,"Nine operation cards");
        Check(Get<UniformGrid>("ModulesPanel").Children.Count==6,"Six module cards");
        Check(Get<ProgressBar>("RunProgress").Value==0 && Get<TextBlock>("RunPercent").Text=="0%","Initial progress is zero, not fabricated");
        var checks=Get<StackPanel>("ChecklistPanel");
        var row=checks.Children.OfType<Border>().First();
        var check=((Grid)row.Child).Children.OfType<CheckBox>().Single();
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
