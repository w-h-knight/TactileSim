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
        Console.WriteLine("=== TactileSim: 3D Hand -> Extra-Osseous Nerves -> Brachial Plexus -> DRG ===");

        var sw = Stopwatch.StartNew();

        // 1. Build 360-degree parametric right hand & saturated SAI population
        var handSurface = new ParametricHandSurface();
        var neurons = ArborFactory.BuildHandPopulation(handSurface, densityScale: 1.0f, masterSeed: 42);
        sw.Stop();

        int totalHeminodes = neurons.Sum(n => n.Heminodes.Length);
        int totalComplexes = neurons.Sum(n => n.Complexes.Length);
        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {neurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}");

        // 2. Export interactive 3D HTML map with extra-osseous nerve splines
        string htmlPath = Path.Combine(AppContext.BaseDirectory, "right_hand_3d_map.html");
        HandVisualizer.ExportInteractiveHtml(neurons, htmlPath);
        Console.WriteLine($"\nExported interactive 3D HTML map:  {htmlPath}");

        // 3. Scenario A: Healthy Two-Finger Pad Probe (Index + Middle)
        var probeStimulus = new MultiProbeStimulus3D(new List<TouchProbe3D>
        {
            new TouchProbe3D
            {
                Center = new Vector3(22.0f, 168.0f, 7.0f),
                RadiusMm = 3.5f,
                PeakDepthMm = 1.2f,
                StartMs = 40f,
                RampMs = 60f,
                HoldMs = 250f,
                ReleaseMs = 60f
            },
            new TouchProbe3D
            {
                Center = new Vector3(0.0f, 178.0f, 7.0f),
                RadiusMm = 3.5f,
                PeakDepthMm = 1.1f,
                StartMs = 70f,
                RampMs = 60f,
                HoldMs = 250f,
                ReleaseMs = 60f
            }
        });

        RunScenario(
            "Scenario A: Healthy Two-Finger Pad Probe (Index + Middle)",
            neurons,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.0f);

        // 4. Scenario B: Carpal Tunnel Entrapment (Severity = 0.75 on Median Nerve)
        RunScenario(
            "Scenario B: Carpal Tunnel Entrapment (0.75 Severity on Median Nerve)",
            neurons,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.75f);

        // 5. Scenario C: Dorsal Back-of-Hand Moving Brush Sweep (Radial Nerve -> Touch Domes)
        var dorsalSweep = new MovingSweepStimulus3D
        {
            StartPoint = new Vector3(24.0f, 35.0f, -8.5f),
            EndPoint = new Vector3(-20.0f, 75.0f, -8.5f),
            ContactRadiusMm = 5.5f,
            PeakDepthMm = 0.90f,
            StartMs = 30f,
            DurationMs = 360f,
            DorsalOnly = true
        };

        RunScenario(
            "Scenario C: Dorsal Hand Moving Sweep (Radial Touch Domes)",
            neurons,
            dorsalSweep,
            durationMs: 450f,
            carpalTunnelSeverity: 0.0f);
    }

    static void RunScenario(
        string title,
        List<SaiSensoryNeuron> neurons,
        IStimulus3D stimulus,
        float durationMs,
        float carpalTunnelSeverity)
    {
        Console.WriteLine($"\n--- {title} ({durationMs:F0} ms) ---");

        // Build fresh peripheral nerves, Brachial Plexus & C6-T1 DRG compartments
        var medianNerve = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Median));
        var ulnarNerve = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Ulnar));
        var radialNerve = new PeripheralNerve(PeripheralNerve.CreateDefaultConfig(PeripheralNerveType.Radial));

        if (carpalTunnelSeverity > 0f)
        {
            medianNerve.CompressionZones.Add(new FocalCompressionZone
            {
                Name = "Carpal Tunnel",
                StartDistanceMeters = 0.08f,
                LengthMeters = 0.03f,
                Severity = carpalTunnelSeverity
            });
        }

        var nerves = new Dictionary<PeripheralNerveType, PeripheralNerve>
        {
            { PeripheralNerveType.Median, medianNerve },
            { PeripheralNerveType.Ulnar, ulnarNerve },
            { PeripheralNerveType.Radial, radialNerve }
        };

        var drgs = new Dictionary<DrgLevel, DorsalRootGanglion>
        {
            { DrgLevel.C6, new DorsalRootGanglion(DrgLevel.C6) },
            { DrgLevel.C7, new DorsalRootGanglion(DrgLevel.C7) },
            { DrgLevel.C8, new DorsalRootGanglion(DrgLevel.C8) },
            { DrgLevel.T1, new DorsalRootGanglion(DrgLevel.T1) }
        };

        var plexus = new BrachialPlexus(drgs);

        // Reset spike buffers and route afferents to nerves and home DRGs
        foreach (var n in neurons)
        {
            n.PeripheralSpikeTimes.Clear();
            n.CentralSpikeTimes.Clear();
            var (nerveType, homeDrg) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            nerves[nerveType].AssignAfferent(n, homeDrg);
            drgs[homeDrg].RegisterNeuron(n);
        }

        // Spatial culling: filter neurons within reach of the stimulus bounding volume
        var activeNeurons = neurons
            .Where(n => stimulus.IntersectsBoundingSphere(n.Center, n.BoundingRadiusMm + n.SkinBlurSigmaMm * 3.0f))
            .ToList();

        float dt = 0.1f;
        int steps = (int)(durationMs / dt);
        var transitBuffer = new List<PlexusTransitSpike>(256);
        var sw = Stopwatch.StartNew();

        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;

            // 1. Step peripheral receptor transduction & heminode spike generation
            Parallel.ForEach(activeNeurons, n =>
            {
                n.Step(t, dt, (pos, norm, time) => stimulus.Sample(pos, norm, time, n.SkinBlurSigmaMm));
            });

            // 2. Propagate peripheral spikes through Median, Ulnar & Radial fascicles
            transitBuffer.Clear();
            foreach (var nerve in nerves.Values)
                nerve.PropagateSpikes(transitBuffer);

            // 3. Sort spikes across Brachial Plexus into C6-T1 DRGs
            if (transitBuffer.Count > 0)
                plexus.RouteSpikesToDrgs(transitBuffer);

            // 4. Advance DRG SGC/K+ microenvironment
            foreach (var drg in drgs.Values)
                drg.StepGanglionEnvironment(dt);
        }

        sw.Stop();

        int peripheralSpikes = activeNeurons.Sum(n => n.PeripheralSpikeTimes.Count);
        int centralSpikes = activeNeurons.Sum(n => n.CentralSpikeTimes.Count);

        Console.WriteLine($"Simulated {activeNeurons.Count} active neurons in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Peripheral Heminode Spikes Emitted: {peripheralSpikes:N0}");
        Console.WriteLine($"  * Central CNS Spikes Exiting DRGs:    {centralSpikes:N0}");

        foreach (var kv in drgs)
        {
            int incoming = kv.Value.TotalIncomingSpikes;
            int passed = kv.Value.TotalCentralSpikesEmitted;
            int filtered = kv.Value.TotalFilteredOutSpikes;
            if (incoming > 0)
                Console.WriteLine($"    - {kv.Key} DRG: {incoming} incoming -> {passed} passed T-junction ({filtered} filtered)");
        }
    }
}
