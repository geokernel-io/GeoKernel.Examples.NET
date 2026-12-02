using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
#if PCC_WPF
using GeoKernel.NET.Wpf.Controls;
#else
using GeoKernel.NET.WinForms;
#endif

namespace GeoKernel.Examples.PointCloudClassification;

/// <summary>One row of the class table: the AI points of a class and, against the source classes, its IoU.</summary>
internal sealed record ClassRow(string Name, int Code, long Points, double Share, long? Reference, double? Iou)
{
    public string Label => $"{Name} ({Code})";
    public string PointsText => Points.ToString("N0", CultureInfo.CurrentCulture);
    public string ShareText => Share.ToString("F1", CultureInfo.CurrentCulture) + " %";
    public string ReferenceText => Reference?.ToString("N0", CultureInfo.CurrentCulture) ?? "–";
    public string IouText => Reference > 0 && Iou is { } iou ? iou.ToString("F3", CultureInfo.CurrentCulture) : "–";
}

internal sealed record ClassificationReport(IReadOnlyList<ClassRow> Rows, string Summary);

/// <summary>
/// The point cloud classification workflow shared by the Windows Forms and WPF examples: the
/// checksum-verified sample and model archives and the native classifier (GeoKernel.NET
/// <c>GeoKernelAI.ClassifyPointCloud</c>, C ABI <c>GeoKernelAI_ClassifyPointCloud</c>).
/// </summary>
internal sealed class ClassificationSession
{
    public const int PreviewPoints = 250000;
    static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    public string? InputPath { get; private set; }
    public string? OutputPath { get; private set; }
    public string? PackagePath { get; private set; }

    /// <summary>Verified sample and model folders below data/ next to the executable. Local archives
    /// (--sample-archive / --model-archive) replace the downloads; the checksums still apply.</summary>
    public async Task PrepareAsync(string? sampleArchive, string? modelArchive, IProgress<string> progress, CancellationToken cancellation)
    {
        string sample = await PrepareAssetsAsync("sample-assets.json", sampleArchive, progress, cancellation);
        PackagePath = await PrepareAssetsAsync("model-assets.json", modelArchive, progress, cancellation);
        InputPath = Path.Combine(sample, "zurich_2677_1251_crop.laz");
        OutputPath = Path.Combine(sample, "classified", "zurich_2677_1251_crop_ai.las");
        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
    }

    /// <summary>Classifies every point on a worker thread and writes <see cref="OutputPath"/>.</summary>
    public async Task<ClassificationReport> ClassifyAsync(AIExecutionProvider provider, IProgress<int> percent)
    {
        var request = new AIPointCloudClassificationRequest
        {
            PackagePath = PackagePath ?? throw new InvalidOperationException("The model is not ready."),
            InputPath = InputPath!, OutputPath = OutputPath!, Provider = provider, FallbackToCpu = true
        };
        var progress = new Progress<AIProgress>(p => { if (p.TotalTiles > 0) percent.Report(p.CompletedTiles * 100 / p.TotalTiles); });
        var result = await GeoKernelAI.ClassifyPointCloudAsync(request, progress);
        return Report(result);
    }

    static ClassificationReport Report(JsonElement result)
    {
        long total = result.GetProperty("points").GetInt64();
        var scores = new Dictionary<string, JsonElement>();
        bool evaluated = result.TryGetProperty("evaluation", out var evaluation);
        if (evaluated)
            foreach (var score in evaluation.GetProperty("classes").EnumerateArray())
                scores[score.GetProperty("name").GetString()!] = score;
        var rows = new List<ClassRow>();
        foreach (var item in result.GetProperty("classes").EnumerateArray())
        {
            string name = item.GetProperty("name").GetString()!;
            long points = item.GetProperty("points").GetInt64();
            bool scored = scores.TryGetValue(name, out var score);
            rows.Add(new(name, item.GetProperty("code").GetInt32(), points, total > 0 ? 100.0 * points / total : 0,
                scored ? score.GetProperty("referencePoints").GetInt64() : null, scored ? score.GetProperty("iou").GetDouble() : null));
        }
        var culture = CultureInfo.CurrentCulture;
        string summary = string.Format(culture, "{0:N0} points in {1} windows on {2}, {3:F1} s.", total,
            result.GetProperty("windows").GetInt32(), result.GetProperty("provider").GetString(),
            result.GetProperty("elapsedMilliseconds").GetDouble() / 1000);
        if (result.TryGetProperty("fallbackReason", out var reason) && reason.GetString() is { Length: > 0 } text)
            summary += " " + text;
        if (evaluated)
            summary += string.Format(culture, "\nAgreement with the source classes: {0:F1} % of points; mean IoU {1:F3} over the {2} classes the source contains.",
                100 * evaluation.GetProperty("overallAccuracy").GetDouble(), evaluation.GetProperty("meanIou").GetDouble(),
                evaluation.GetProperty("meanIouClasses").GetInt32());
        return new(rows, summary);
    }

    /// <summary>The viewer's classification colours (ASPRS / LiDAR HD codes).</summary>
    public static (byte R, byte G, byte B) ClassColor(int code) => code switch
    {
        10 => (125, 85, 165), 11 => (95, 95, 100), 12 => (205, 205, 205), >= 13 and <= 16 => (250, 165, 40),
        17 => (165, 60, 205), 18 => (255, 0, 140), 64 => (0, 190, 200), 65 => (255, 150, 200), 66 => (185, 150, 255),
        _ => Base[code % 10]
    };

    static readonly (byte, byte, byte)[] Base = [(170, 170, 170), (230, 210, 160), (150, 105, 65), (70, 185, 80), (30, 145, 50),
        (15, 105, 30), (235, 95, 65), (235, 40, 235), (230, 200, 30), (50, 140, 240)];

    // {"url", "archive", "cache", "bytes", "sha256", "files": {"relative/path": "sha256"}}
    static async Task<string> PrepareAssetsAsync(string resource, string? localArchive, IProgress<string> progress, CancellationToken cancellation)
    {
        using var stream = typeof(ClassificationSession).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Missing " + resource);
        var assets = JsonDocument.Parse(stream).RootElement.Clone();
        string data = Path.Combine(AppContext.BaseDirectory, "data");
        string folder = Path.Combine(data, assets.GetProperty("cache").GetString()!);
        string expected = assets.GetProperty("sha256").GetString()!;
        progress.Report("Checking cached files…");
        if (await FilesVerifiedAsync(assets, folder, cancellation)) return folder;
        Directory.CreateDirectory(data);
        string archive = localArchive ?? Path.Combine(data, assets.GetProperty("archive").GetString()!);
        if (localArchive == null && await HashAsync(archive, cancellation) != expected)
            await DownloadAsync(assets.GetProperty("url").GetString()!, archive, progress, cancellation);
        if (await HashAsync(archive, cancellation) != expected)
            throw new InvalidDataException(Path.GetFileName(archive) + " does not match its published checksum.");
        string staging = Path.Combine(data, "extract-" + Guid.NewGuid());
        try
        {
            progress.Report("Extracting " + Path.GetFileName(archive) + "…");
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, staging), cancellation);
            if (!await FilesVerifiedAsync(assets, staging, cancellation))
                throw new InvalidDataException("The files of " + Path.GetFileName(archive) + " do not match their checksums.");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.Move(staging, folder);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
        if (localArchive == null) File.Delete(archive);
        return folder;
    }

    static async Task<bool> FilesVerifiedAsync(JsonElement assets, string folder, CancellationToken cancellation)
    {
        var files = assets.GetProperty("files").EnumerateObject().ToList();
        foreach (var file in files)
            if (await HashAsync(Path.Combine(folder, file.Name), cancellation) != file.Value.GetString())
                return false;
        return files.Count > 0;
    }

    static async Task<string> HashAsync(string path, CancellationToken cancellation)
    {
        if (!File.Exists(path)) return "";
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellation)).ToLowerInvariant();
    }

    static async Task DownloadAsync(string url, string target, IProgress<string> progress, CancellationToken cancellation)
    {
        string partial = target + ".part";
        try
        {
            using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            await using (var source = await response.Content.ReadAsStreamAsync(cancellation))
            await using (var destination = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 131072, FileOptions.Asynchronous))
            {
                var buffer = new byte[131072];
                long received = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, cancellation)) != 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, count), cancellation);
                    received += count;
                    progress.Report($"Downloading {Path.GetFileName(target)} — {received / 1048576.0:F1} MB");
                }
            }
            File.Move(partial, target, true);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new IOException($"Download of {url} failed: {error.Message}", error);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }
}
