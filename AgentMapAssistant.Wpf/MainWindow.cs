using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeoKernel.Examples.AgentMap;
using GeoKernel.Examples.GeoAi;
using GeoKernel.NET.Wpf.Controls;

namespace GeoKernel.AgentMapAssistant.Wpf;

/// <summary>
/// Natural-language map requests as validated, previewed and recorded workflows. A planner (an LLM or
/// the offline demo) proposes a workflow DSL v2 plan; GeoKernel validates it, the plan is shown before
/// anything runs, steps that change data need the user's confirmation of that exact plan, and every
/// executed workflow is undoable and recorded with hash-chained provenance. The chat is GeoKernel.NET's
/// <see cref="GisAgentPanel"/>.
/// </summary>
public sealed class MainWindow : Window
{
    const string Title_ = "Agent Map Assistant";

    readonly AgentDemo demo = AgentDemo.Load();
    readonly GeoKernelViewerControl viewer = new();
    readonly GisAgentPanel agent = new();
    readonly bool smoke;

    public MainWindow(bool smoke)
    {
        this.smoke = smoke;
        Title = Title_;
        ExampleIcon.Apply(this);
        Width = 1376;
        Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var fullExtent = new Button { Content = "Full Extent", Padding = new Thickness(10, 3, 10, 3) };
        fullExtent.Click += (_, _) => viewer.FullExtent();
        var toolbar = new ToolBar();
        ToolBarTray.SetIsLocked(toolbar, true);
        toolbar.Items.Add(fullExtent);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(460) });
        var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Gainsboro };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(agent, 2);
        content.Children.Add(viewer);
        content.Children.Add(splitter);
        content.Children.Add(agent);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(content);
        Content = root;

        ContentRendered += (_, _) => Initialize();
        Closed += (_, _) => agent.Dispose();
    }

    void Initialize()
    {
        try
        {
            demo.LoadNeighbourhood(viewer);
            var conversation = agent.Attach(viewer, demo.Options());
            if (smoke)
            {
                Console.WriteLine(demo.Smoke(conversation));
                Console.WriteLine("smoke: passed");
                Close();
            }
        }
        catch (Exception e)
        {
            if (smoke)
            {
                Console.Error.WriteLine("smoke: failed: " + e.Message);
                Environment.ExitCode = 1;
                Close();
                return;
            }
            MessageBox.Show(this, "The map could not be prepared:\n" + e.Message, Title_, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
