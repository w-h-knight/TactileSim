using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum PeripheralNerveType
{
    Median, // Palmar thumb, index, middle, radial half of ring, and dorsal distal tips
    Ulnar,  // Palmar & dorsal pinky, ulnar half of ring, and hypothenar eminence
    Radial  // Dorsal hand and dorsal proximal/middle phalanges of thumb, index, middle, radial ring
}

public enum DrgLevel
{
    C6, // Thumb & radial index
    C7, // Index, middle, & dorsal central hand
    C8, // Ring, pinky, & ulnar hand
    T1  // Medial/ulnar palm border
}

/// <summary>
/// Models localized mechanical entrapment along a peripheral nerve trunk (e.g., Carpal Tunnel Syndrome),
/// disproportionately slowing and blocking large-diameter myelinated A-beta fibers first.
/// </summary>
public class FocalCompressionZone
{
    public string Name { get; set; } = "Carpal Tunnel";
    public float StartDistanceMeters { get; set; } = 0.08f;
    public float LengthMeters { get; set; } = 0.03f;

    /// <summary>
    /// Compression severity from 0.0 (healthy) to 1.0 (severe entrapment).
    /// </summary>
    public float Severity { get; set; } = 0.0f;

    /// <summary>
    /// Computes localized conduction velocity multiplier (1.0 = normal, <1.0 = focal slowing)
    /// and spike conduction block probability based on fiber diameter vulnerability.
    /// </summary>
    public (float VelocityMultiplier, float BlockProbability) EvaluateFiberImpact(AxonFiberType fiberType)
    {
        if (Severity <= 0.001f) return (1.0f, 0.0f);

        // Large-diameter myelinated A-beta fibers are most vulnerable to mechanical compression & ischemia
        float vulnerability = fiberType switch
        {
            AxonFiberType.ABeta => 1.0f,
            AxonFiberType.ADelta => 0.45f,
            AxonFiberType.C => 0.15f,
            _ => 0.5f
        };

        float effectiveSeverity = Math.Clamp(Severity * vulnerability, 0f, 0.98f);
        float velocityMultiplier = MathF.Max(0.15f, 1.0f - effectiveSeverity * 0.75f);
        float blockProbability = effectiveSeverity > 0.45f ? (effectiveSeverity - 0.45f) * 1.4f : 0f;

        return (velocityMultiplier, Math.Clamp(blockProbability, 0f, 0.95f));
    }
}

public readonly record struct NerveConfig(
    PeripheralNerveType NerveType,
    float TotalLengthMeters,
    int FascicleCount,
    float MeanFascicleRadiusMm
);

public readonly record struct PlexusTransitSpike(
    int NeuronId,
    ISensoryAfferent Afferent,
    DrgLevel HomeDrg,
    float PlexusArrivalTimeMs,
    bool IsEctopicOrEphaptic
);

/// <summary>
/// Data-driven peripheral nerve trunk bundling multiple Fascicles and optional FocalCompressionZones,
/// propagating peripheral hand spikes proximally toward the Brachial Plexus.
/// </summary>
public class PeripheralNerve
{
    public PeripheralNerveType NerveType { get; }
    public float TotalLengthMeters { get; }
    public List<Fascicle> Fascicles { get; } = new();
    public List<FocalCompressionZone> CompressionZones { get; } = new();

    private readonly Random _rng;

    public PeripheralNerve(NerveConfig config, int seed = 101)
    {
        NerveType = config.NerveType;
        TotalLengthMeters = config.TotalLengthMeters;
        _rng = new Random(seed);

        for (int f = 0; f < config.FascicleCount; f++)
        {
            float angle = f * (2f * MathF.PI / Math.Max(1, config.FascicleCount));
            float ringOffset = config.FascicleCount > 1 ? config.MeanFascicleRadiusMm * 1.45f : 0f;
            var center = new Vector2(MathF.Cos(angle) * ringOffset, MathF.Sin(angle) * ringOffset);
            Fascicles.Add(new Fascicle(f, $"{config.NerveType}_Fascicle_{f}", config.MeanFascicleRadiusMm, center));
        }
    }

    public static NerveConfig CreateDefaultConfig(PeripheralNerveType type) => type switch
    {
        PeripheralNerveType.Median => new NerveConfig(PeripheralNerveType.Median, TotalLengthMeters: 0.72f, FascicleCount: 6, MeanFascicleRadiusMm: 0.45f),
        PeripheralNerveType.Ulnar  => new NerveConfig(PeripheralNerveType.Ulnar,  TotalLengthMeters: 0.74f, FascicleCount: 5, MeanFascicleRadiusMm: 0.42f),
        PeripheralNerveType.Radial => new NerveConfig(PeripheralNerveType.Radial, TotalLengthMeters: 0.70f, FascicleCount: 4, MeanFascicleRadiusMm: 0.40f),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>
    /// Anatomical dermatome and peripheral nerve territory mapping for a 3D point on the right hand.
    /// </summary>
    public static (PeripheralNerveType Nerve, DrgLevel Drg) MapAnatomyToNerveAndDrg(HandZone zone, Vector3 position)
    {
        // 1. Determine peripheral nerve trunk
        PeripheralNerveType nerve = zone switch
        {
            // Ulnar territory: Pinky (palmar & dorsal), hypothenar, ulnar half of Ring (palmar & dorsal), and ulnar dorsum of hand (dorsal ulnar cutaneous branch)
            HandZone.PinkyDistalPad or HandZone.PinkyMiddle or HandZone.PinkyProximal or HandZone.PalmHypothenar => PeripheralNerveType.Ulnar,
            HandZone.RingDistalPad or HandZone.RingMiddle or HandZone.RingProximal =>
                position.X < -12f ? PeripheralNerveType.Ulnar : PeripheralNerveType.Median,

            // Dorsal hand: Radial superficial branch radially, dorsal ulnar cutaneous branch ulnar to 4th metacarpal midline (X < -12)
            HandZone.DorsalHand => position.X < -12f ? PeripheralNerveType.Ulnar : PeripheralNerveType.Radial,

            // Dorsal fingers:
            //   - Ulnar side (Pinky & ulnar half of Ring, X < -12): Ulnar nerve (dorsal ulnar cutaneous prox/mid, palmar ulnar digital on distal phalanx)
            //   - Radial side (Thumb, Index, Middle, radial Ring): Radial nerve prox/mid; Median palmar digital wrap on distal phalanx of Index/Middle/radial Ring
            HandZone.DorsalFingers =>
                position.X < -12f ? PeripheralNerveType.Ulnar :
                IsDorsalDistalMedianTip(position) ? PeripheralNerveType.Median : PeripheralNerveType.Radial,

            // Median territory: Palmar thumb, index, middle, radial ring, thenar, central/distal palm
            _ => PeripheralNerveType.Median
        };

        // 2. Determine single home DRG spinal level (C6, C7, C8, T1)
        DrgLevel drg = zone switch
        {
            HandZone.ThumbDistalPad or HandZone.ThumbProximal or HandZone.PalmThenar => DrgLevel.C6,
            HandZone.IndexDistalPad or HandZone.IndexMiddle or HandZone.IndexProximal =>
                position.X > 26f ? DrgLevel.C6 : DrgLevel.C7,
            HandZone.MiddleDistalPad or HandZone.MiddleMiddle or HandZone.MiddleProximal or HandZone.PalmDistal => DrgLevel.C7,
            HandZone.RingDistalPad or HandZone.RingMiddle or HandZone.RingProximal => DrgLevel.C8,
            HandZone.PinkyDistalPad or HandZone.PinkyMiddle or HandZone.PinkyProximal => DrgLevel.C8,
            HandZone.PalmHypothenar => position.Y < 35f ? DrgLevel.T1 : DrgLevel.C8,
            HandZone.PalmCentral => position.X >= 0f ? DrgLevel.C7 : DrgLevel.C8,
            HandZone.DorsalHand or HandZone.DorsalFingers =>
                position.X > 15f ? DrgLevel.C6 : (position.X >= -12f ? DrgLevel.C7 : DrgLevel.C8),
            _ => DrgLevel.C7
        };

        return (nerve, drg);
    }

    private static bool IsDorsalDistalMedianTip(Vector3 pos)
    {
        // Dorsal thumb stays Radial; Index/Middle/radial Ring distal phalanges receive Median palmar digital branches
        if (pos.X > 34f && pos.Y < 85f) return false;
        if (pos.X > 16f) return pos.Y > 142f;   // Index DIP ~142 mm
        if (pos.X > -3f) return pos.Y > 151f;   // Middle DIP ~151 mm
        return pos.Y > 144f;                    // Radial Ring DIP ~144 mm
    }

    public void AssignAfferent(ISensoryAfferent afferent, DrgLevel homeDrg)
    {
        // Somatotopic fascicle grouping by anatomical zone hash
        int fascicleIdx = Math.Abs(afferent.Zone.GetHashCode()) % Fascicles.Count;
        Fascicles[fascicleIdx].AddAxon(afferent, homeDrg, _rng);
    }

    /// <summary>
    /// Propagates newly emitted peripheral spikes along each fascicle, applying focal compression
    /// slowdowns/blocks and local ephaptic cross-excitation before delivering spikes to the Brachial Plexus.
    /// </summary>
    public void PropagateSpikes(List<PlexusTransitSpike> plexusOutputBuffer)
    {
        foreach (var fascicle in Fascicles)
        {
            var axons = fascicle.Axons;
            for (int i = 0; i < axons.Count; i++)
            {
                var axon = axons[i];
                var spikes = axon.Afferent.PeripheralSpikeTimes;
                if (axon.LastProcessedSpikeIdx >= spikes.Count)
                    continue;

                // Evaluate cumulative focal compression impact along this nerve trunk
                float velocityMult = 1.0f;
                float blockProb = 0.0f;
                foreach (var zone in CompressionZones)
                {
                    var (vMult, bProb) = zone.EvaluateFiberImpact(axon.Afferent.FiberType);
                    velocityMult *= vMult;
                    blockProb = 1f - (1f - blockProb) * (1f - bProb);
                }

                float effectiveVelocity = axon.BaseConductionMs * velocityMult;
                float conductionDelayMs = (TotalLengthMeters / effectiveVelocity) * 1000.0f;

                while (axon.LastProcessedSpikeIdx < spikes.Count)
                {
                    float tPeriph = spikes[axon.LastProcessedSpikeIdx];
                    axon.LastProcessedSpikeIdx++;

                    // Check focal conduction block (e.g., severe Carpal Tunnel entrapment)
                    if (blockProb > 0f && _rng.NextSingle() < blockProb)
                        continue;

                    float arrivalMs = tPeriph + conductionDelayMs;
                    plexusOutputBuffer.Add(new PlexusTransitSpike(
                        axon.NeuronId, axon.Afferent, axon.HomeDrg, arrivalMs, IsEctopicOrEphaptic: false));

                    // Ephaptic coupling: under compression/demyelination, an active spike can rarely trigger
                    // an ephaptic ectopic spike in an immediately adjacent neighbor within the same fascicle
                    if (velocityMult < 0.75f)
                    {
                        for (int j = 0; j < axons.Count; j++)
                        {
                            if (i == j) continue;
                            float weight = fascicle.ComputeEphapticWeight(i, j);
                            if (weight > 0.02f && _rng.NextSingle() < weight * (1f - velocityMult))
                            {
                                var neighbor = axons[j];
                                float neighborDelayMs = (TotalLengthMeters / (neighbor.BaseConductionMs * velocityMult)) * 1000.0f;
                                plexusOutputBuffer.Add(new PlexusTransitSpike(
                                    neighbor.NeuronId, neighbor.Afferent, neighbor.HomeDrg,
                                    tPeriph + neighborDelayMs, IsEctopicOrEphaptic: true));
                            }
                        }
                    }
                }

                axons[i] = axon;
            }
        }
    }
}
