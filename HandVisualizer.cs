using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace TactileSim;

/// <summary>
/// High-performance interactive 3D WebGL/Plotly visualizer rendering:
/// 1) Lightweight Merkel Receptor Cloud (25,000 points default for smooth 60 FPS WebGL)
/// 2) Compact binary-like array lookup for ALL neurons so clicking or typing ANY Neuron ID renders instantly
/// 3) Single-click toggle for all neuron center layers
/// </summary>
public static class HandVisualizer
{
    public static string ExportInteractiveHtml(
        List<SaiSensoryNeuron> neurons,
        string outputHtmlPath,
        int maxComplexesToRender = 25000,
        int maxAxonTreesToRender = 220)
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

        // Compact flat-array JSON indexed by neuron.Id (much smaller & faster to parse than nested objects)
        var neuronDbBuilder = new StringBuilder();
        neuronDbBuilder.Append("{");
        for (int i = 0; i < neurons.Count; i++)
        {
            var n = neurons[i];
            if (i > 0) neuronDbBuilder.Append(",");

            var cFlat = string.Join(",", n.Complexes.Select(c => $"{c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}"));
            var hFlat = string.Join(",", n.Heminodes.Select(h => $"{h.Position.X:F1},{h.Position.Y:F1},{h.Position.Z:F1}"));

            var uFlat = new List<string>(n.UnmyelinatedNeuritePaths.Length * 12);
            foreach (var path in n.UnmyelinatedNeuritePaths)
            {
                for (int p = 0; p < path.Length; p++)
                    uFlat.Add($"{path[p].X:F1},{path[p].Y:F1},{path[p].Z:F1}");
                uFlat.Add("null");
            }

            var mFlat = new List<string>(n.MyelinatedSubBranches.Length * 12 + 24);
            foreach (var sub in n.MyelinatedSubBranches)
            {
                for (int p = 0; p < sub.Length; p++)
                    mFlat.Add($"{sub[p].X:F1},{sub[p].Y:F1},{sub[p].Z:F1}");
                mFlat.Add("null");
            }
            for (int p = 0; p < n.MainAxonTrunkPath.Length; p++)
                mFlat.Add($"{n.MainAxonTrunkPath[p].X:F1},{n.MainAxonTrunkPath[p].Y:F1},{n.MainAxonTrunkPath[p].Z:F1}");

            neuronDbBuilder.Append($"\"{n.Id}\":[\"{n.Zone}\",[{cFlat}],[{hFlat}],[{string.Join(",", uFlat)}],[{string.Join(",", mFlat)}]]");
        }
        neuronDbBuilder.Append("}");

        sb.AppendLine($$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8"/>
<title>TactileSim - 3D Hand &amp; Anatomical Nerve Trunks</title>
<script src="https://cdn.plot.ly/plotly-2.32.0.min.js"></script>
<style>
  body { margin: 0; background-color: #111318; color: #e6e8ec; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; overflow: hidden; }
  #header { padding: 10px 18px; background: #1a1d24; border-bottom: 1px solid #2c313c; display: flex; flex-wrap: wrap; gap: 12px; justify-content: space-between; align-items: center; }
  #header h1 { margin: 0; font-size: 15px; font-weight: 600; }
  .controls { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; font-size: 12px; }
  button { background: #2c313c; color: #e6e8ec; border: 1px solid #3f4654; border-radius: 5px; padding: 5px 10px; cursor: pointer; font-size: 12px; }
  button:hover { background: #3a404e; }
  button.primary { background: #0a84ff; border-color: #0a84ff; color: #fff; font-weight: 500; }
  button.primary:hover { background: #0070e0; }
  input[type="number"] { width: 82px; background: #111318; color: #fff; border: 1px solid #3f4654; border-radius: 5px; padding: 4px 8px; font-size: 12px; }
  #inspector-status { color: #ffd60a; font-weight: 500; }
  #plot { width: 100vw; height: calc(100vh - 54px); }
</style>
</head>
<body>
<div id="header">
  <h1>TactileSim: 360&deg; Right Hand ({{neurons.Count:N0}} Neurons &bull; {{totalHeminodes:N0}} Heminodes &bull; {{totalComplexes:N0}} Complexes)</h1>
  <div class="controls">
    <button id="toggleNeuronsBtn" class="primary" onclick="toggleAllNeurons()">Hide All Neuron Centers</button>
    <span>|</span>
    <label for="neuronIdInput">Inspect Neuron #:</label>
    <input type="number" id="neuronIdInput" min="0" max="{{neurons.Count - 1}}" placeholder="e.g. 4453" onkeydown="if(event.key==='Enter') inspectNeuronByInput()"/>
    <button onclick="inspectNeuronByInput()">Show Arbor</button>
    <button onclick="clearInspectedNeuron()">Clear</button>
    <span id="inspector-status">Click any neuron dot or enter an ID</span>
  </div>
</div>
<div id="plot"></div>
<script>
const neuronDb = {{neuronDbBuilder}};
const traces = [
""");

        // Trace 0: Merkel Cell-Neurite Receptor Cloud (25,000 points for smooth 60 FPS WebGL)
        var allComplexes = neurons.SelectMany(n => n.Complexes).ToList();
        int step = Math.Max(1, allComplexes.Count / maxComplexesToRender);

        var cxList = new List<string>();
        var cyList = new List<string>();
        var czList = new List<string>();

        for (int i = 0; i < allComplexes.Count; i += step)
        {
            var pos = allComplexes[i].Position;
            cxList.Add(pos.X.ToString("F1"));
            cyList.Add(pos.Y.ToString("F1"));
            czList.Add(pos.Z.ToString("F1"));
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Merkel Receptor Cloud ({cxList.Count:N0} sampled)',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'markers',");
        sb.AppendLine("    visible: true,");
        sb.AppendLine($"    x: [{string.Join(",", cxList)}],");
        sb.AppendLine($"    y: [{string.Join(",", cyList)}],");
        sb.AppendLine($"    z: [{string.Join(",", czList)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    marker: { size: 1.6, color: '#FFD60A', opacity: 0.30 }");
        sb.AppendLine("  },");

        // Lightweight background sample of arbors so WebGL stays responsive
        int axonStride = Math.Max(1, neurons.Count / maxAxonTreesToRender);
        var sampledNeurons = new List<SaiSensoryNeuron>();
        for (int i = 0; i < neurons.Count; i += axonStride)
            sampledNeurons.Add(neurons[i]);

        // Trace 1: Sampled Unmyelinated Terminal Neurites
        var unX = new List<string>();
        var unY = new List<string>();
        var unZ = new List<string>();
        foreach (var n in sampledNeurons)
        {
            foreach (var path in n.UnmyelinatedNeuritePaths)
            {
                for (int p = 0; p < path.Length; p++)
                {
                    unX.Add(path[p].X.ToString("F1"));
                    unY.Add(path[p].Y.ToString("F1"));
                    unZ.Add(path[p].Z.ToString("F1"));
                }
                unX.Add("null"); unY.Add("null"); unZ.Add("null");
            }
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Background Unmyelinated Neurites ({sampledNeurons.Count} arbors)',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'lines',");
        sb.AppendLine("    visible: 'legendonly',");
        sb.AppendLine($"    x: [{string.Join(",", unX)}],");
        sb.AppendLine($"    y: [{string.Join(",", unY)}],");
        sb.AppendLine($"    z: [{string.Join(",", unZ)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    line: { width: 1.1, color: 'rgba(255, 159, 10, 0.45)' }");
        sb.AppendLine("  },");

        // Trace 2: Sampled Heminodes
        var hnX = new List<string>();
        var hnY = new List<string>();
        var hnZ = new List<string>();
        foreach (var n in sampledNeurons)
        {
            foreach (var hn in n.Heminodes)
            {
                hnX.Add(hn.Position.X.ToString("F1"));
                hnY.Add(hn.Position.Y.ToString("F1"));
                hnZ.Add(hn.Position.Z.ToString("F1"));
            }
        }

        sb.AppendLine("  {");
        sb.AppendLine($"    name: 'Background Heminodes ({sampledNeurons.Count} arbors)',");
        sb.AppendLine("    type: 'scatter3d',");
        sb.AppendLine("    mode: 'markers',");
        sb.AppendLine("    visible: 'legendonly',");
        sb.AppendLine($"    x: [{string.Join(",", hnX)}],");
        sb.AppendLine($"    y: [{string.Join(",", hnY)}],");
        sb.AppendLine($"    z: [{string.Join(",", hnZ)}],");
        sb.AppendLine("    hoverinfo: 'skip',");
        sb.AppendLine("    marker: { size: 2.2, color: '#FF2D55', opacity: 0.80 }");
        sb.AppendLine("  },");

        // Traces 3, 4, 5: Sampled Median, Ulnar, and Radial Nerve Trunks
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
                    bundle.X.Add(sub[p].X.ToString("F1"));
                    bundle.Y.Add(sub[p].Y.ToString("F1"));
                    bundle.Z.Add(sub[p].Z.ToString("F1"));
                }
                bundle.X.Add("null"); bundle.Y.Add("null"); bundle.Z.Add("null");
            }

            var trunk = n.MainAxonTrunkPath;
            for (int p = 0; p < trunk.Length; p++)
            {
                bundle.X.Add(trunk[p].X.ToString("F1"));
                bundle.Y.Add(trunk[p].Y.ToString("F1"));
                bundle.Z.Add(trunk[p].Z.ToString("F1"));
            }
            bundle.X.Add("null"); bundle.Y.Add("null"); bundle.Z.Add("null");
        }

        string GetNerveColor(PeripheralNerveType t) => t switch
        {
            PeripheralNerveType.Median => "rgba(50, 215, 75, 0.55)",
            PeripheralNerveType.Ulnar  => "rgba(10, 132, 255, 0.55)",
            PeripheralNerveType.Radial => "rgba(191, 90, 242, 0.55)",
            _ => "rgba(255, 255, 255, 0.4)"
        };

        foreach (var kv in nerveBundles)
        {
            sb.AppendLine("  {");
            sb.AppendLine($"    name: '{kv.Key} Nerve Trunks',");
            sb.AppendLine("    type: 'scatter3d',");
            sb.AppendLine("    mode: 'lines',");
            sb.AppendLine("    visible: true,");
            sb.AppendLine($"    x: [{string.Join(",", kv.Value.X)}],");
            sb.AppendLine($"    y: [{string.Join(",", kv.Value.Y)}],");
            sb.AppendLine($"    z: [{string.Join(",", kv.Value.Z)}],");
            sb.AppendLine("    hoverinfo: 'skip',");
            sb.AppendLine($"    line: {{ width: 1.8, color: '{GetNerveColor(kv.Key)}' }}");
            sb.AppendLine("  },");
        }

        // Traces 6..9: Dedicated Single-Neuron Inspector Traces
        sb.AppendLine("  { name: 'Inspected Merkel Complexes', type: 'scatter3d', mode: 'markers', visible: true, x: [], y: [], z: [], hoverinfo: 'skip', marker: { size: 5.0, color: '#FFD60A', opacity: 1.0 } },");
        sb.AppendLine("  { name: 'Inspected Unmyelinated Neurites', type: 'scatter3d', mode: 'lines', visible: true, x: [], y: [], z: [], hoverinfo: 'skip', line: { width: 4.0, color: '#FF9F0A' } },");
        sb.AppendLine("  { name: 'Inspected Heminodes', type: 'scatter3d', mode: 'markers', visible: true, x: [], y: [], z: [], hoverinfo: 'skip', marker: { size: 6.5, color: '#FF2D55', opacity: 1.0 } },");
        sb.AppendLine("  { name: 'Inspected Myelinated Sub-Branches & Trunk', type: 'scatter3d', mode: 'lines', visible: true, x: [], y: [], z: [], hoverinfo: 'skip', line: { width: 5.0, color: '#00FFFF' } },");

        int firstNeuronTraceIdx = 10;

        // Traces 10+: SAI Neuron Arbor Centers grouped by HandZone
        foreach (var group in zoneGroups)
        {
            var xList = new List<string>();
            var yList = new List<string>();
            var zList = new List<string>();
            var idList = new List<int>();
            var textList = new List<string>();

            foreach (var n in group)
            {
                xList.Add(n.Center.X.ToString("F1"));
                yList.Add(n.Center.Y.ToString("F1"));
                zList.Add(n.Center.Z.ToString("F1"));
                idList.Add(n.Id);
                textList.Add($"'Neuron #{n.Id}<br>Zone: {n.Zone}<br>Arbor Radius: {n.BoundingRadiusMm:F2} mm<br>Heminodes: {n.Heminodes.Length} | Complexes: {n.Complexes.Length}'");
            }

            string color = GetZoneColor(group.Key);
            sb.AppendLine("  {");
            sb.AppendLine($"    name: '{group.Key} ({group.Count()})',");
            sb.AppendLine("    type: 'scatter3d',");
            sb.AppendLine("    mode: 'markers',");
            sb.AppendLine("    visible: true,");
            sb.AppendLine($"    x: [{string.Join(",", xList)}],");
            sb.AppendLine($"    y: [{string.Join(",", yList)}],");
            sb.AppendLine($"    z: [{string.Join(",", zList)}],");
            sb.AppendLine($"    customdata: [{string.Join(",", idList)}],");
            sb.AppendLine($"    text: [{string.Join(",", textList)}],");
            sb.AppendLine("    hoverinfo: 'text',");
            sb.AppendLine($"    marker: {{ size: 2.8, color: '{color}', opacity: 0.90 }}");
            sb.AppendLine("  },");
        }

        sb.AppendLine($$"""
];

const layout = {
  paper_bgcolor: '#111318',
  plot_bgcolor: '#111318',
  margin: { l: 0, r: 0, b: 0, t: 10 },
  uirevision: 'keep-camera',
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

const plotDiv = document.getElementById('plot');
Plotly.newPlot(plotDiv, traces, layout, { responsive: true });

let neuronsVisible = true;
const firstNeuronTrace = {{firstNeuronTraceIdx}};
const neuronTraceIndices = [];
for (let i = firstNeuronTrace; i < traces.length; i++) neuronTraceIndices.push(i);

function unpackPoints(flat) {
  const x = [], y = [], z = [];
  let i = 0;
  while (i < flat.length) {
    if (flat[i] === null) {
      x.push(null); y.push(null); z.push(null);
      i += 1;
    } else {
      x.push(flat[i]); y.push(flat[i + 1]); z.push(flat[i + 2]);
      i += 3;
    }
  }
  return { x, y, z };
}

function toggleAllNeurons() {
  neuronsVisible = !neuronsVisible;
  const visArray = neuronTraceIndices.map(() => neuronsVisible);
  Plotly.restyle(plotDiv, { visible: visArray }, neuronTraceIndices);
  const btn = document.getElementById('toggleNeuronsBtn');
  btn.textContent = neuronsVisible ? 'Hide All Neuron Centers' : 'Show All Neuron Centers';
  btn.classList.toggle('primary', neuronsVisible);
}

function showNeuronArbor(neuronId) {
  const entry = neuronDb[String(neuronId)];
  if (!entry) {
    document.getElementById('inspector-status').textContent = 'Neuron #' + neuronId + ' not found';
    return;
  }
  const zone = entry[0];
  const cPts = unpackPoints(entry[1]);
  const hPts = unpackPoints(entry[2]);
  const uPts = unpackPoints(entry[3]);
  const mPts = unpackPoints(entry[4]);

  document.getElementById('neuronIdInput').value = neuronId;
  document.getElementById('inspector-status').textContent =
    'Neuron #' + neuronId + ' (' + zone + ' | ' + hPts.x.length + ' heminodes, ' + cPts.x.length + ' complexes)';

  traces[6].x = cPts.x; traces[6].y = cPts.y; traces[6].z = cPts.z;
  traces[7].x = uPts.x; traces[7].y = uPts.y; traces[7].z = uPts.z;
  traces[8].x = hPts.x; traces[8].y = hPts.y; traces[8].z = hPts.z;
  traces[9].x = mPts.x; traces[9].y = mPts.y; traces[9].z = mPts.z;
  Plotly.react(plotDiv, traces, layout);
}

function inspectNeuronByInput() {
  const val = parseInt(document.getElementById('neuronIdInput').value, 10);
  if (!isNaN(val)) showNeuronArbor(val);
}

function clearInspectedNeuron() {
  document.getElementById('neuronIdInput').value = '';
  document.getElementById('inspector-status').textContent = 'Click any neuron dot or enter an ID';
  traces[6].x = []; traces[6].y = []; traces[6].z = [];
  traces[7].x = []; traces[7].y = []; traces[7].z = [];
  traces[8].x = []; traces[8].y = []; traces[8].z = [];
  traces[9].x = []; traces[9].y = []; traces[9].z = [];
  Plotly.react(plotDiv, traces, layout);
}

plotDiv.on('plotly_click', function(evt) {
  if (evt && evt.points && evt.points.length > 0) {
    const pt = evt.points[0];
    if (pt.customdata !== undefined && pt.customdata !== null) {
      showNeuronArbor(pt.customdata);
    }
  }
});
</script>
</body>
</html>
""");

        File.WriteAllText(outputHtmlPath, sb.ToString(), Encoding.UTF8);
        return outputHtmlPath;
    }
}
