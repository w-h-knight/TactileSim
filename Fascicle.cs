using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Represents a single axon routed inside a peripheral nerve fascicle,
/// including its cross-sectional coordinates for ephaptic field decay calculations.
/// </summary>
public struct FascicleAxon
{
    public int NeuronId;
    public ISensoryAfferent Afferent;
    public DrgLevel HomeDrg;
    public float RadialOffsetMm;      // Distance from fascicle center (0 -> FascicleRadiusMm)
    public float AngleRadians;        // Angular coordinate within cross-section
    public float BaseConductionMs;    // Baseline conduction velocity (m/s)
    public int LastProcessedSpikeIdx; // Index into Afferent.PeripheralSpikeTimes
}

/// <summary>
/// First-class nerve fascicle bundle bounded by perineurium.
/// Models cross-sectional geometry, ephaptic cross-excitation between tightly packed neighbors,
/// and conduction velocity slowdown under focal compression.
/// </summary>
public class Fascicle
{
    public int FascicleId { get; }
    public string Name { get; }
    public float RadiusMm { get; }
    public Vector2 CrossSectionCenterMm { get; }

    public List<FascicleAxon> Axons { get; } = new();

    // Ephaptic coupling parameters (inter-axonal electrical crosstalk inside tight perineurium)
    public float EphapticCouplingStrength { get; set; } = 0.08f;
    public float EphapticSpaceConstantMm { get; set; } = 0.12f;

    public Fascicle(int fascicleId, string name, float radiusMm, Vector2 crossSectionCenterMm)
    {
        FascicleId = fascicleId;
        Name = name;
        RadiusMm = radiusMm;
        CrossSectionCenterMm = crossSectionCenterMm;
    }

    public void AddAxon(ISensoryAfferent afferent, DrgLevel homeDrg, Random rng)
    {
        // Uniform area distribution inside circular fascicle cross-section: r = R * sqrt(u)
        float r = RadiusMm * MathF.Sqrt((float)rng.NextDouble());
        float theta = (float)(rng.NextDouble() * 2.0 * Math.PI);

        float baseVelocity = afferent.FiberType switch
        {
            AxonFiberType.ABeta => 55.0f + ((float)rng.NextDouble() - 0.5f) * 10.0f,
            AxonFiberType.ADelta => 15.0f + ((float)rng.NextDouble() - 0.5f) * 4.0f,
            AxonFiberType.C => 1.2f + ((float)rng.NextDouble() - 0.5f) * 0.3f,
            _ => 50.0f
        };

        Axons.Add(new FascicleAxon
        {
            NeuronId = afferent.Id,
            Afferent = afferent,
            HomeDrg = homeDrg,
            RadialOffsetMm = r,
            AngleRadians = theta,
            BaseConductionMs = baseVelocity,
            LastProcessedSpikeIdx = 0
        });
    }

    public Vector2 GetAxonCrossSectionPosition(int axonIndex)
    {
        var a = Axons[axonIndex];
        return CrossSectionCenterMm + new Vector2(
            a.RadialOffsetMm * MathF.Cos(a.AngleRadians),
            a.RadialOffsetMm * MathF.Sin(a.AngleRadians));
    }

    /// <summary>
    /// Computes exponential ephaptic field decay exp(-d / lambda) between two axons in the same fascicle.
    /// </summary>
    public float ComputeEphapticWeight(int idxA, int idxB)
    {
        if (idxA == idxB) return 0f;
        Vector2 posA = GetAxonCrossSectionPosition(idxA);
        Vector2 posB = GetAxonCrossSectionPosition(idxB);
        float distMm = Vector2.Distance(posA, posB);
        if (distMm > EphapticSpaceConstantMm * 4f) return 0f;
        return EphapticCouplingStrength * MathF.Exp(-distMm / EphapticSpaceConstantMm);
    }
}
