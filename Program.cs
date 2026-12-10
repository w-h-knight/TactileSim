using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace TactileSim;

class Program
{
    static void Main()
    {
        Console.WriteLine("=== 3D Human Right Hand SAI Population Generator ===");
        var sw = Stopwatch.StartNew();

        // 1. Instantiate the Parametric 3D Right Hand Surface (implements IHandSurface)
        IHandSurface rightHand = new ParametricHandSurface();

        // 2. Generate the full anatomical SAI neuron population across all palmar regions
        List<SaiSensoryNeuron> neurons = ArborFactory.BuildHandPopulation(
            surface: rightHand,
            masterSeed: 42,
            densityScale: 1.0f
        );
        sw.Stop();

        int totalComplexes = neurons.Sum(n => n.Complexes.Length);
        int totalHeminodes = neurons.Sum(n => n.Heminodes.Length);

        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {neurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}\n");

        // 3. Print Regional Breakdown
        Console.WriteLine("Anatomical Region Breakdown:");
        Console.WriteLine($"{"Region",-18} | {"Neurons",8} | {"Complexes",10} | {"Avg Arbor Radius",16}");
        Console.WriteLine(new string('-', 62));

        var grouped = neurons
            .GroupBy(n => n.Zone)
            .OrderByDescending(g => g.Count());

        foreach (var group in grouped)
        {
            float avgRadius = group.Average(n => n.BoundingRadiusMm);
            int compCount = group.Sum(n => n.Complexes.Length);
            Console.WriteLine($"{group.Key,-18} | {group.Count(),8:N0} | {compCount,10:N0} | {avgRadius,13:F2} mm");
        }

        // 4. Export 3D CSVs & Interactive 3D HTML Map
        string outDir = AppContext.BaseDirectory;
        string neuronMapPath = Path.Combine(outDir, "right_hand_sai_neurons_3d.csv");
        string complexMapPath = Path.Combine(outDir, "right_hand_merkel_complexes_3d.csv");
        string htmlMapPath = Path.Combine(outDir, "right_hand_3d_map.html");

        ExportNeuronMapCsv(neurons, neuronMapPath);
        ExportComplexMapCsv(neurons, complexMapPath);
        HandVisualizer.ExportInteractiveHtml(neurons, htmlMapPath);

        Console.WriteLine($"\nExported Interactive 3D Hand Visualizer:\n  {htmlMapPath}");

        // Automatically open the 3D visualizer in your default web browser
        try
        {
            Process.Start(new ProcessStartInfo(htmlMapPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"(Could not auto-launch browser: {ex.Message})");
        }

        // 5. Run 500 ms 3D Probe Benchmark on Index Fingertip Pad
        RunIndexFingertipProbeTest(neurons);
    }

    static void ExportNeuronMapCsv(List<SaiSensoryNeuron> neurons, string path)
    {
        var lines = new List<string>(neurons.Count + 1)
        {
            "NeuronId,Zone,X,Y,Z,Nx,Ny,Nz,BoundingRadiusMm,SkinBlurSigmaMm,ComplexCount"
        };

        foreach (var n in neurons)
        {
            lines.Add($"{n.Id},{n.Zone},{n.Center.X:F3},{n.Center.Y:F3},{n.Center.Z:F3}," +
                      $"{n.Normal.X:F3},{n.Normal.Y:F3},{n.Normal.Z:F3}," +
                      $"{n.BoundingRadiusMm:F2},{n.SkinBlurSigmaMm:F2},{n.Complexes.Length}");
        }

        File.WriteAllLines(path, lines);
    }

    static void ExportComplexMapCsv(List<SaiSensoryNeuron> neurons, string path)
    {
        var lines = new List<string>
        {
            "NeuronId,Zone,HeminodeIdx,X,Y,Z,Attenuation"
        };

        foreach (var n in neurons)
        {
            foreach (var c in n.Complexes)
            {
                lines.Add($"{n.Id},{n.Zone},{c.HeminodeIndex},{c.Position.X:F3},{c.Position.Y:F3},{c.Position.Z:F3},{c.Attenuation:F3}");
            }
        }

        File.WriteAllLines(path, lines);
    }

    static void RunIndexFingertipProbeTest(List<SaiSensoryNeuron> neurons)
    {
        var indexTipNeurons = neurons.Where(n => n.Zone == HandZone.IndexDistalPad).ToList();
        if (indexTipNeurons.Count == 0) return;

        Vector3 probeCenter = new(
            indexTipNeurons.Average(n => n.Center.X),
            indexTipNeurons.Average(n => n.Center.Y),
            indexTipNeurons.Average(n => n.Center.Z)
        );

        Console.WriteLine($"\nRunning 500 ms 3D Probe Test on Index Fingertip ({probeCenter.X:F1}, {probeCenter.Y:F1}, {probeCenter.Z:F1})...");

        float ProbeStimulus3D(Vector3 pos, Vector3 normal, float timeMs)
        {
            float distSq = Vector3.DistanceSquared(pos, probeCenter);
            if (distSq > 36f) return 0f;

            float spatialFalloff = MathF.Exp(-distSq / (2f * 1.5f * 1.5f));
            float depthMm = 0f;

            if (timeMs >= 50f && timeMs < 150f)
            {
                float phase = (timeMs - 50f) / 100f;
                depthMm = 1.2f * 0.5f * (1f - MathF.Cos(MathF.PI * phase));
            }
            else if (timeMs >= 150f && timeMs < 450f)
            {
                depthMm = 1.2f;
            }

            return depthMm * spatialFalloff;
        }

        var sw = Stopwatch.StartNew();
        float dt = 0.1f;
        int steps = 5000;

        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;
            Parallel.For(0, neurons.Count, i =>
            {
                var n = neurons[i];
                float distToProbe = Vector3.Distance(n.Center, probeCenter);
                if (distToProbe <= n.BoundingRadiusMm + 6.0f)
                {
                    n.Step(t, dt, ProbeStimulus3D);
                }
            });
        }
        sw.Stop();

        int activeNeurons = neurons.Count(n => n.TrunkSpikeTimes.Count > 0);
        int totalSpikes = neurons.Sum(n => n.TrunkSpikeTimes.Count);
        var topNeuron = neurons.OrderByDescending(n => n.TrunkSpikeTimes.Count).First();

        Console.WriteLine($"Completed 5,000 steps across {neurons.Count:N0} neurons in {sw.ElapsedMilliseconds} ms!");
        Console.WriteLine($"  * Activated SAI Neurons: {activeNeurons} (overlapping receptive fields on Index Tip)");
        Console.WriteLine($"  * Total Population Spikes: {totalSpikes:N0}");
        Console.WriteLine($"  * Peak Responding Neuron (#{topNeuron.Id}): {topNeuron.TrunkSpikeTimes.Count} spikes");
    }
}
