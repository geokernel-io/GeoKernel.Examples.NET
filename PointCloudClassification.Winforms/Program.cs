namespace GeoKernel.PointCloudClassification.Winforms;

internal static class Program
{
    // PointCloudClassification.Winforms.exe [--sample-archive <zip>] [--model-archive <zip>]
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(Option(args, "--sample-archive"), Option(args, "--model-archive")));
    }

    static string? Option(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? Path.GetFullPath(args[index + 1]) : null;
    }
}
