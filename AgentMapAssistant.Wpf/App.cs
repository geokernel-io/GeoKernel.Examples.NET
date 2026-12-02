using System.Windows;

namespace GeoKernel.AgentMapAssistant.Wpf;

public sealed class App : Application
{
    // AgentMapAssistant.Wpf.exe [--smoke]   (--smoke: run the prepared requests, print the results, quit)
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            new App().Run(new MainWindow(args.Contains("--smoke")));
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "Agent Map Assistant", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
