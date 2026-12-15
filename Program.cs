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

        var handSurface = new ParametricHandSurface();
        var skeleton = new HandSkeleton();
        var musculature = new HandMusculature(skeleton);
        var saiNeurons = ArborFactory.BuildHandPopulation(handSurface, densityScale: 1.0f, masterSeed: 42, skeleton: skeleton);
        sw.Stop();

        int totalHeminodes = saiNeurons.Sum(n => n.Heminodes.Length);
        int totalComplexes = saiNeurons.Sum(n => n.Complexes.Length);
        int boneCollisions = 0;
        float minTrunkBoneClearanceMm = float.MaxValue;
        foreach (var n in saiNeurons)
        {
            foreach (var pt in n.MainAxonTrunkPath)
            {
                float d = skeleton.DistanceToNearestBone(pt, out _, out _);
                if (d < minTrunkBoneClearanceMm) minTrunkBoneClearanceMm = d;
                if (d < 0f) boneCollisions++;
            }
        }

        int tendonBoneCollisions = 0;
        foreach (var tendon in musculature.Tendons)
        {
            foreach (var pt in tendon.Path)
            {
                if (skeleton.IsInsideBone(pt))
                    tendonBoneCollisions++;
            }
        }

        Console.WriteLine($"Generated 3D Right Hand SAI Map in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Osteology:                  {skeleton.Bones.Count} bones ({skeleton.Joints.Count} joints)");
        Console.WriteLine($"  * Musculature & Tendons:      {musculature.Muscles.Count} intrinsic muscles, {musculature.Tendons.Count} tendons, {musculature.Ligaments.Count} ligaments/pulleys");
        Console.WriteLine($"  * Nerve-Bone Clearance:       min {minTrunkBoneClearanceMm:F2} mm ({boneCollisions} nerve / {tendonBoneCollisions} tendon bone collisions)");
        Console.WriteLine($"  * Total SAI Sensory Neurons:  {saiNeurons.Count:N0}");
        Console.WriteLine($"  * Total Heminodes:            {totalHeminodes:N0}");
        Console.WriteLine($"  * Total Merkel Complexes:     {totalComplexes:N0}");

        string htmlPath = Path.Combine(AppContext.BaseDirectory, "right_hand_3d_map.html");
        HandVisualizer.ExportInteractiveHtml(saiNeurons, htmlPath);
        Console.WriteLine($"\nExported interactive 3D HTML map:  {htmlPath}");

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

        RunPalmarScenario(
            "Scenario A: Healthy Two-Finger Pad Probe (Index + Middle)",
            saiNeurons,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.0f);

        RunPalmarScenario(
            "Scenario B: Carpal Tunnel Entrapment (0.75 Severity on Median Nerve)",
            saiNeurons,
            probeStimulus,
            durationMs: 480f,
            carpalTunnelSeverity: 0.75f);

        var dorsalSweepAgainstGrain = new MovingSweepStimulus3D
        {
            StartPoint = new Vector3(-18.0f, 82.0f, -8.5f),
            EndPoint = new Vector3(22.0f, 32.0f, -8.5f),
            ContactRadiusMm = 6.0f,
            PeakDepthMm = 0.85f,
            StartMs = 20f,
            DurationMs = 380f,
            DorsalOnly = true
        };
        Vector3 againstGrainVelocity = (dorsalSweepAgainstGrain.EndPoint - dorsalSweepAgainstGrain.StartPoint) / dorsalSweepAgainstGrain.DurationMs;

        var dorsalSweepWithGrain = new MovingSweepStimulus3D
        {
            StartPoint = new Vector3(22.0f, 32.0f, -8.5f),
            EndPoint = new Vector3(-18.0f, 82.0f, -8.5f),
            ContactRadiusMm = 6.0f,
            PeakDepthMm = 0.85f,
            StartMs = 20f,
            DurationMs = 380f,
            DorsalOnly = true
        };
        Vector3 withGrainVelocity = (dorsalSweepWithGrain.EndPoint - dorsalSweepWithGrain.StartPoint) / dorsalSweepWithGrain.DurationMs;

        RunDorsalHairScenario(
            "Scenario C: Adult Male Dorsal Brush (Against Hair Grain)",
            handSurface,
            skeleton,
            saiNeurons,
            HairProfileConfig.AdultMaleDefault,
            dorsalSweepAgainstGrain,
            againstGrainVelocity,
            durationMs: 440f);

        RunDorsalHairScenario(
            "Scenario D: Adult Female Dorsal Brush (Against Hair Grain)",
            handSurface,
            skeleton,
            saiNeurons,
            HairProfileConfig.AdultFemaleDefault,
            dorsalSweepAgainstGrain,
            againstGrainVelocity,
            durationMs: 440f);

        RunDorsalHairScenario(
            "Scenario E: Adult Female Dorsal Brush (With Hair Grain)",
            handSurface,
            skeleton,
            saiNeurons,
            HairProfileConfig.AdultFemaleDefault,
            dorsalSweepWithGrain,
            withGrainVelocity,
            durationMs: 440f);

        RunKinematicsAndTissueFieldScenario(skeleton, musculature, probeStimulus);
    }

    static void RunPalmarScenario(
        string title,
        List<SaiSensoryNeuron> neurons,
        IStimulus3D stimulus,
        float durationMs,
        float carpalTunnelSeverity)
    {
        Console.WriteLine($"\n--- {title} ({durationMs:F0} ms) ---");

        var (nerves, drgs, plexus) = BuildNerveAndDrgNetwork(carpalTunnelSeverity);

        foreach (var n in neurons)
        {
            n.PeripheralSpikeTimes.Clear();
            n.CentralSpikeTimes.Clear();
            var (nerveType, homeDrg) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            nerves[nerveType].AssignAfferent(n, homeDrg);
            drgs[homeDrg].RegisterNeuron(n);
        }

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

            Parallel.ForEach(activeNeurons, n =>
            {
                n.Step(t, dt, (pos, norm, time) => stimulus.Sample(pos, norm, time, n.SkinBlurSigmaMm));
            });

            StepNerveAndDrgPipeline(dt, nerves, plexus, drgs, transitBuffer);
        }

        sw.Stop();

        int peripheralSpikes = activeNeurons.Sum(n => n.PeripheralSpikeTimes.Count);
        int centralSpikes = drgs.Values.Sum(d => d.TotalCentralSpikesEmitted);

        Console.WriteLine($"Simulated {activeNeurons.Count} active SAI neurons in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Peripheral Heminode Spikes Emitted: {peripheralSpikes:N0}");
        Console.WriteLine($"  * Central CNS Spikes Exiting DRGs:    {centralSpikes:N0}");
        PrintDrgBreakdown(drgs);
    }

    static void RunDorsalHairScenario(
        string title,
        IHandSurface handSurface,
        HandSkeleton skeleton,
        List<SaiSensoryNeuron> saiNeurons,
        HairProfileConfig profile,
        IStimulus3D stimulus,
        Vector3 brushVelocityMmPerMs,
        float durationMs)
    {
        Console.WriteLine($"\n--- {title} ({durationMs:F0} ms) ---");

        var follicles = HairFollicleFactory.BuildDorsalFollicles(handSurface, profile, densityScale: 1.0f, seed: 314).ToArray();
        var hairNeurons = HairFollicleArborFactory.BuildDorsalHairNeurons(follicles, startingNeuronId: saiNeurons.Count, seed: 515, skeleton: skeleton);

        int terminalCount = follicles.Count(f => f.FollicleType == HairFollicleType.Terminal);
        int intermediateCount = follicles.Count(f => f.FollicleType == HairFollicleType.Intermediate);
        int vellusCount = follicles.Count(f => f.FollicleType == HairFollicleType.Vellus);

        Console.WriteLine($"Dorsal Follicles ({profile.ProfileName}): {follicles.Length:N0} total (Terminal: {terminalCount}, Intermediate: {intermediateCount}, Vellus: {vellusCount})");
        Console.WriteLine($"Dorsal Hair Afferents Wired: {hairNeurons.Count:N0}");

        var (nerves, drgs, plexus) = BuildNerveAndDrgNetwork(carpalTunnelSeverity: 0.0f);

        foreach (var n in saiNeurons)
        {
            n.PeripheralSpikeTimes.Clear();
            n.CentralSpikeTimes.Clear();
            var (nerveType, homeDrg) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            nerves[nerveType].AssignAfferent(n, homeDrg);
            drgs[homeDrg].RegisterNeuron(n);
        }

        foreach (var hn in hairNeurons)
        {
            var (nerveType, homeDrg) = PeripheralNerve.MapAnatomyToNerveAndDrg(hn.Zone, hn.Center);
            nerves[nerveType].AssignAfferent(hn, homeDrg);
            drgs[homeDrg].RegisterNeuron(hn);
        }

        var activeSai = saiNeurons
            .Where(n => stimulus.IntersectsBoundingSphere(n.Center, n.BoundingRadiusMm + n.SkinBlurSigmaMm * 3.0f))
            .ToList();

        var activeHair = hairNeurons
            .Where(n => stimulus.IntersectsBoundingSphere(n.Center, n.BoundingRadiusMm + 6.0f))
            .ToList();

        float dt = 0.1f;
        int steps = (int)(durationMs / dt);
        var transitBuffer = new List<PlexusTransitSpike>(256);
        var sw = Stopwatch.StartNew();

        for (int s = 0; s < steps; s++)
        {
            float t = s * dt;

            HairFollicleArborFactory.UpdateFollicleMechanics(follicles, t, dt, stimulus, brushVelocityMmPerMs);

            Parallel.ForEach(activeHair, hn =>
            {
                hn.Step(t, dt, follicles);
            });

            Parallel.ForEach(activeSai, n =>
            {
                n.Step(t, dt, (pos, norm, time) => stimulus.Sample(pos, norm, time, n.SkinBlurSigmaMm));
            });

            StepNerveAndDrgPipeline(dt, nerves, plexus, drgs, transitBuffer);
        }

        sw.Stop();

        int raLanceolateSpikes = activeHair.Where(h => h.Subtype == HairReceptorSubtype.AbetaRaLanceolate).Sum(h => h.PeripheralSpikeTimes.Count);
        int dHairSpikes = activeHair.Where(h => h.Subtype == HairReceptorSubtype.AdeltaDHair).Sum(h => h.PeripheralSpikeTimes.Count);
        int cLtmrSpikes = activeHair.Where(h => h.Subtype == HairReceptorSubtype.CLtmr).Sum(h => h.PeripheralSpikeTimes.Count);
        int fieldLtmrSpikes = activeHair.Where(h => h.Subtype == HairReceptorSubtype.AbetaFieldLtmr).Sum(h => h.PeripheralSpikeTimes.Count);
        int saiTouchDomeSpikes = activeSai.Sum(n => n.PeripheralSpikeTimes.Count);
        int totalCentral = drgs.Values.Sum(d => d.TotalCentralSpikesEmitted);

        Console.WriteLine($"Simulated {activeHair.Count} hair + {activeSai.Count} touch-dome neurons in {sw.ElapsedMilliseconds} ms:");
        Console.WriteLine($"  * Abeta RA Lanceolate Spikes: {raLanceolateSpikes:N0}");
        Console.WriteLine($"  * Adelta D-Hair Spikes:       {dHairSpikes:N0}");
        Console.WriteLine($"  * C-LTMR Affective Spikes:    {cLtmrSpikes:N0}");
        Console.WriteLine($"  * Abeta Field-LTMR Spikes:    {fieldLtmrSpikes:N0}");
        Console.WriteLine($"  * SAI Touch-Dome Spikes:      {saiTouchDomeSpikes:N0}");
        Console.WriteLine($"  * Central CNS Spikes Exiting: {totalCentral:N0}");
        PrintDrgBreakdown(drgs);
    }

    static (Dictionary<PeripheralNerveType, PeripheralNerve> Nerves, Dictionary<DrgLevel, DorsalRootGanglion> Drgs, BrachialPlexus Plexus)
        BuildNerveAndDrgNetwork(float carpalTunnelSeverity)
    {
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
        return (nerves, drgs, plexus);
    }

    static void StepNerveAndDrgPipeline(
        float dt,
        Dictionary<PeripheralNerveType, PeripheralNerve> nerves,
        BrachialPlexus plexus,
        Dictionary<DrgLevel, DorsalRootGanglion> drgs,
        List<PlexusTransitSpike> transitBuffer)
    {
        transitBuffer.Clear();
        foreach (var nerve in nerves.Values)
            nerve.PropagateSpikes(transitBuffer);

        if (transitBuffer.Count > 0)
            plexus.RouteSpikesToDrgs(transitBuffer);

        foreach (var drg in drgs.Values)
            drg.StepGanglionEnvironment(dt);
    }

    static void PrintDrgBreakdown(Dictionary<DrgLevel, DorsalRootGanglion> drgs)
    {
        foreach (var kv in drgs)
        {
            int incoming = kv.Value.TotalIncomingSpikes;
            int passed = kv.Value.TotalCentralSpikesEmitted;
            int filtered = kv.Value.TotalFilteredOutSpikes;
            if (incoming > 0)
                Console.WriteLine($"    - {kv.Key} DRG: {incoming} incoming -> {passed} passed T-junction ({filtered} filtered)");
        }
    }

    static void RunKinematicsAndTissueFieldScenario(
        HandSkeleton skeleton,
        HandMusculature musculature,
        IStimulus3D probeStimulus)
    {
        Console.WriteLine("\n--- Scenario F: Articulated HandKinematics & Coupled TissueField Verification ---");

        var kinematics = new HandKinematics(skeleton, musculature);
        var tissueField = new TissueField(skeleton, musculature, kinematics);

        // 1. Verify physiological human ROM clamping (rejects impossible hyperextension & over-abduction)
        kinematics.SetJointTargetDegrees("Index_PIP", flexionDeg: -40f, abductionDeg: 25f, immediate: true);
        var pip = kinematics.GetJoint("Index_PIP");
        kinematics.SetJointTargetDegrees("Index_MCP", flexionDeg: 85f, abductionDeg: 60f, immediate: true);
        var mcp = kinematics.GetJoint("Index_MCP");

        float radToDeg = 180f / MathF.PI;
        Console.WriteLine($"  * ROM Clamping Check:");
        Console.WriteLine($"    - Index_PIP requested (-40, 25) deg -> clamped ({pip.FlexionAngleRad * radToDeg:F1}, {pip.AbductionAngleRad * radToDeg:F1}) deg");
        Console.WriteLine($"    - Index_MCP requested (85, 60) deg  -> clamped ({mcp.FlexionAngleRad * radToDeg:F1}, {mcp.AbductionAngleRad * radToDeg:F1}) deg (collateral ligament narrowing)");

        // 2. Flex wrist & index finger smoothly with active flexor drive, then sample coupled TissueField
        kinematics.SetWristTargetDegrees(flexionDeg: 55f, deviationDeg: 10f);
        kinematics.SetJointTargetDegrees("Index_MCP", flexionDeg: 50f, abductionDeg: 0f);
        kinematics.SetJointTargetDegrees("Index_PIP", flexionDeg: 70f, abductionDeg: 0f);
        kinematics.SetJointTargetDegrees("Index_DIP", flexionDeg: 35f, abductionDeg: 0f);
        kinematics.ExtrinsicMuscles["FDP_Index"].Activation = 0.65f;
        kinematics.ExtrinsicMuscles["FDS_Index"].Activation = 0.45f;

        for (int i = 0; i < 200; i++)
            kinematics.Step(1.0f);

        var fdpIndex = musculature.Tendons.First(t => t.Name == "FDP_Index");
        var edcIndex = musculature.Tendons.First(t => t.Name == "EDC_Index");
        var lumbrical1 = musculature.Muscles.First(m => m.Name == "Lumbrical_1");

        // Sample dorsal knuckle skin stretch vs palmar pad deep Pacinian vibration transfer
        Vector3 dorsalPipSkin = new(26.5f, 119.0f, -8.6f);
        var dorsalSample = tissueField.SampleAt(
            dorsalPipSkin, new Vector3(0f, 0f, -1f), HandZone.DorsalFingers,
            TissueDepthLayer.DeepReticular, baseSkinBlurSigmaMm: 3.8f, timeMs: 180f);

        Vector3 indexPadPos = new(26.0f, 152.0f, 6.8f);
        var pacinianSample = tissueField.SampleAt(
            indexPadPos, new Vector3(0f, 0f, 1f), HandZone.IndexDistalPad,
            TissueDepthLayer.Subcutis, baseSkinBlurSigmaMm: 1.2f, timeMs: 180f,
            externalStimulus: probeStimulus, vibrationFrequencyHz: 250f);

        Console.WriteLine($"  * Musculotendon & Tunnel Dynamics (55 deg wrist flex + Index grip):");
        Console.WriteLine($"    - FDP_Index: excursion {fdpIndex.ExcursionMm:F1} mm, tension {fdpIndex.TensionNewtons:F1} N");
        Console.WriteLine($"    - EDC_Index: excursion {edcIndex.ExcursionMm:F1} mm, tension {edcIndex.TensionNewtons:F1} N");
        Console.WriteLine($"    - Lumbrical_1: stretch {lumbrical1.StretchRatio:F3}x, belly radii ({lumbrical1.EffectiveBellyRadiiMm.X:F2}, {lumbrical1.EffectiveBellyRadiiMm.Z:F2}) mm");
        Console.WriteLine($"    - Carpal Tunnel: {kinematics.CarpalTunnelPressureMmHg:F1} mmHg -> compression severity {kinematics.CarpalTunnelCompressionSeverity:F2}");
        Console.WriteLine($"  * Coupled TissueField Samples:");
        Console.WriteLine($"    - Dorsal Index PIP Ruffini Shear: ({dorsalSample.TangentialShearMm.X:F2}, {dorsalSample.TangentialShearMm.Y:F2}, {dorsalSample.TangentialShearMm.Z:F2}) mm");
        Console.WriteLine($"    - Index Pad Subcutis (250 Hz vib): indent {pacinianSample.IndentationMm:F3} mm, temp {pacinianSample.TemperatureCelsius:F2} C");
    }
}
