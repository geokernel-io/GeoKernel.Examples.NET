# PointCloudClassification — Windows Forms

Classify every point of an aerial LiDAR cloud with a GeoKernel AI model and compare the result with
the provider's own classes in the native 3D viewer. Windows Forms port of the Qt `PointCloudClassification`
example; the workflow (checksum-verified sample and model, native classifier, class table) is shared
with the [WPF version](../PointCloudClassification.Wpf/README.md) in
[`ClassificationSession.cs`](../Common/PointCloudClassification/ClassificationSession.cs), on top of
GeoKernel.NET's `GeoKernelAI.ClassifyPointCloudAsync` (C ABI `GeoKernelAI_ClassifyPointCloud`) and
`GeoKernelViewer3DControl` (`LoadPointCloudAsync`, `SetPointCloudStyle(PointCloudStyle3D)`).

## Requirements and build

Requires Windows x64, .NET SDK 10 and a valid GeoKernel license. The point cloud classifier ships
after GeoKernel.NET **1.5.40**; until the next release, build against the GeoKernel.NET sources:

```powershell
dotnet build -c Release PointCloudClassification.Winforms -p:GeoKernelNetSource=<GeoKernel.NET sources>
```

and copy a native GeoKernel runtime that contains the classifier next to the executable (as the
NuGet package does). On `PATH` alone, Windows' own `System32\onnxruntime.dll` is found before the
runtime's ONNX Runtime. After the release, use the NuGet package instead:
`-p:GeoKernelSdkVersion=<version>`. Without either property the build stops with an explanation.

## Workflow

1. At startup the sample and the model package are downloaded into `data/` next to the executable,
   checked against the SHA-256 values in
   [`sample-assets.json`](../Common/PointCloudClassification/sample-assets.json) and
   [`model-assets.json`](../Common/PointCloudClassification/model-assets.json), extracted, and every
   file is checked again. Later starts reuse the verified folders. `--sample-archive <zip>` and
   `--model-archive <zip>` use local copies instead of downloading; the checksums still apply.
2. The viewer shows the provider's classes (250,000 evenly sampled points).
3. **Classify with AI** (CPU, or CUDA with fallback to the CPU) labels every point, window by window
   (50 m windows every 25 m), and writes `classified/zurich_2677_1251_crop_ai.las` in the sample
   folder; the input file is not changed.
4. The table lists the points of each AI class (other, ground, vegetation, building, water, bridge,
   permanent structure) and, against the provider's classes (3/4/5 count as vegetation, 1 as other),
   the reference points and IoU; the summary gives the overall agreement and the mean IoU over the
   classes the source contains.
5. **Display** switches between AI classes, source classes, height and intensity; the AI and source
   previews use the same sampled points.

## Data and model

- Sample: `zurich_pointcloud_classification_v1.zip` (6.4 MB), a 300 x 300 m crop of swisstopo
  swissSURFACE3D tile 2677-1251 (2018), 1,476,009 points with intensity, returns and the provider's
  classes (no RGB), LV95 / LN02. Free geodata of swisstopo; attribution required (`ATTRIBUTION.txt`).
- Model: `geokernel-fractal-pointcloud-7cl-onnx-v1.zip` (`geokernel.pointcloud-classifier/1` with
  `MODEL_CARD.md`), trained by GeoKernel on IGN FRACTAL (Etalab Open Licence 2.0).

The classification itself cannot be cancelled (the C ABI has no cancel); it takes a few seconds on
the CPU for this sample.
