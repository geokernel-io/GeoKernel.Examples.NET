using System.IO;
using System.Text.Json.Nodes;
#if AGENT_WPF
using GeoKernel.NET.Wpf.Controls;
#else
using GeoKernel.NET.WinForms;
#endif

namespace GeoKernel.Examples.AgentMap;

/// <summary>A prepared sample request and the workflow DSL v2 proposal an LLM would return for it.</summary>
public sealed record DemoRequest(string Request, string Proposal);

/// <summary>
/// The sample data folder: grounding notes, prepared plans and the neighbourhood layers. The chat itself is
/// GeoKernel.NET's <c>GisAgentPanel</c> (WinForms and WPF); this class only supplies its options.
/// </summary>
public sealed class AgentDemo
{
    public string DataDirectory { get; }
    public string GroundingNotes { get; }
    public IReadOnlyList<DemoRequest> Requests { get; }

    AgentDemo(string directory, string notes, IReadOnlyList<DemoRequest> requests) =>
        (DataDirectory, GroundingNotes, Requests) = (directory, notes, requests);

    public static AgentDemo Load()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "data");
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "agent-demo.json")))!.AsObject();
        var requests = root["requests"]!.AsArray()
            .Select(item => new DemoRequest(item!["request"]!.GetValue<string>(), item["proposal"]!.ToJsonString()))
            .ToList();
        return new AgentDemo(directory, root["groundingNotes"]!.GetValue<string>(), requests);
    }

    /// <summary>
    /// Panel options: the LLM from GEOKERNEL_LLM_PROVIDER when set, otherwise the prepared plans (offline demo);
    /// the field notes as extra grounding and the sample requests for the "Try" list.
    /// </summary>
    public GisAgentConversationOptions Options() => new()
    {
        GroundingNotes = GroundingNotes,
        PreparedPlans = Requests.ToDictionary(item => item.Request, item => item.Proposal, StringComparer.OrdinalIgnoreCase),
        SampleRequests = Requests.Select(item => item.Request).ToList(),
    };

    // Bottom to top; each new layer becomes index 0.
    static readonly (string File, string Style)[] Layers =
    [
        ("parks.geojson", """{"fillColor":"#A1D99B","fillOpacity":255,"lineColor":"#41AB5D","lineWidth":1.0}"""),
        ("streets.geojson", """{"lineColor":"#9E9E9E","lineWidth":3.0}"""),
        ("buildings.geojson", """{"fillColor":"#E7D8C3","fillOpacity":255,"lineColor":"#A08B70","lineWidth":0.8}"""),
        ("schools.geojson", """{"pointColor":"#2171B5","fillColor":"#2171B5","lineColor":"#08306B","pointSize":12.0,"lineWidth":1.2}"""),
    ];

    public void LoadNeighbourhood(GeoKernelViewerControl viewer)
    {
        foreach (var (file, style) in Layers)
        {
            if (!viewer.AddLayerFile(Path.Combine(DataDirectory, file)))
                throw new InvalidOperationException($"{file} could not be loaded.");
            viewer.SetLayerStyleJson(0, style);
        }
        viewer.RefreshLayers();
        viewer.FullExtent();
    }

    /// <summary>
    /// --smoke: runs every prepared request through the panel's conversation (preview, confirmation of the
    /// data-changing plans, run), undoes the last workflow and returns a summary; throws on failure.
    /// </summary>
    public string Smoke(GisAgentConversation conversation)
    {
        var lines = new List<string>();
        foreach (var item in Requests)
        {
            conversation.SubmitAsync(item.Request).GetAwaiter().GetResult();
            if (!conversation.HasPlan)
                throw new InvalidOperationException($"No plan for '{item.Request}'.");
            var confirmed = conversation.NeedsConfirmation;
            var result = conversation.RunPending();
            if (result?["status"]?.GetValue<string>() != "executed")
                throw new InvalidOperationException($"'{item.Request}' did not run: {result?["message"]}");
            var report = result["report"]?.GetValue<string>() ?? "";
            lines.Add($"{item.Request}{(confirmed ? " [confirmed]" : "")}: {report.Split('\n').LastOrDefault(line => line.Trim().Length > 0)?.Trim()}");
        }
        conversation.UndoLast();
        lines.Add($"undo: {(conversation.CanUndo ? "ok" : "stack empty")}; provenance: {conversation.Provenance().Summary.Split('.')[0]}");
        return string.Join(Environment.NewLine, lines);
    }
}
