using GeoKernel.Examples.GeoAi;
using GeoKernel.Examples.PointCloudClassification;
using GeoKernel.NET.WinForms;

namespace GeoKernel.PointCloudClassification.Winforms;

/// <summary>
/// Classify every point of an aerial LiDAR crop with a GeoKernel AI model and compare the result with the
/// provider's own classes in the 3D viewer.
/// </summary>
internal sealed class MainForm : Form
{
    readonly ClassificationSession session = new();
    readonly string? sampleArchive, modelArchive;
    readonly GeoKernelViewer3DControl viewer = new() { PointCloudPreview = true, Dock = DockStyle.Fill };
    readonly ComboBox provider = Choice("CPU", "CUDA (falls back to CPU)");
    readonly ComboBox display = Choice("AI classes", "Source classes (swisstopo)", "Height", "Intensity");
    readonly Button classify = new() { Text = "Classify with AI", Width = 400, Height = 30 };
    readonly ProgressBar progress = new() { Width = 400, Maximum = 100 };
    readonly ListView table = new() { View = View.Details, Width = 400, Height = 250, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
    readonly Label summary = Caption("Not classified yet.");
    readonly ToolStripStatusLabel status = new() { Text = "Preparing the point cloud and the model…", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly ImageList swatches = new() { ImageSize = new Size(14, 14) };
    string? loaded;
    bool classified, busy, framed;

    public MainForm(string? sampleArchive, string? modelArchive)
    {
        this.sampleArchive = sampleArchive;
        this.modelArchive = modelArchive;
        Text = "PointCloudClassification — GeoKernel";
        ExampleIcon.Apply(this);
        ClientSize = new Size(1360, 860);
        StartPosition = FormStartPosition.CenterScreen;
        display.SelectedIndex = 1;
        table.SmallImageList = swatches;
        foreach (var (header, width) in new[] { ("Class", 158), ("AI points", 64), ("Share", 46), ("Source points", 80), ("IoU", 44) })
            table.Columns.Add(header, width, header == "Class" ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, Width = 430, Padding = new Padding(12),
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true
        };
        var reset = new Button { Text = "Reset view", Width = 400 };
        var title = Caption("Zurich, swissSURFACE3D\n300 × 300 m aerial LiDAR crop");
        title.Font = new Font(Font, FontStyle.Bold);
        panel.Controls.AddRange([
            title, Caption("Run on"), provider, classify, progress, Caption("Display"), display, table, summary,
            Caption("The model labels every point; the preview shows 250,000 evenly sampled points, the same ones for the AI " +
                    "and the source classes. IoU compares with the provider's classes mapped to the model's classes (3/4/5 " +
                    "vegetation, 1 other). Point cloud: swisstopo swissSURFACE3D (free geodata, attribution required). Model: " +
                    "GeoKernel, trained on IGN FRACTAL (Etalab Open Licence 2.0)."),
            Caption("Left drag: pan\nWheel/right drag: zoom\nMiddle/Ctrl+left drag: orbit\nShift+left drag: look"), reset
        ]);
        var strip = new StatusStrip();
        strip.Items.Add(status);
        Controls.Add(viewer);
        Controls.Add(panel);
        Controls.Add(strip);
        SetBusy(true);
        classify.Click += async (_, _) => await ClassifyAsync();
        display.SelectedIndexChanged += async (_, _) => await ShowDisplayAsync();
        reset.Click += (_, _) => Perform(viewer.ResetCamera);
        Shown += async (_, _) => await StartAsync();
    }

    static ComboBox Choice(params string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400 };
        box.Items.AddRange(items);
        box.SelectedIndex = 0;
        return box;
    }

    static Label Caption(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(400, 0), Margin = new Padding(0, 8, 0, 4) };

    void Perform(Action action)
    {
        try { action(); }
        catch (Exception error) { status.Text = error.Message; }
    }

    void SetBusy(bool on)
    {
        busy = on;
        bool ready = session.InputPath != null;
        classify.Enabled = !on && ready;
        provider.Enabled = !on;
        display.Enabled = !on && ready;
    }

    void Fail(string title, Exception error)
    {
        status.Text = title;
        MessageBox.Show(this, error.Message, "PointCloudClassification", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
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
            report = await session.ClassifyAsync(choice, new Progress<int>(value => progress.Value = Math.Clamp(value, 0, 100)));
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
        Fill(report);
        display.SelectedIndex = 0;  // ignored while busy; shown below
        await ShowDisplayAsync(force: true);
        status.Text = "Classified file: " + session.OutputPath;
    }

    void Fill(ClassificationReport report)
    {
        table.BeginUpdate();
        table.Items.Clear();
        swatches.Images.Clear();
        foreach (var row in report.Rows)
        {
            var (r, g, b) = ClassificationSession.ClassColor(row.Code);
            var swatch = new Bitmap(14, 14);
            using (var graphics = Graphics.FromImage(swatch)) graphics.Clear(Color.FromArgb(r, g, b));
            swatches.Images.Add(swatch);
            var item = new ListViewItem(row.Label, swatches.Images.Count - 1);
            item.SubItems.AddRange([row.PointsText, row.ShareText, row.ReferenceText, row.IouText]);
            table.Items.Add(item);
        }
        table.EndUpdate();
        summary.Text = report.Summary;
    }
}
