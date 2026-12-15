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
        Console.WriteLine("=== TactileSim: Full 3D Right Hand -> Extra-Osseous Nerves -> Brachial Plexus -> DRG ===");

        // 1. Build the 360-degree 3D Right Hand SAI population with extra-osseous nerve splines
        var sw = Stopwatch.StartNew();
        IHandSurface handSurface = new ParametricHandSurface();
        var neurons = ArborFactory.BuildHandPopulation(handSurface, densityScale: 1.0f, masterSeed: 42);
        sw.Stop();

        int totalComplexes = neurons.Sum(n => n.Complexes.Length);
        int totalHeminodes = neurons.Sum(n => n.Heminodes.Length);

        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {neurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}");

        // 2. Construct Peripheral Nerves (Median, Ulnar, Radial), Brachial Plexus, and C6-T1 DRGs
        var nerves = new Dictionary<PeripheralNerveType, PeripheralNerve>
        {
            [PeripheralNerveType.Median] = new PeripheralNerve(NerveConfig.CreateDefault(PeripheralNerveType.Median)),
            [PeripheralNerveType.Ulnar]  = new PeripheralNerve(NerveConfig.CreateDefault(PeripheralNerveType.Ulnar)),
            [PeripheralNerveType.Radial] = new PeripheralNerve(NerveConfig.CreateDefault(PeripheralNerveType.Radial))
        };

        var plexus = new BrachialPlexus();
        var drgs = new Dictionary<DrgLevel, DorsalRootGanglion>
        {
            [DrgLevel.C6] = new DorsalRootGanglion(DrgLevel.C6),
            [DrgLevel.C7] = new DorsalRootGanglion(DrgLevel.C7),
            [DrgLevel.C8] = new DorsalRootGanglion(DrgLevel.C8),
            [DrgLevel.T1] = new DorsalRootGanglion(DrgLevel.T1)
        };

        foreach (var neuron in neurons)
        {
            var (nerveType, drgLevel) = PeripheralNerve.MapAnatomyToNerveAndDrg(neuron.Zone, neuron.Center);
            nerves[nerveType].AssignNeuron(neuron, drgLevel);
        }

        foreach (var nerve in nerves.Values)
            plexus.RouteNerveToDrgs(nerve, drgs);

        Console.WriteLine("
Anatomical Nerve & DRG Routing Distribution:");
        foreach (var nerve in nerves.Values)
            Console.WriteLine($"  * {nerve.Type,-8} Nerve: {nerve.TotalAssignedNeurons,5:N0} axons across {nerve.Fascicles.Count} fascicles");
        foreach (var drg in drgs.Values)
            Console.WriteLine($"  * {drg.Level,-8} DRG:   {drg.TotalNeurons,5:N0} pseudounipolar somata");

        // 3. Export interactive 3D HTML map with extra-osseous nerve splines
        string htmlPath = Path.Combine(AppContext.BaseDirectory, "right_hand_3d_map.html");
        HandVisualizer.ExportInteractiveHtml(neurons, htmlPath);
        Console.WriteLine($"
Exported interactive 3D HTML map:
  {htmlPath}");

        try
        {
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
        catch { }

        // 4. Run 3D Stimulus Experiments using Stimuli3D.cs (with regional SkinBlurSigmaMm convolution)
        var twoFingerProbe = new MultiProbeStimulus3D(
            name: "Two-Finger Pad Probe (Index + Middle Tips)",
            probeCenters: new[]
            {
                new Vector3(29f, 150f, 6.5f), // Index distal pad
                new Vector3(7f, 160f, 6.8f)   // Middle distal pad
            },
            probeRadiusMm: 2.2f,
            maxDepthMm: 1.2f);

        RunStimulusScenario(twoFingerProbe, neurons, nerves, drgs, durationMs: 500f, dt: 0.1f);

        // Reset neuron spike buffers & run a Dorsal Back-of-Hand Moving Brush Sweep
        ResetNeurons(neurons, drgs);
        var dorsalSweep = new MovingSweepStimulus3D(
            name: "Dorsal Hand Brush Sweep (Radial -> Ulnar across Back of Hand)",
            startPos: new Vector3(28f, 48f, -12f),
            endPos: new Vector3(-26f, 52f, -12f),
            startMs: 30f,
            durationMs: 420f,
            brushRadiusMm: 4.5f,
            peakDepthMm: 0.90f,
            dorsalOnly: true);

        RunStimulusScenario(dorsalSweep, neurons, nerves, drgs, durationMs: 500f, dt: 0.1f);
    }

    static void RunStimulusScenario(
        IStimulus3D stimulus,
        List<SaiSensoryNeuron> neurons,
        Dictionary<PeripheralNerveType, PeripheralNerve> nerves,
        Dictionary<DrgLevel, DorsalRootGanglion> drgs,
        float durationMs,
        float dt)
    {
        Console.WriteLine($"
--- Scenario: {stimulus.Name} ({durationMs:F0} ms) ---");
        var sw = Stopwatch.StartNew();

        // Broad-phase spatial cull across full 500 ms window
        var activeNeurons = new List<SaiSensoryNeuron>();
        for (float tSample = 0f; tSample <= durationMs; tSample += 20f)
        {
            foreach (var n in neurons)
            {
                if (!activeNeurons.Contains(n) && stimulus.IsNeuronPotentiallyAffected(n, tSample))
                    activeNeurons.Add(n);
            }
        }

        int steps = (int)(durationMs / dt);
        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;
            Parallel.ForEach(activeNeurons, neuron =>
            {
                if (stimulus.IsNeuronPotentiallyAffected(neuron, t))
                {
                    neuron.Step(t, dt, (pos, norm, time) =>
                        stimulus.Sample(pos, norm, neuron.SkinBlurSigmaMm, time));
                }
            });
        }

        // Propagate peripheral spikes through nerves -> plexus -> DRGs
        foreach (var nerve in nerves.Values)
            nerve.PropagateSpikes(durationMs);

        foreach (var drg in drgs.Values)
            drg.ProcessIncomingSpikes(durationMs);

        sw.Stop();

        int totalPeripheralSpikes = activeNeurons.Sum(n => n.PeripheralSpikeTimes.Count);
        int totalCentralSpikes = activeNeurons.Sum(n => n.CentralSpikeTimes.Count);

        Console.WriteLine($"Simulated {activeNeurons.Count} active neurons in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Peripheral Heminode Spikes Emitted: {totalPeripheralSpikes:N0}");
        Console.WriteLine($"  * Central CNS Spikes Exiting DRGs:    {totalCentralSpikes:N0}");

        foreach (var drg in drgs.Values)
        {
            if (drg.LastIncomingSpikeCount > 0)
            {
                Console.WriteLine($"    - {drg.Level} DRG: {drg.LastIncomingSpikeCount} incoming -> {drg.LastPassedSpikeCount} passed T-junction ({drg.LastFilteredSpikeCount} filtered)");
            }
        }
    }

    static void ResetNeurons(List<SaiSensoryNeuron> neurons, Dictionary<DrgLevel, DorsalRootGanglion> drgs)
    {
        foreach (var n in neurons)
        {
            n.PeripheralSpikeTimes.Clear();
            n.CentralSpikeTimes.Clear();
            for (int h = 0; h < n.Heminodes.Length; h++)
            {
                n.Heminodes[h].Voltage = -70.0f;
                n.Heminodes[h].RefractoryTimer = 0f;
                n.Heminodes[h].PendingResetDelay = -1f;
                n.Heminodes[h].AccumulatedCurrent = 0f;
            }
            for (int c = 0; c < n.Complexes.Length; c++)
            {
                n.Complexes[c].PiezoOpenFraction = 0f;
                n.Complexes[c].MerkelVoltage = -70.0f;
                n.Complexes[c].Calcium = 0f;
                n.Complexes[c].VesiclePool = 1.0f;
                n.Complexes[c].SynapticConductance = 0f;
                n.Complexes[c].LastPressure = 0f;
            }
        }
        foreach (var drg in drgs.Values)
            drg.Reset();
    }
}
