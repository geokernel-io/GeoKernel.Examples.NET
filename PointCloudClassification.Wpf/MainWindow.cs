using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using GeoKernel.Examples.GeoAi;
using GeoKernel.Examples.PointCloudClassification;
using GeoKernel.NET.Wpf.Controls;

namespace GeoKernel.PointCloudClassification.Wpf;

/// <summary>A class table row with its viewer colour.</summary>
internal sealed record ClassItem(ClassRow Row, Brush Swatch)
{
    public string Label => Row.Label;
    public string PointsText => Row.PointsText;
    public string ShareText => Row.ShareText;
    public string ReferenceText => Row.ReferenceText;
    public string IouText => Row.IouText;
}

/// <summary>
/// Classify every point of an aerial LiDAR crop with a GeoKernel AI model and compare the result with the
/// provider's own classes in the 3D viewer.
/// </summary>
internal sealed class MainWindow : Window
{
    readonly ClassificationSession session = new();
    readonly string? sampleArchive, modelArchive;
    readonly GeoKernelViewer3DControl viewer = new() { PointCloudPreview = true };
    readonly ComboBox provider = Choice("CPU", "CUDA (falls back to CPU)");
    readonly ComboBox display = Choice("AI classes", "Source classes (swisstopo)", "Height", "Intensity");
    readonly Button classify = new() { Content = "Classify with AI", Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 4) };
    readonly ProgressBar progress = new() { Height = 18, Maximum = 100 };
    readonly ListView table = new() { Height = 250, Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock summary = Caption("Not classified yet."), status = new() { Text = "Preparing the point cloud and the model…" };
    string? loaded;
    bool classified, busy, framed, started;

    public MainWindow(string? sampleArchive, string? modelArchive)
    {
        this.sampleArchive = sampleArchive;
        this.modelArchive = modelArchive;
        Title = "PointCloudClassification — GeoKernel";
        ExampleIcon.Apply(this);
        Width = 1360;
        Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        display.SelectedIndex = 1;

        var grid = new GridView();
        var swatch = new FrameworkElementFactory(typeof(StackPanel));
        swatch.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var box = new FrameworkElementFactory(typeof(Border));
        box.SetValue(WidthProperty, 12.0);
        box.SetValue(HeightProperty, 12.0);
        box.SetValue(MarginProperty, new Thickness(0, 0, 6, 0));
        box.SetBinding(Border.BackgroundProperty, new Binding("Swatch"));
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding("Label"));
        swatch.AppendChild(box);
        swatch.AppendChild(label);
        grid.Columns.Add(new GridViewColumn { Header = "Class", Width = 160, CellTemplate = new DataTemplate { VisualTree = swatch } });
        foreach (var (header, path, width) in new[] { ("AI points", "PointsText", 66.0), ("Share", "ShareText", 50.0), ("Source points", "ReferenceText", 80.0), ("IoU", "IouText", 44.0) })
        {
            var cell = new FrameworkElementFactory(typeof(TextBlock));
            cell.SetBinding(TextBlock.TextProperty, new Binding(path));
            cell.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
            cell.SetValue(WidthProperty, width - 12);
            grid.Columns.Add(new GridViewColumn { Header = header, Width = width, CellTemplate = new DataTemplate { VisualTree = cell } });
        }
        table.View = grid;

        var panel = new StackPanel { Margin = new Thickness(12) };
        var title = Caption("Zurich, swissSURFACE3D\n300 × 300 m aerial LiDAR crop");
        title.FontWeight = FontWeights.SemiBold;
        var reset = new Button { Content = "Reset view", Padding = new Thickness(6), Margin = new Thickness(0, 8, 0, 0) };
        foreach (UIElement element in new UIElement[] {
            title, Caption("Run on"), provider, classify, progress, Caption("Display"), display, table, summary,
            Caption("The model labels every point; the preview shows 250,000 evenly sampled points, the same ones for the AI " +
                    "and the source classes. IoU compares with the provider's classes mapped to the model's classes (3/4/5 " +
                    "vegetation, 1 other). Point cloud: swisstopo swissSURFACE3D (free geodata, attribution required). Model: " +
                    "GeoKernel, trained on IGN FRACTAL (Etalab Open Licence 2.0)."),
            Caption("Left drag: pan\nWheel/right drag: zoom\nMiddle/Ctrl+left drag: orbit\nShift+left drag: look"), reset })
            panel.Children.Add(element);
        var side = new ScrollViewer { Width = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)), Content = panel };
        var bar = new System.Windows.Controls.Primitives.StatusBar();
        bar.Items.Add(status);
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(bar);
        root.Children.Add(side);
        root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x09, 0x0F, 0x16)), Child = viewer });
        Content = root;

        SetBusy(true);
        classify.Click += async (_, _) => await ClassifyAsync();
        display.SelectionChanged += async (_, _) => await ShowDisplayAsync();
        reset.Click += (_, _) => Perform(viewer.ResetCamera);
        Loaded += async (_, _) => { if (!started) { started = true; await StartAsync(); } };
    }

    static ComboBox Choice(params string[] items) => new() { ItemsSource = items, SelectedIndex = 0 };
    static TextBlock Caption(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };

    void Perform(Action action)
    {
        try { action(); }
        catch (Exception error) { status.Text = error.Message; }
    }

    void SetBusy(bool on)
    {
        busy = on;
        bool ready = session.InputPath != null;
        classify.IsEnabled = !on && ready;
        provider.IsEnabled = !on;
        display.IsEnabled = !on && ready;
    }

    void Fail(string title, Exception error)
    {
        status.Text = title;
        MessageBox.Show(this, error.Message, "PointCloudClassification", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    async Task StartAsync()
    {
        try
        {
            await session.PrepareAsync(sampleArchive, modelArchive, new Progress<string>(text => status.Text = text), CancellationToken.None);
        }
        catch (Exception error)
        {
            Fail("Sample or model unavailable. Restart to retry.", error);
            return;
        }
        status.Text = "Reading the point cloud preview…";
        await ShowDisplayAsync(force: true);
    }

    async Task ShowDisplayAsync(bool force = false)
    {
        if (session.InputPath == null || (busy && !force)) return;
        int choice = display.SelectedIndex;
        string path = choice == 0 && classified ? session.OutputPath! : session.InputPath;
        var style = choice <= 1 ? PointCloudStyle3D.Classification : choice == 2 ? PointCloudStyle3D.Height : PointCloudStyle3D.Intensity;
        SetBusy(true);
        try
        {
            if (path != loaded)
            {
                await viewer.LoadPointCloudAsync(path, ClassificationSession.PreviewPoints);
                loaded = path;
                if (!framed) { framed = true; viewer.ResetCamera(); }
                var state = viewer.GetPointCloudState();
                status.Text = $"{(path == session.OutputPath ? "AI classes" : "Source")}: {state.Total:N0} points, preview {state.Sample:N0}.";
            }
            viewer.SetPointCloudStyle(style);
        }
        catch (Exception error)
        {
            loaded = null;
            status.Text = error.Message;
        }
        finally { SetBusy(false); }
    }

    async Task ClassifyAsync()
    {
        if (busy || session.InputPath == null) return;
        SetBusy(true);
        progress.Value = 0;
        status.Text = "Classifying every point…";
        ClassificationReport report;
        try
        {
            var choice = provider.SelectedIndex == 0 ? AIExecutionProvider.CPU : AIExecutionProvider.CUDA;
            report = await session.ClassifyAsync(choice, new Progress<int>(value => progress.Value = value));
        }
        catch (Exception error)
        {
            progress.Value = 0;
            SetBusy(false);
            Fail("Classification failed.", error);
            return;
        }
        progress.Value = 100;
        classified = true;
        loaded = null;
        table.ItemsSource = report.Rows.Select(row =>
        {
            var (r, g, b) = ClassificationSession.ClassColor(row.Code);
            return new ClassItem(row, new SolidColorBrush(Color.FromRgb(r, g, b)));
        }).ToList();
        summary.Text = report.Summary;
        display.SelectedIndex = 0;  // ignored while busy; shown below
        await ShowDisplayAsync(force: true);
        status.Text = "Classified file: " + session.OutputPath;
    }
}
