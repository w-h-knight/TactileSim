using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum HandZone
{
    // Glabrous (Palmar) Distal Fingertip Pads (Highest density: ~70-100+ SAI/cm^2)
    ThumbDistalPad,
    IndexDistalPad,
    MiddleDistalPad,
    RingDistalPad,
    PinkyDistalPad,

    // Glabrous Middle Phalanges (~35-45 SAI/cm^2)
    IndexMiddle,
    MiddleMiddle,
    RingMiddle,
    PinkyMiddle,

    // Glabrous Proximal Phalanges (~25-35 SAI/cm^2)
    ThumbProximal,
    IndexProximal,
    MiddleProximal,
    RingProximal,
    PinkyProximal,

    // Glabrous Palm Regions (~8-15 SAI/cm^2)
    PalmDistal,       // Metacarpal heads / palmar digital crease
    PalmThenar,       // Base of thumb eminence
    PalmHypothenar,   // Ulnar border eminence
    PalmCentral,      // Lowest glabrous density (~8-10 SAI/cm^2)

    // Dorsal Hairy Skin Regions (Organized into discrete ~0.3 mm Touch Domes)
    DorsalFingers,    // Dorsal proximal/middle/distal phalanges (~8 SAI/cm^2)
    DorsalHand        // Back of the hand (~5 SAI/cm^2)
}

public readonly record struct RegionParameters(
    HandZone Zone,
    float DensityUnitsPerCm2,
    float MeanArborRadiusMm,
    int MinComplexesPerNeuron,
    int MaxComplexesPerNeuron,
    float SkinBlurSigmaMm,
    bool IsTouchDome
);

public readonly record struct NeuronSeed(
    Vector3 Position,
    Vector3 Normal,
    RegionParameters Params
);

/// <summary>
/// Geometry abstraction allowing parametric surfaces or 3D .obj meshes to drive population generation.
/// </summary>
public interface IHandSurface
{
    List<NeuronSeed> SampleNeuronSeeds(Random rng, float densityScale = 1.0f);
    (Vector3 Position, Vector3 Normal) ProjectToSurface(Vector3 point, Vector3 hintNormal);
}

public static class PhysiologicalHandProfiles
{
    public static RegionParameters GetParameters(HandZone zone) => zone switch
    {
        // Fingertip Pads: Dense, compact ~1.6 mm radius arbors
        HandZone.ThumbDistalPad or HandZone.IndexDistalPad or HandZone.MiddleDistalPad
            or HandZone.RingDistalPad or HandZone.PinkyDistalPad
            => new RegionParameters(zone, DensityUnitsPerCm2: 82f, MeanArborRadiusMm: 1.60f, MinComplexesPerNeuron: 18, MaxComplexesPerNeuron: 32, SkinBlurSigmaMm: 1.2f, IsTouchDome: false),

        // Middle Phalanges
        HandZone.IndexMiddle or HandZone.MiddleMiddle or HandZone.RingMiddle or HandZone.PinkyMiddle
            => new RegionParameters(zone, DensityUnitsPerCm2: 38f, MeanArborRadiusMm: 2.05f, MinComplexesPerNeuron: 16, MaxComplexesPerNeuron: 26, SkinBlurSigmaMm: 1.8f, IsTouchDome: false),

        // Proximal Phalanges
        HandZone.ThumbProximal or HandZone.IndexProximal or HandZone.MiddleProximal
            or HandZone.RingProximal or HandZone.PinkyProximal
            => new RegionParameters(zone, DensityUnitsPerCm2: 28f, MeanArborRadiusMm: 2.35f, MinComplexesPerNeuron: 14, MaxComplexesPerNeuron: 24, SkinBlurSigmaMm: 2.2f, IsTouchDome: false),

        // Outer Palm Eminences & Distal Palmar Ridge
        HandZone.PalmDistal or HandZone.PalmThenar or HandZone.PalmHypothenar
            => new RegionParameters(zone, DensityUnitsPerCm2: 14f, MeanArborRadiusMm: 3.05f, MinComplexesPerNeuron: 12, MaxComplexesPerNeuron: 20, SkinBlurSigmaMm: 3.0f, IsTouchDome: false),

        // Central Palm: Lower density, wider overlapping arbors
        HandZone.PalmCentral
            => new RegionParameters(zone, DensityUnitsPerCm2: 9f, MeanArborRadiusMm: 3.60f, MinComplexesPerNeuron: 10, MaxComplexesPerNeuron: 18, SkinBlurSigmaMm: 3.5f, IsTouchDome: false),

        // Dorsal Hairy Skin: Discrete compact Touch Domes (~0.32-0.35 mm radius)
        HandZone.DorsalFingers
            => new RegionParameters(zone, DensityUnitsPerCm2: 8f, MeanArborRadiusMm: 0.32f, MinComplexesPerNeuron: 20, MaxComplexesPerNeuron: 35, SkinBlurSigmaMm: 3.8f, IsTouchDome: true),

        HandZone.DorsalHand
            => new RegionParameters(zone, DensityUnitsPerCm2: 5f, MeanArborRadiusMm: 0.35f, MinComplexesPerNeuron: 20, MaxComplexesPerNeuron: 35, SkinBlurSigmaMm: 4.2f, IsTouchDome: true),

        _ => throw new ArgumentOutOfRangeException(nameof(zone))
    };
}
