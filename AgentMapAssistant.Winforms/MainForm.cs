using GeoKernel.Examples.AgentMap;
using GeoKernel.Examples.GeoAi;
using GeoKernel.NET.WinForms;

namespace GeoKernel.AgentMapAssistant.Winforms;

/// <summary>
/// Natural-language map requests as validated, previewed and recorded workflows. A planner (an LLM or
/// the offline demo) proposes a workflow DSL v2 plan; GeoKernel validates it, the plan is shown before
/// anything runs, steps that change data need the user's confirmation of that exact plan, and every
/// executed workflow is undoable and recorded with hash-chained provenance. The chat is GeoKernel.NET's
/// <see cref="GisAgentPanel"/>.
/// </summary>
internal sealed class MainForm : Form
{
    const string Title = "Agent Map Assistant";

    readonly AgentDemo demo = AgentDemo.Load();
    readonly GeoKernelViewerControl viewer = new() { Dock = DockStyle.Fill };
    readonly GisAgentPanel agent = new() { Dock = DockStyle.Fill };
    readonly bool smoke;

    public MainForm(bool smoke)
    {
        this.smoke = smoke;
        Text = Title;
        ExampleIcon.Apply(this);
        ClientSize = new Size(1360, 820);
        StartPosition = FormStartPosition.CenterScreen;

        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
        var fullExtent = new ToolStripButton("Full Extent");
        fullExtent.Click += (_, _) => viewer.FullExtent();
        toolbar.Items.Add(fullExtent);

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
        split.Panel1.Controls.Add(viewer);
        split.Panel2.Controls.Add(agent);
        Controls.Add(split);
        Controls.Add(toolbar);
        Load += (_, _) => { split.SplitterDistance = Math.Max(400, split.Width - 460); };
        Shown += (_, _) => Initialize();
    }

    /// <summary>Set by --smoke: 0 when every prepared request ran, 1 otherwise.</summary>
    public int SmokeResult { get; private set; }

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
                SmokeResult = 1;
                Close();
                return;
            }
            MessageBox.Show(this, "The map could not be prepared:\n" + e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
