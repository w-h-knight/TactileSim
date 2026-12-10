using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Axonal fiber classification governing conduction speed and DRG T-junction filtering behavior.
/// </summary>
public enum AxonFiberType
{
    ABeta,  // Thickly myelinated (35-75+ m/s), high T-junction safety factor (SAI, FAI, FAII, SAII, Field/RA Hair)
    ADelta, // Thinly myelinated (5-30 m/s), moderate T-junction filtering (Cold, Fast Pain, D-Hair)
    C       // Unmyelinated (0.5-2 m/s), strong low-pass T-junction filtering via SK/KCNQ channels (Warmth, Slow Pain, C-LTMR)
}

/// <summary>
/// Functional sensory modality of the peripheral afferent.
/// </summary>
public enum SensoryModality
{
    SaiMerkel,          // Slowly adapting type I: static pressure, edges, fine texture
    FaiMeissner,        // Rapidly adapting type I: low-freq flutter (10-50 Hz), micro-slip
    FaiiPacinian,       // Rapidly adapting type II: high-freq vibration (100-400+ Hz)
    SaiiRuffini,        // Slowly adapting type II: skin stretch, tangential shear, joint angle
    HairFollicle,       // Lanceolate / circumferential hair deflection (A-beta, A-delta, C-LTMR)
    Thermoreceptor,     // Cold (TRPM8) and Warmth (TRPV1-4)
    Nociceptor          // High-threshold mechanical, thermal, and chemical tissue damage
}

/// <summary>
/// Rich 3D physical stimulus state sampled at any point on or inside the hand skin.
/// </summary>
public readonly record struct SkinStimulusSample(
    float IndentationMm,            // Normal compressive depth P (mm)
    Vector3 TangentialShearMm,      // Lateral skin stretch / shear vector (mm)
    Vector3 HairDeflectionVec,      // Local hair shaft bending vector
    float TemperatureCelsius,       // Local skin temperature (baseline ~ 33.0 C)
    float ChemicalDamageSignal      // Tissue distress / inflammatory mediators (0.0 -> 1.0)
);

/// <summary>
/// Models the Dorsal Root Ganglion (DRG) soma and T-junction bifurcation for a sensory neuron.
/// Converts peripheral trunk spikes arriving from the hand into central spinal cord (CNS) spikes,
/// applying fiber-specific conduction delays and frequency-dependent low-pass T-junction filtering.
/// </summary>
public struct DrgTJunction
{
    public AxonFiberType FiberType;
    public float AxonLengthMeters;          // Distance from peripheral receptor to DRG (~0.75 - 0.95 m for hand)
    public float ConductionVelocityMs;      // m/s (A-beta ~ 55, A-delta ~ 15, C ~ 1.2)
    public float SomaHyperpolarizationMv;   // Slow SK / KCNQ potassium channel brake accumulated at the T-junction
    public float MaxSafeFrequencyHz;        // Cutoff frequency before T-junction impedance mismatch blocks spikes
    public float LastCentralSpikeTimeMs;

    public static DrgTJunction CreateDefault(AxonFiberType fiberType, float axonLengthMeters = 0.85f)
    {
        return fiberType switch
        {
            AxonFiberType.ABeta => new DrgTJunction
            {
                FiberType = AxonFiberType.ABeta,
                AxonLengthMeters = axonLengthMeters,
                ConductionVelocityMs = 55.0f,
                SomaHyperpolarizationMv = 0f,
                MaxSafeFrequencyHz = 350.0f, // Very high safety margin; passes rapid tactile bursts reliably
                LastCentralSpikeTimeMs = -1000f
            },
            AxonFiberType.ADelta => new DrgTJunction
            {
                FiberType = AxonFiberType.ADelta,
                AxonLengthMeters = axonLengthMeters,
                ConductionVelocityMs = 15.0f,
                SomaHyperpolarizationMv = 0f,
                MaxSafeFrequencyHz = 90.0f,  // Moderate low-pass filtering
                LastCentralSpikeTimeMs = -1000f
            },
            AxonFiberType.C => new DrgTJunction
            {
                FiberType = AxonFiberType.C,
                AxonLengthMeters = axonLengthMeters,
                ConductionVelocityMs = 1.2f,
                SomaHyperpolarizationMv = 0f,
                MaxSafeFrequencyHz = 25.0f,  // Strong low-pass filter (SK/KCNQ braking blocks excessive bursts)
                LastCentralSpikeTimeMs = -1000f
            },
            _ => throw new ArgumentOutOfRangeException(nameof(fiberType))
        };
    }

    /// <summary>
    /// Evaluates whether an incoming peripheral spike crosses the DRG T-junction into the CNS,
    /// returning the central arrival timestamp (ms) or null if filtered out at the T-junction.
    /// </summary>
    public float? ProcessPeripheralSpike(float peripheralSpikeTimeMs, float inflammationSensitization = 0f)
    {
        // Travel delay from hand to DRG (seconds -> milliseconds)
        float travelDelayMs = (AxonLengthMeters / ConductionVelocityMs) * 1000.0f;
        float drgArrivalTimeMs = peripheralSpikeTimeMs + travelDelayMs;

        float dtSinceLastMs = drgArrivalTimeMs - LastCentralSpikeTimeMs;
        if (dtSinceLastMs <= 0.5f)
            return null; // Absolute refractory collision

        // Decay existing hyperpolarizing potassium brake (slow ~80 ms recovery in C-fibers, ~10 ms in A-beta)
        float tauBrakeMs = FiberType == AxonFiberType.C ? 80.0f : (FiberType == AxonFiberType.ADelta ? 30.0f : 8.0f);
        SomaHyperpolarizationMv *= MathF.Exp(-dtSinceLastMs / tauBrakeMs);

        // Effective cutoff frequency (inflammation downregulates K+ channels, lowering the filter barrier)
        float effectiveMaxHz = MaxSafeFrequencyHz * (1.0f + inflammationSensitization * 2.0f);
        float minIntervalMs = 1000.0f / effectiveMaxHz;

        // If spike arrives while T-junction is still hyperpolarized from a prior spike, filter it out
        if (dtSinceLastMs < minIntervalMs && SomaHyperpolarizationMv > 5.0f)
        {
            return null; // Spike failed at T-junction impedance mismatch!
        }

        // Spike successfully crosses T-junction into dorsal horn; add calcium-activated K+ hyperpolarization
        float brakeIncrement = FiberType == AxonFiberType.C ? 6.0f : (FiberType == AxonFiberType.ADelta ? 3.0f : 1.0f);
        SomaHyperpolarizationMv += brakeIncrement;
        LastCentralSpikeTimeMs = drgArrivalTimeMs;

        // Add tiny central branch delay (~1.5 ms) from DRG to spinal cord dorsal horn
        return drgArrivalTimeMs + 1.5f;
    }
}

/// <summary>
/// Unified contract for all peripheral sensory neuron populations in TactileSim
/// (SAI, Meissner, Pacinian, Ruffini, Hair Follicle, Thermoreceptors, and Nociceptors).
/// </summary>
public interface ISensoryAfferent
{
    int Id { get; }
    HandZone Zone { get; }
    SensoryModality Modality { get; }
    AxonFiberType FiberType { get; }

    Vector3 Center { get; }
    Vector3 Normal { get; }
    float BoundingRadiusMm { get; }

    /// <summary>
    /// Spikes generated at the peripheral receptor's spike-initiation zone (heminode).
    /// </summary>
    List<float> PeripheralSpikeTimes { get; }

    /// <summary>
    /// Spikes that successfully traveled up the axon, passed the DRG T-junction filter,
    /// and entered the Central Nervous System (spinal cord dorsal horn).
    /// </summary>
    List<float> CentralSpikeTimes { get; }

    /// <summary>
    /// Advances the peripheral receptor and DRG T-junction state by one time step dt (ms).
    /// </summary>
    void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D);
}
