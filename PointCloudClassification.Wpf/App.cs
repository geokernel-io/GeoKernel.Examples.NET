using System.IO;
using System.Windows;

namespace GeoKernel.PointCloudClassification.Wpf;

internal sealed class App : Application
{
    // PointCloudClassification.Wpf.exe [--sample-archive <zip>] [--model-archive <zip>]
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            new App().Run(new MainWindow(Option(args, "--sample-archive"), Option(args, "--model-archive")));
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "PointCloudClassification", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    static string? Option(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? Path.GetFullPath(args[index + 1]) : null;
    }
}
