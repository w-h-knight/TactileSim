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
        Console.WriteLine("=== TactileSim: 3D Hand (SAI + Hair Follicles) -> Nerves -> Plexus -> DRG ===");

        var sw = Stopwatch.StartNew();

        // 1. Build 360-degree parametric right hand & saturated SAI population
        var handSurface = new ParametricHandSurface();
        var saiNeurons = ArborFactory.BuildHandPopulation(handSurface, densityScale: 1.0f, masterSeed: 42);
        sw.Stop();

        int totalHeminodes = saiNeurons.Sum(n => n.Heminodes.Length);
        int totalComplexes = saiNeurons.Sum(n => n.Complexes.Length);
        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {saiNeurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}");

        // 2. Export interactive 3D HTML map
        string htmlPath = Path.Combine(AppContext.BaseDirectory, "right_hand_3d_map.html");
        HandVisualizer.ExportInteractiveHtml(saiNeurons, htmlPath);
        Console.WriteLine();
        Console.WriteLine($"Exported interactive 3D HTML map:  {htmlPath}");

        // 3. Scenario A & B: Palmar Two-Finger Pad Probe (Healthy vs. Carpal Tunnel)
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

        RunMultiModalScenario(
            "Scenario A: Healthy Two-Finger Pad Probe (Index + Middle)",
            saiNeurons,
            follicles: null,
            hairNeurons: null,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.0f);

        RunMultiModalScenario(
            "Scenario B: Carpal Tunnel Entrapment (0.75 Severity on Median Nerve)",
            saiNeurons,
            follicles: null,
            hairNeurons: null,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.75f);

        // 4. Build Male vs. Female Dorsal Hair Follicle Populations
        var maleFollicles = HairFollicleFactory.BuildDorsalFollicles(handSurface, HairProfileConfig.AdultMaleDefault, seed: 314);
        var maleHairNeurons = HairFollicleArborFactory.BuildDorsalHairPopulation(maleFollicles, seed: 515);

        var femaleFollicles = HairFollicleFactory.BuildDorsalFollicles(handSurface, HairProfileConfig.AdultFemaleDefault, seed: 314);
        var femaleHairNeurons = HairFollicleArborFactory.BuildDorsalHairPopulation(femaleFollicles, seed: 515);

        Console.WriteLine();
        Console.WriteLine("Dorsal Hair Follicle & Afferent Populations:");
        Console.WriteLine($"  * Adult Male:   {maleFollicles.Count:N0} follicles ({maleFollicles.Count(f => f.FollicleType == HairFollicleType.Terminal)} terminal, {maleFollicles.Count(f => f.FollicleType == HairFollicleType.Vellus)} vellus) -> {maleHairNeurons.Count:N0} hair neurons");
        Console.WriteLine($"  * Adult Female: {femaleFollicles.Count:N0} follicles ({femaleFollicles.Count(f => f.FollicleType == HairFollicleType.Terminal)} terminal, {femaleFollicles.Count(f => f.FollicleType == HairFollicleType.Vellus)} vellus) -> {femaleHairNeurons.Count:N0} hair neurons");

        // Against-grain brush sweep (distal-to-proximal, opposite natural hair grain)
        var againstGrainBrush = new MovingSweepStimulus3D
        {
            StartPoint = new Vector3(-18.0f, 82.0f, -8.5f),
            EndPoint = new Vector3(22.0f, 32.0f, -8.5f),
            ContactRadiusMm = 6.5f,
            PeakDepthMm = 0.75f,
            StartMs = 30f,
            DurationMs = 380f,
            DorsalOnly = true
        };

        // With-grain brush sweep (proximal-to-distal, aligned with natural hair grain)
        var withGrainBrush = new MovingSweepStimulus3D
        {
            StartPoint = new Vector3(22.0f, 32.0f, -8.5f),
            EndPoint = new Vector3(-18.0f, 82.0f, -8.5f),
            ContactRadiusMm = 6.5f,
            PeakDepthMm = 0.75f,
            StartMs = 30f,
            DurationMs = 380f,
            DorsalOnly = true
        };

        RunMultiModalScenario(
            "Scenario C: Adult Male Dorsal Brush (Against Grain - SAI + Hair Follicles)",
            saiNeurons,
            maleFollicles.ToArray(),
            maleHairNeurons,
            againstGrainBrush,
            durationMs: 460f,
            carpalTunnelSeverity: 0.0f);

        RunMultiModalScenario(
            "Scenario D: Adult Female Dorsal Brush (Against Grain - Vellus + C-LTMR + Field)",
            saiNeurons,
            femaleFollicles.ToArray(),
            femaleHairNeurons,
            againstGrainBrush,
            durationMs: 460f,
            carpalTunnelSeverity: 0.0f);

        RunMultiModalScenario(
            "Scenario E: Adult Female Dorsal Brush (With Grain - Directional D-Hair Check)",
            saiNeurons,
            femaleFollicles.ToArray(),
            femaleHairNeurons,
            withGrainBrush,
            durationMs: 460f,
            carpalTunnelSeverity: 0.0f);
    }

    static void RunMultiModalScenario(
        string title,
        List<SaiSensoryNeuron> saiNeurons,
        HairFollicle[]? follicles,
        List<HairFollicleNeuron>? hairNeurons,
        IStimulus3D stimulus,
        float durationMs,
        float carpalTunnelSeverity)
    {
        Console.WriteLine();
        Console.WriteLine($"--- {title} ({durationMs:F0} ms) ---");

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

        var allAfferents = new List<ISensoryAfferent>(saiNeurons.Count + (hairNeurons?.Count ?? 0));
        allAfferents.AddRange(saiNeurons);
        if (hairNeurons != null)
            allAfferents.AddRange(hairNeurons);

        foreach (var a in allAfferents)
        {
            a.PeripheralSpikeTimes.Clear();
            a.CentralSpikeTimes.Clear();
            var (nerveType, homeDrg) = PeripheralNerve.MapAnatomyToNerveAndDrg(a.Zone, a.Center);
            nerves[nerveType].AssignAfferent(a, homeDrg);
            drgs[homeDrg].RegisterNeuron(a);
        }

        var activeSai = saiNeurons
            .Where(n => stimulus.IntersectsBoundingSphere(n.Center, n.BoundingRadiusMm + n.SkinBlurSigmaMm * 3.0f))
            .ToList();

        var activeHair = hairNeurons != null
            ? hairNeurons.Where(n => stimulus.IntersectsBoundingSphere(n.Center, n.BoundingRadiusMm + 8.0f)).ToList()
            : new List<HairFollicleNeuron>();

        float dt = 0.1f;
        int steps = (int)(durationMs / dt);
        var transitBuffer = new List<PlexusTransitSpike>(256);
        var sw = Stopwatch.StartNew();

        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;

            if (follicles != null && activeHair.Count > 0)
            {
                HairFollicleArborFactory.UpdateFollicleMechanics(follicles, t, dt, stimulus);
            }

            Parallel.ForEach(activeSai, n =>
            {
                n.Step(t, dt, (pos, norm, time) => stimulus.Sample(pos, norm, time, n.SkinBlurSigmaMm));
            });

            if (follicles != null && activeHair.Count > 0)
            {
                Parallel.ForEach(activeHair, h =>
                {
                    h.Step(t, dt, follicles);
                });
            }

            transitBuffer.Clear();
            foreach (var nerve in nerves.Values)
                nerve.PropagateSpikes(transitBuffer);

            if (transitBuffer.Count > 0)
                plexus.RouteSpikesToDrgs(transitBuffer);

            foreach (var drg in drgs.Values)
                drg.StepGanglionEnvironment(dt);
        }

        sw.Stop();

        int saiPeriph = activeSai.Sum(n => n.PeripheralSpikeTimes.Count);
        int hairPeriph = activeHair.Sum(n => n.PeripheralSpikeTimes.Count);
        int centralTotal = drgs.Values.Sum(d => d.TotalCentralSpikesEmitted);

        Console.WriteLine($"Simulated {activeSai.Count} SAI + {activeHair.Count} Hair afferents in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * SAI Peripheral Spikes:  {saiPeriph:N0}");
        if (hairNeurons != null)
        {
            int raSpikes = activeHair.Where(h => h.SubType == HairAfferentSubType.AbetaRaLanceolate).Sum(h => h.PeripheralSpikeTimes.Count);
            int dHairSpikes = activeHair.Where(h => h.SubType == HairAfferentSubType.AdeltaDHair).Sum(h => h.PeripheralSpikeTimes.Count);
            int cLtmrSpikes = activeHair.Where(h => h.SubType == HairAfferentSubType.CLtmr).Sum(h => h.PeripheralSpikeTimes.Count);
            int fieldSpikes = activeHair.Where(h => h.SubType == HairAfferentSubType.AbetaFieldLtmr).Sum(h => h.PeripheralSpikeTimes.Count);
            Console.WriteLine($"  * Hair Peripheral Spikes: {hairPeriph:N0} (Abeta-RA: {raSpikes}, Adelta-DHair: {dHairSpikes}, C-LTMR: {cLtmrSpikes}, Field-LTMR: {fieldSpikes})");
        }
        Console.WriteLine($"  * Total Central CNS Spikes Exiting DRGs: {centralTotal:N0}");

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
