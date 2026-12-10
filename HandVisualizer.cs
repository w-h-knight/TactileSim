using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TactileSim;

/// <summary>
/// Generates a self-contained, interactive 3D HTML visualizer (using Plotly.js)
/// from the generated SAI sensory neuron and Merkel complex population.
/// </summary>
public static class HandVisualizer
{
    public static string ExportInteractiveHtml(
        List<SaiSensoryNeuron> neurons,
        string outputHtmlPath,
        int maxComplexesToRender = 25000)
    {
        var sb = new StringBuilder();

        // Group neurons by HandZone so each anatomical region gets its own toggleable 3D trace
        var zoneGroups = neurons
            .GroupBy(n => n.Zone)
            .OrderByDescending(g => g.Count())
            .ToList();

        // Color palette highlighting the stepped density gradient from Fingertips -> Phalanges -> Palm
        string GetZoneColor(HandZone zone) => zone switch
        {
            HandZone.ThumbDistalPad or HandZone.IndexDistalPad or HandZone.MiddleDistalPad
                or HandZone.RingDistalPad or HandZone.PinkyDistalPad => "#FF3B30", // Bright Coral/Red (High density)
            HandZone.IndexMiddle or HandZone.MiddleMiddle or HandZone.RingMiddle
                or HandZone.PinkyMiddle => "#FF9500",                              // Amber/Orange (Medium-high)
            HandZone.ThumbProximal or HandZone.IndexProximal or HandZone.MiddleProximal
                or HandZone.RingProximal or HandZone.PinkyProximal => "#34C759",   // Emerald Green (Medium)
            HandZone.PalmDistal or HandZone.PalmThenar or HandZone.PalmHypothenar => "#007AFF", // Ocean Blue (Low-medium)
            HandZone.PalmCentral => "#AF52DE",                                     // Purple (Lowest density)
            _ => "#8E8E93"
        };

        sb.AppendLine("""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8"/>
<title>TactileSim - 3D Human Right Hand SAI Map</title>
<script src="https://cdn.plot.ly/plotly-2.32.0.min.js"></script>
<style>
  body { margin: 0; background-color: #111318; color: #e6e8ec; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; }
  #header { padding: 12px 20px; background: #1a1d24; border-bottom: 1px solid #2c313c; display: flex; justify-content: space-between; align-items: center; }
  #header h1 { margin: 0; font-size: 18px; font-weight: 600; }
  #header span { font-size: 13px; color: #9aa0ac; }
  #plot { width: 100vw; height: calc(100vh - 52px); }
</style>
</head>
<body>
<div id="header">
  <h1>TactileSim: 3D Palmar Right-Hand SAI Sensory Map</h1>
  <span>Drag to Rotate &bull; Scroll to Zoom &bull; Right-Drag to Pan &bull; Click Legend to Toggle Regions</span>
</div>
<div id="plot"></div>
<script>
const traces = [
""");

        // 1. Add one 3D scatter trace per anatomical HandZone for Neuron Centers
        foreach (var group in zoneGroups)
        {
            var xList = new List<string>();
            var yList = new List<string>();
            var zList = new List<string>();
            var textList = new List<string>();

            foreach (var n in group)
            {
                xList.Add(n.Center.X.ToString("F2"));
                yList.Add(n.Center.Y.ToString("F2"));
                zList.Add(n.Center.Z.ToString("F2"));
                textList.Add($""Neuron #{n.Id}<br>Zone: {n.Zone}<br>Arbor Radius: {n.BoundingRadiusMm:F2} mm<br>Complexes: {n.Complexes.Length}"");
            }

            string color = GetZoneColor(group.Key);
            sb.AppendLine("  {");
            sb.AppendLine($"    name: "{group.Key} ({group.Count()})",");
            sb.AppendLine("    type: "scatter3d",");
            sb.AppendLine("    mode: "markers",");
            sb.AppendLine($"    x: [{string.Join(",", xList)}],");
            sb.AppendLine($"    y: [{string.Join(",", yList)}],");
            sb.AppendLine($"    z: [{string.Join(",", zList)}],");
            sb.AppendLine($"    text: [{string.Join(",", textList)}],");
            sb.AppendLine("    hoverinfo: "text",");
            sb.AppendLine($"    marker: {{ size: 3.2, color: "{color}", opacity: 0.88 }}");
            sb.AppendLine("  },");
        }

        // 2. Add a toggleable overlay trace for Merkel Cell-Neurite Complexes (subsampled if > maxComplexesToRender)
        var allComplexes = neurons.SelectMany(n => n.Complexes.Select(c => (n.Id, n.Zone, c))).ToList();
        int step = Math.Max(1, allComplexes.Count / maxComplexesToRender);

        var cxList = new List<string>();
        var cyList = new List<string>();
        var czList = new List<string>();

        for (int i = 0; i < allComplexes.Count; i += step)
        {
            var pos = allComplexes[i].c.Position;
            cxList.Add(pos.X.ToString("F2"));
            cyList.Add(pos.Y.ToString("F2"));
            czList.Add(pos.Z.ToString("F2"));
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: "Merkel Complexes (1:{step} sample, {cxList.Count:N0} pts)",");
        sb.AppendLine("    type: "scatter3d",");
        sb.AppendLine("    mode: "markers",");
        sb.AppendLine("    visible: "legendonly",");
        sb.AppendLine($"    x: [{string.Join(",", cxList)}],");
        sb.AppendLine($"    y: [{string.Join(",", cyList)}],");
        sb.AppendLine($"    z: [{string.Join(",", czList)}],");
        sb.AppendLine("    hoverinfo: "skip",");
        sb.AppendLine("    marker: {{ size: 1.4, color: "#FFD60A", opacity: 0.45 }}");
        sb.AppendLine("  }");

        sb.AppendLine("""
];

const layout = {
  paper_bgcolor: "#111318",
  plot_bgcolor: "#111318",
  margin: { l: 0, r: 0, b: 0, t: 10 },
  legend: {
    font: { color: "#e6e8ec", size: 12 },
    bgcolor: "rgba(26, 29, 36, 0.85)",
    bordercolor: "#2c313c",
    borderwidth: 1
  },
  scene: {
    aspectmode: "data",
    xaxis: { title: "X: Radial (+Thumb) [mm]", color: "#9aa0ac", gridcolor: "#252932", zerolinecolor: "#3a404e" },
    yaxis: { title: "Y: Distal (+Fingertips) [mm]", color: "#9aa0ac", gridcolor: "#252932", zerolinecolor: "#3a404e" },
    zaxis: { title: "Z: Palmar (+Volar) [mm]", color: "#9aa0ac", gridcolor: "#252932", zerolinecolor: "#3a404e" },
    camera: {
      eye: { x: 0.0, y: -0.35, z: 2.1 },
      up: { x: 0, y: 1, z: 0 }
    }
  }
};

Plotly.newPlot("plot", traces, layout, { responsive: true });
</script>
</body>
</html>
""");

        File.WriteAllText(outputHtmlPath, sb.ToString(), Encoding.UTF8);
        return outputHtmlPath;
    }
}
