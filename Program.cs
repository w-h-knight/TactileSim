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
        Console.WriteLine("=== TactileSim: Full 3D Right Hand -> Peripheral Nerves -> Brachial Plexus -> DRG ===");
        var sw = Stopwatch.StartNew();

        // 1. Build 360-degree 3D Right Hand SAI population
        IHandSurface handSurface = new ParametricHandSurface();
        var neurons = ArborFactory.BuildHandPopulation(handSurface, densityScale: 1.0f, masterSeed: 42);
        sw.Stop();

        int totalHeminodes = neurons.Sum(n => n.Heminodes.Length);
        int totalComplexes = neurons.Sum(n => n.Complexes.Length);
        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {neurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}");

        // 2. Initialize Peripheral Nerves (Median, Ulnar, Radial) & DRGs (C6, C7, C8, T1)
        var nerves = new Dictionary<PeripheralNerveType, PeripheralNerve>
        {
            [PeripheralNerveType.Median] = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Median), 101),
            [PeripheralNerveType.Ulnar]  = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Ulnar),  102),
            [PeripheralNerveType.Radial] = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Radial), 103)
        };

        var drgs = new Dictionary<DrgLevel, DorsalRootGanglion>
        {
            [DrgLevel.C6] = new DorsalRootGanglion(DrgLevel.C6, 201),
            [DrgLevel.C7] = new DorsalRootGanglion(DrgLevel.C7, 202),
            [DrgLevel.C8] = new DorsalRootGanglion(DrgLevel.C8, 203),
            [DrgLevel.T1] = new DorsalRootGanglion(DrgLevel.T1, 204)
        };

        var plexus = new BrachialPlexus(drgs);

        // Route every neuron through its anatomical Peripheral Nerve and register its soma in its single home DRG
        foreach (var n in neurons)
        {
            var (nerveType, drgLevel) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            nerves[nerveType].AssignAfferent(n, drgLevel);
            drgs[drgLevel].RegisterNeuron(n);
        }

        Console.WriteLine("Anatomical Nerve & DRG Routing Distribution:");
        foreach (var kv in nerves)
        {
            int count = kv.Value.Fascicles.Sum(f => f.Axons.Count);
            Console.WriteLine($"  * {kv.Key,-8} Nerve: {count,5:N0} axons across {kv.Value.Fascicles.Count} fascicles");
        }
        foreach (var kv in drgs)
        {
            Console.WriteLine($"  * {kv.Key,-8} DRG:   {kv.Value.NeuronCount,5:N0} pseudounipolar somata");
        }

        // Optional: Add a FocalCompressionZone on the Median nerve to simulate Carpal Tunnel entrapment
        // nerves[PeripheralNerveType.Median].CompressionZones.Add(new FocalCompressionZone { Name = "Carpal Tunnel", Severity = 0.0f });

        // 3. Export interactive 3D HTML visualizer
        string outDir = AppContext.BaseDirectory;
        string htmlPath = Path.Combine(outDir, "right_hand_3d_map.html");
        HandVisualizer.ExportInteractiveHtml(neurons, htmlPath);
        Console.WriteLine($"Exported interactive 3D HTML map:  {htmlPath}");

        try
        {
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
        catch { }

        // 4. Run End-to-End 3D Touch Simulation (Index + Middle Fingertip Press -> Nerve -> Plexus -> DRG -> CNS)
        Console.WriteLine("Running 500 ms 3D Multi-Finger Probe Simulation...");
        var indexTip = neurons.Where(n => n.Zone == HandZone.IndexDistalPad)
                              .OrderByDescending(n => n.Center.Y).First().Center;
        var middleTip = neurons.Where(n => n.Zone == HandZone.MiddleDistalPad)
                               .OrderByDescending(n => n.Center.Y).First().Center;

        float ProbeStimulus3D(Vector3 pos, Vector3 normal, float timeMs)
        {
            if (timeMs < 50f || timeMs > 450f) return 0f;

            float envelope = 1.0f;
            if (timeMs < 120f)
                envelope = 0.5f * (1f - MathF.Cos(MathF.PI * (timeMs - 50f) / 70f));
            else if (timeMs > 380f)
                envelope = 0.5f * (1f - MathF.Cos(MathF.PI * (450f - timeMs) / 70f));

            float dIdxSq = Vector3.DistanceSquared(pos, indexTip);
            float dMidSq = Vector3.DistanceSquared(pos, middleTip);
            float spatial = MathF.Exp(-dIdxSq / (2f * 3.0f * 3.0f)) + 0.8f * MathF.Exp(-dMidSq / (2f * 3.0f * 3.0f));
            return 1.2f * envelope * spatial;
        }

        // Cull untouched neurons outside probe spheres for fast stepping
        var activeNeurons = neurons.Where(n =>
            Vector3.Distance(n.Center, indexTip) <= 15f + n.BoundingRadiusMm ||
            Vector3.Distance(n.Center, middleTip) <= 15f + n.BoundingRadiusMm).ToList();

        float dt = 0.1f;
        int steps = (int)(500f / dt);
        var plexusBuffer = new List<PlexusTransitSpike>(256);

        sw.Restart();
        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;

            // A. Peripheral skin transduction & heminode firing
            Parallel.ForEach(activeNeurons, n => n.Step(t, dt, ProbeStimulus3D));

            // B. Propagate spikes along Median, Ulnar, and Radial nerve fascicles
            plexusBuffer.Clear();
            foreach (var nerve in nerves.Values)
            {
                nerve.PropagateSpikes(plexusBuffer);
            }

            // C. Sort through Brachial Plexus into home DRGs (C6-T1) and filter across T-junctions
            if (plexusBuffer.Count > 0)
            {
                plexus.RouteSpikesToDrgs(plexusBuffer);
            }

            // D. Update DRG extracellular K+ and Satellite Glial Cell (SGC) microenvironment
            foreach (var drg in drgs.Values)
            {
                drg.StepGanglionEnvironment(dt);
            }
        }
        sw.Stop();

        int totalPeriphSpikes = activeNeurons.Sum(n => n.PeripheralSpikeTimes.Count);
        int totalCentralSpikes = activeNeurons.Sum(n => n.CentralSpikeTimes.Count);
        Console.WriteLine($"Simulated {activeNeurons.Count} active neurons across 5,000 steps in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Peripheral Heminode Spikes Emitted: {totalPeriphSpikes:N0}");
        Console.WriteLine($"  * Central CNS Spikes Exiting DRGs:    {totalCentralSpikes:N0}");
        foreach (var kv in drgs)
        {
            if (kv.Value.TotalIncomingSpikes > 0)
            {
                Console.WriteLine($"    - {kv.Key} DRG: {kv.Value.TotalIncomingSpikes} incoming -> {kv.Value.TotalCentralSpikesEmitted} passed T-junction ({kv.Value.TotalFilteredOutSpikes} filtered)");
            }
        }
    }
}
