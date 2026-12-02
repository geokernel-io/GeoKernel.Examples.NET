namespace GeoKernel.AgentMapAssistant.Winforms;

internal static class Program
{
    // AgentMapAssistant.Winforms.exe [--smoke]   (--smoke: run the prepared requests, print the results, quit)
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            var form = new MainForm(args.Contains("--smoke"));
            Application.Run(form);
            return form.SmokeResult;
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "Agent Map Assistant", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
