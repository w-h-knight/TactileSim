using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace TactileSim;

/// <summary>
/// Interactive 3D WebGL/Plotly visualizer rendering:
/// 1) Gap-free 360-degree Merkel Cell-Neurite Receptor Cloud
/// 2) Zone-colored SAI Neuron Centers (including dorsal touch domes)
/// 3) Explicit 3D Unmyelinated Neurite Twigs -> Heminode Nodes -> Myelinated Sub-Branches
/// 4) Anatomical Median, Ulnar, and Radial Digital Nerve Trunks
/// </summary>
public static class HandVisualizer
{
    public static string ExportInteractiveHtml(
        List<SaiSensoryNeuron> neurons,
        string outputHtmlPath,
        int maxComplexesToRender = 85000,
        int maxAxonTreesToRender = 500)
    {
        var sb = new StringBuilder();

        var zoneGroups = neurons
            .GroupBy(n => n.Zone)
            .OrderByDescending(g => g.Count())
            .ToList();

        string GetZoneColor(HandZone zone) => zone switch
        {
            HandZone.ThumbDistalPad or HandZone.IndexDistalPad or HandZone.MiddleDistalPad
                or HandZone.RingDistalPad or HandZone.PinkyDistalPad => "#FF3B30",
            HandZone.IndexMiddle or HandZone.MiddleMiddle or HandZone.RingMiddle
                or HandZone.PinkyMiddle => "#FF9500",
            HandZone.ThumbProximal or HandZone.IndexProximal or HandZone.MiddleProximal
                or HandZone.RingProximal or HandZone.PinkyProximal => "#34C759",
            HandZone.PalmDistal or HandZone.PalmThenar or HandZone.PalmHypothenar => "#007AFF",
            HandZone.PalmCentral => "#AF52DE",
            HandZone.DorsalFingers => "#5AC8FA",
            HandZone.DorsalHand => "#64D2FF",
            _ => "#8E8E93"
        };

        int totalComplexes = neurons.Sum(n => n.Complexes.Length);
        int totalHeminodes = neurons.Sum(n => n.Heminodes.Length);

        sb.AppendLine($$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8"/>
<title>TactileSim - 3D Hand &amp; Anatomical Nerve Trunks</title>
<script src="https://cdn.plot.ly/plotly-2.32.0.min.js"></script>
<style>
  body { margin: 0; background-color: #111318; color: #e6e8ec; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; }
  #header { padding: 12px 20px; background: #1a1d24; border-bottom: 1px solid #2c313c; display: flex; justify-content: space-between; align-items: center; }
  #header h1 { margin: 0; font-size: 16px; font-weight: 600; }
  #header span { font-size: 12px; color: #9aa0ac; }
  #plot { width: 100vw; height: calc(100vh - 50px); }
</style>
</head>
<body>
<div id="header">
  <h1>TactileSim: 360&deg; Right Hand ({{neurons.Count:N0}} Neurons &bull; {{totalHeminodes:N0}} Heminodes &bull; {{totalComplexes:N0}} Merkel Complexes)</h1>
  <span>Toggle Layers in Legend: Merkel Cloud &bull; Unmyelinated Neurites &bull; Heminodes &bull; Median / Ulnar / Radial Nerve Trunks</span>
</div>
<div id="plot"></div>
<script>
const traces = [
""");

        // 1. Merkel Cell-Neurite Receptor Cloud
        var allComplexes = neurons.SelectMany(n => n.Complexes).ToList();
        int step = Math.Max(1, allComplexes.Count / maxComplexesToRender);

        var cxList = new List<string>();
        var cyList = new List<string>();
        var czList = new List<string>();

        for (int i = 0; i < allComplexes.Count; i += step)
        {
            var pos = allComplexes[i].Position;
            cxList.Add(pos.X.ToString("F2"));
            cyList.Add(pos.Y.ToString("F2"));
            czList.Add(pos.Z.ToString("F2"));
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Merkel Receptor Cloud ({cxList.Count:N0} of {totalComplexes:N0})',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'markers',");
        sb.AppendLine("    visible: true,");
        sb.AppendLine($"    x: [{string.Join(",", cxList)}],");
        sb.AppendLine($"    y: [{string.Join(",", cyList)}],");
        sb.AppendLine($"    z: [{string.Join(",", czList)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    marker: { size: 1.5, color: '#FFD60A', opacity: 0.32 }");
        sb.AppendLine("  },");

        // 2. Explicit 3D Axon Arbor Layers
        int axonStride = Math.Max(1, neurons.Count / maxAxonTreesToRender);
        var sampledNeurons = new List<SaiSensoryNeuron>();
        for (int i = 0; i < neurons.Count; i += axonStride)
            sampledNeurons.Add(neurons[i]);

        // 2a. Unmyelinated Terminal Neurite Twigs (MerkelComplex -> Heminode)
        var unX = new List<string>();
        var unY = new List<string>();
        var unZ = new List<string>();
        foreach (var n in sampledNeurons)
        {
            foreach (var path in n.UnmyelinatedNeuritePaths)
            {
                for (int p = 0; p < path.Length; p++)
                {
                    unX.Add(path[p].X.ToString("F2"));
                    unY.Add(path[p].Y.ToString("F2"));
                    unZ.Add(path[p].Z.ToString("F2"));
                }
                unX.Add("null"); unY.Add("null"); unZ.Add("null");
            }
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Unmyelinated Terminal Neurites ({sampledNeurons.Count} arbors)',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'lines',");
        sb.AppendLine("    visible: true,");
        sb.AppendLine($"    x: [{string.Join(",", unX)}],");
        sb.AppendLine($"    y: [{string.Join(",", unY)}],");
        sb.AppendLine($"    z: [{string.Join(",", unZ)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    line: { width: 1.2, color: 'rgba(255, 159, 10, 0.45)' }");
        sb.AppendLine("  },");

        // 2b. Heminode Spike Initiation Nodes
        var hnX = new List<string>();
        var hnY = new List<string>();
        var hnZ = new List<string>();
        foreach (var n in sampledNeurons)
        {
            foreach (var hn in n.Heminodes)
            {
                hnX.Add(hn.Position.X.ToString("F2"));
                hnY.Add(hn.Position.Y.ToString("F2"));
                hnZ.Add(hn.Position.Z.ToString("F2"));
            }
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Heminode Initiation Zones ({hnX.Count:N0} nodes)',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'markers',");
        sb.AppendLine("    visible: true,");
        sb.AppendLine($"    x: [{string.Join(",", hnX)}],");
        sb.AppendLine($"    y: [{string.Join(",", hnY)}],");
        sb.AppendLine($"    z: [{string.Join(",", hnZ)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    marker: { size: 2.3, color: '#FF2D55', opacity: 0.85 }");
        sb.AppendLine("  },");

        // 2c. Anatomical Median, Ulnar, and Radial Myelinated Nerve Trunks
        var nerveBundles = new Dictionary<PeripheralNerveType, (List<string> X, List<string> Y, List<string> Z)>
        {
            [PeripheralNerveType.Median] = (new(), new(), new()),
            [PeripheralNerveType.Ulnar]  = (new(), new(), new()),
            [PeripheralNerveType.Radial] = (new(), new(), new())
        };

        foreach (var n in sampledNeurons)
        {
            var (nerveType, _) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            var bundle = nerveBundles[nerveType];

            foreach (var sub in n.MyelinatedSubBranches)
            {
                for (int p = 0; p < sub.Length; p++)
                {
                    bundle.X.Add(sub[p].X.ToString("F2"));
                    bundle.Y.Add(sub[p].Y.ToString("F2"));
                    bundle.Z.Add(sub[p].Z.ToString("F2"));
                }
                bundle.X.Add("null"); bundle.Y.Add("null"); bundle.Z.Add("null");
            }

            var trunk = n.MainAxonTrunkPath;
            for (int p = 0; p < trunk.Length; p++)
            {
                bundle.X.Add(trunk[p].X.ToString("F2"));
                bundle.Y.Add(trunk[p].Y.ToString("F2"));
                bundle.Z.Add(trunk[p].Z.ToString("F2"));
            }
            bundle.X.Add("null"); bundle.Y.Add("null"); bundle.Z.Add("null");
        }

        string GetNerveColor(PeripheralNerveType t) => t switch
        {
            PeripheralNerveType.Median => "rgba(50, 215, 75, 0.55)",   // Bright Green
            PeripheralNerveType.Ulnar  => "rgba(10, 132, 255, 0.55)",  // Electric Blue
            PeripheralNerveType.Radial => "rgba(191, 90, 242, 0.55)",  // Violet
            _ => "rgba(255, 255, 255, 0.4)"
        };

        foreach (var kv in nerveBundles)
        {
            sb.AppendLine("  {");
            sb.AppendLine($"    name: '{kv.Key} Nerve Trunks & Digital Branches',");
            sb.AppendLine("    type: 'scatter3d',");
            sb.AppendLine("    mode: 'lines',");
            sb.AppendLine("    visible: true,");
            sb.AppendLine($"    x: [{string.Join(",", kv.Value.X)}],");
            sb.AppendLine($"    y: [{string.Join(",", kv.Value.Y)}],");
            sb.AppendLine($"    z: [{string.Join(",", kv.Value.Z)}],");
            sb.AppendLine("    hoverinfo: 'skip',");
            sb.AppendLine($"    line: {{ width: 2.0, color: '{GetNerveColor(kv.Key)}' }}");
            sb.AppendLine("  },");
        }

        // 3. SAI Neuron Arbor Centers grouped by anatomical HandZone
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
                textList.Add($"'Neuron #{n.Id}<br>Zone: {n.Zone}<br>Arbor Radius: {n.BoundingRadiusMm:F2} mm<br>Heminodes: {n.Heminodes.Length} | Complexes: {n.Complexes.Length}'");
            }

            string color = GetZoneColor(group.Key);
            sb.AppendLine("  {");
            sb.AppendLine($"    name: '{group.Key} ({group.Count()})',");
            sb.AppendLine("    type: 'scatter3d',");
            sb.AppendLine("    mode: 'markers',");
            sb.AppendLine($"    x: [{string.Join(",", xList)}],");
            sb.AppendLine($"    y: [{string.Join(",", yList)}],");
            sb.AppendLine($"    z: [{string.Join(",", zList)}],");
            sb.AppendLine($"    text: [{string.Join(",", textList)}],");
            sb.AppendLine("    hoverinfo: 'text',");
            sb.AppendLine($"    marker: {{ size: 2.8, color: '{color}', opacity: 0.90 }}");
            sb.AppendLine("  },");
        }

        sb.AppendLine("""
];

const layout = {
  paper_bgcolor: '#111318',
  plot_bgcolor: '#111318',
  margin: { l: 0, r: 0, b: 0, t: 10 },
  legend: {
    font: { color: '#e6e8ec', size: 11 },
    bgcolor: 'rgba(26, 29, 36, 0.88)',
    bordercolor: '#2c313c',
    borderwidth: 1
  },
  scene: {
    aspectmode: 'data',
    xaxis: { title: 'X: Radial (+Thumb) [mm]', color: '#9aa0ac', gridcolor: '#252932', zerolinecolor: '#3a404e' },
    yaxis: { title: 'Y: Distal (+Fingertips) [mm]', color: '#9aa0ac', gridcolor: '#252932', zerolinecolor: '#3a404e' },
    zaxis: { title: 'Z: Palmar (+Palm / -Back) [mm]', color: '#9aa0ac', gridcolor: '#252932', zerolinecolor: '#3a404e' },
    camera: {
      eye: { x: 0.45, y: -0.45, z: 1.95 },
      up: { x: 0, y: 1, z: 0 }
    }
  }
};

Plotly.newPlot('plot', traces, layout, { responsive: true });
</script>
</body>
</html>
""");

        File.WriteAllText(outputHtmlPath, sb.ToString(), Encoding.UTF8);
        return outputHtmlPath;
    }
}
